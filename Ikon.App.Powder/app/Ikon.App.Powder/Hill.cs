/// <summary>A mountain with the people on it. In a room everybody shares one. Without a room, each window has its own.</summary>
public sealed class Hill(Mountain mountain)
{
    /// <summary>What the server knows of a ride that is going on.</summary>
    private sealed class Going(Snow.Descent descent)
    {
        public Snow.Descent Descent { get; } = descent;
        public Hands Hands { get; set; }
        public int Inputs { get; set; }
        public DateTimeOffset Heard { get; set; }
        public List<byte> Path { get; } = [];
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<int, Going> _going = [];
    private Lazy<Snow> _snow = new(() => new Snow(mountain));
    private MountainChoice _choice = new(mountain);

    public Mountain Mountain => _choice.Now;

    /// <summary>A mountain that was finished while somebody rode, and can be opened now.</summary>
    public Mountain? Waiting => _choice.Waiting;

    public Race Race { get; private set; } = Race.Empty;

    public IReadOnlyList<Best> Bests { get; private set; } = [];

    /// <summary>An AI is making the next mountain.</summary>
    public bool IsDesigning { get; set; }

    public IReadOnlyList<int> Clients => [.. Race.Riders.Select(r => r.Client)];

    public bool IsAnybodyRiding => Race.Riders.Any(r => r.Stage != Stage.Watching);

    public void Change(Func<Race, Race> change)
    {
        lock (_gate)
        {
            Race = change(Race);
        }
    }

    public void Rename(string userId, string name)
    {
        lock (_gate)
        {
            Race = RaceRules.Rename(Race, userId, name);
            Bests = [.. Bests.Select(b => b.UserId == userId ? b with { Name = RaceRules.CleanName(name, b.Color) } : b)];
        }
    }

    /// <summary>Drops the times of somebody. They may ride on, under a number.</summary>
    /// <returns>Whether one of the best times was theirs.</returns>
    public bool Forget(string userId)
    {
        lock (_gate)
        {
            Race = new Race([.. Race.Riders.Select(r => r.UserId == userId ? r with { Last = null } : r)]);
            var count = Bests.Count;
            Bests = [.. Bests.Where(b => b.UserId != userId)];
            return Bests.Count < count;
        }
    }

    public string? WhyNotSwitch() => IsAnybodyRiding ? "Wait until everybody has finished riding." : null;

    /// <param name="mayWait">The mountain is kept for later when somebody is riding. Without this it is not taken then.</param>
    /// <returns>Whether the mountain is open now.</returns>
    public bool Switch(Mountain next, Snow? snow = null, bool mayWait = false)
    {
        lock (_gate)
        {
            var isRiding = IsAnybodyRiding;
            _choice = _choice.Switch(next, isRiding, mayWait);

            if (isRiding)
            {
                return false;
            }

            _snow = snow != null ? new Lazy<Snow>(snow) : new Lazy<Snow>(() => new Snow(next));
            Bests = [];
            Race = new Race([.. Race.Riders.Select(r => r with { Last = null })]);
            return true;
        }
    }

    public void SetBests(string mountainId, IReadOnlyList<Best> bests)
    {
        lock (_gate)
        {
            if (Mountain.Id == mountainId)
            {
                Bests = bests;
            }
        }
    }

    public void Ready(int client, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (RaceRules.WhyNotReady(Race, client) is { } reason)
            {
                throw new UserException(reason);
            }

            Race = RaceRules.Ready(Race, client, now);
            _going[client] = new Going(_snow.Value.Start()) { Heard = Race.Find(client)!.StartsAt };
        }
    }

    public void Stop(int client)
    {
        lock (_gate)
        {
            _going.Remove(client);

            if (Race.Find(client) is { } rider)
            {
                Race = Race.With(rider with { Stage = Stage.Watching });
            }
        }
    }

    public void Leave(int client)
    {
        lock (_gate)
        {
            _going.Remove(client);
            Race = RaceRules.Leave(Race, client);
        }
    }

    /// <summary>Stops the rides of people the server hears nothing from any more.</summary>
    public bool StopSilent(DateTimeOffset now)
    {
        lock (_gate)
        {
            var silent = _going.Where(g => now - g.Value.Heard > RaceRules.Silence).Select(g => g.Key).ToList();

            foreach (var client in silent)
            {
                Stop(client);
            }

            return silent.Count > 0;
        }
    }

    public enum Rode
    {
        On,
        Began,
        Finished,

        /// <summary>The inputs can't be right, so they are not ridden.</summary>
        Refused,
    }

    /// <summary>A ride that is over, as it was at that moment. The mountain may change and the rider may leave before it is kept.</summary>
    /// <param name="Path">The whole way down as marks.</param>
    public sealed record Ridden(string Mountain, Rider Rider, byte[] Path);

    /// <summary>Rides on with what a rider sent.</summary>
    /// <param name="ridden">The ride, when this was the end of it.</param>
    public Rode Play(int client, int ride, int at, ReadOnlySpan<byte> inputs, DateTimeOffset now, out Ridden? ridden)
    {
        ridden = null;

        lock (_gate)
        {
            if (Race.Find(client) is not { } rider || rider.Ride != ride || !_going.TryGetValue(client, out var going) || at != going.Inputs || inputs.Length % Hands.Size != 0
                || !RaceRules.IsPossible(rider, going.Descent.Now.Steps + inputs.Length / Hands.Size, now))
            {
                return Rode.Refused;
            }

            going.Heard = now;

            for (; inputs.Length > 0; inputs = inputs[Hands.Size..])
            {
                going.Hands = Hands.Read(inputs);
                var mark = going.Descent.Play(going.Hands);
                going.Inputs++;

                if (mark.Steps % Marks.StepsPerMark == 0 || mark.IsDone)
                {
                    var bytes = new byte[Marks.Size];
                    Marks.Write(bytes, mark, going.Hands);
                    going.Path.AddRange(bytes);
                }

                if (mark.IsDone)
                {
                    var result = new Result(RaceRules.OfficialTime(mark.Time, rider.StartsAt, now), mark.Gates, mark.HalfTurns, mark.LongestAir);
                    _going.Remove(client);
                    rider = rider with { Stage = Stage.Watching, Last = result };
                    Race = Race.With(rider);
                    ridden = new Ridden(Mountain.Id, rider, [.. going.Path]);
                    return Rode.Finished;
                }
            }

            if (rider.Stage == Stage.Riding)
            {
                return Rode.On;
            }

            Race = Race.With(rider with { Stage = Stage.Riding });
            return Rode.Began;
        }
    }

    /// <summary>Where everybody is now: for each rider the client and a mark.</summary>
    public byte[] Where()
    {
        lock (_gate)
        {
            var riding = _going.Where(g => g.Value.Inputs > 0).ToList();
            var bytes = new byte[riding.Count * (4 + Marks.Size)];

            for (var i = 0; i < riding.Count; i++)
            {
                var to = bytes.AsSpan(i * (4 + Marks.Size));
                BinaryPrimitives.WriteInt32LittleEndian(to, riding[i].Key);
                Marks.Write(to[4..], riding[i].Value.Descent.Now, riding[i].Value.Hands);
            }

            return bytes;
        }
    }
}
