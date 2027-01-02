/// <summary>What a hand does. The names are those of REACH in watch.ts, in the same order.</summary>
public enum Reach { Open, Awake, Look, Hover, Rain, Seed, Star, Fish, Grab, Move, LetGo }

/// <summary>What one window shows beside the world itself.</summary>
/// <param name="Listener">The person who hears what is said now.</param>
/// <param name="Chosen">The person whose card is open.</param>
/// <param name="Signature">Changes when anything here does.</param>
public sealed record Shown(int Me, IReadOnlyList<ShownGod> Gods, int Listener, bool IsAsked, bool IsThinking, Card? Chosen, int Days, string Signature);

public sealed record ShownGod(string Name, int Color, bool IsMe, int Friends);

/// <summary>Something that somebody will say aloud.</summary>
/// <param name="Line">The ready line, or empty.</param>
/// <param name="IsUrgent">It answers somebody who waits, so small talk makes room for it.</param>
public sealed record Speech(int Who, string Words, string Line = "", bool Asks = false, bool IsUrgent = false);

/// <summary>One world while somebody looks at it, with everybody who does.</summary>
public sealed class LiveWorld(string id, string ownerKey, World world)
{
    /// <summary>Seconds between two turns.</summary>
    public const double Beat = 0.2;

    private const int LongestName = 16;
    private const int MostWaiting = 6;
    private static readonly TimeSpan OneAct = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan Attention = TimeSpan.FromMinutes(3);

    private sealed class Visitor(string god)
    {
        public string God { get; } = god;
        public int Focus { get; set; }
        public int Chosen { get; set; }
        public Vector3? Hand { get; set; }
        public DateTimeOffset ActedAt { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<int, Visitor> _visitors = [];
    private readonly List<Speech> _toSay = [];
    private readonly SemaphoreSlim _isSomethingToSay = new(0);
    private readonly CancellationTokenSource _closed = new();
    private Speech? _saying;
    private readonly Queue<DateTimeOffset> _calls = new();
    private DateTimeOffset _spontaneousAfter = DateTimeOffset.UtcNow.AddSeconds(35);
    private DateTimeOffset _touchedAt = DateTimeOffset.UtcNow;
    private long _things = -1;

    public string Id { get; } = id;

    /// <summary>The god whose world it is, or empty when it is only for now.</summary>
    public string OwnerKey { get; } = ownerKey;

    /// <summary>Whether it is written down.</summary>
    public bool IsKept { get; set; } = true;

    /// <summary>What happened while nobody looked, or null when nobody was away.</summary>
    public IReadOnlyList<string>? News { get; set; }

    /// <summary>How often somebody was taken out of this world. What an AI began to write before may name them.</summary>
    public int Forgets { get; private set; }

    /// <summary>Somebody is thinking about what was said to them.</summary>
    public int Thinking { get; set; }

    public AudioPlayback? Playing { get; set; }

    /// <summary>What the gods and people said to each other lately, for the AI.</summary>
    public List<(int Who, string God, string Words)> Said { get; } = [];

    /// <summary>Ready lines in the language of this world, once somebody has needed them.</summary>
    public Dictionary<string, string> Translated { get; } = [];

    public CancellationToken Closed => _closed.Token;

    public bool IsWatched
    {
        get
        {
            lock (_gate)
            {
                return _visitors.Count > 0;
            }
        }
    }

    public List<int> Clients
    {
        get
        {
            lock (_gate)
            {
                return [.. _visitors.Keys];
            }
        }
    }

    public T Read<T>(Func<World, T> read)
    {
        lock (_gate)
        {
            return read(world);
        }
    }

    public void Change(Action<World> change)
    {
        lock (_gate)
        {
            change(world);
        }
    }

    /// <param name="name">A name that has been checked, or empty.</param>
    public God Join(int client, string key, string name)
    {
        lock (_gate)
        {
            if (world.GodOf(key) == null)
            {
                var color = Enumerable.Range(0, Names.Colors.Length).FirstOrDefault(c => world.Gods.All(g => g.Color != c), world.Gods.Count % Names.Colors.Length);
                world.Gods.Add(new God(key, Names.Colors[color], color, DateTimeOffset.UtcNow));
            }

            // They may have another name since they were here last
            Names.Rename(world, key, name);

            _visitors[client] = new Visitor(key);
            _touchedAt = DateTimeOffset.UtcNow;
            return world.GodOf(key)!;
        }
    }

    public void Leave(int client)
    {
        lock (_gate)
        {
            if (_visitors.Remove(client, out var visitor) && _visitors.Values.All(v => v.God != visitor.God))
            {
                Acts.LetGo(world, visitor.God);
            }
        }
    }

    public void Close() => _closed.Cancel();

    public string GodOf(int client)
    {
        lock (_gate)
        {
            return _visitors.TryGetValue(client, out var visitor) ? visitor.God : "";
        }
    }

    public IReadOnlyList<string>? TakeNews()
    {
        lock (_gate)
        {
            var news = News;
            News = null;
            return news;
        }
    }

    public static string CleanName(string name)
    {
        var clean = string.Join(' ', new string([.. name.Where(c => !char.IsControl(c) && c is not ('<' or '>'))]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length > LongestName ? clean[..LongestName].Trim() : clean;
    }

    /// <param name="name">A name that has been checked, or empty.</param>
    public void Rename(int client, string name)
    {
        lock (_gate)
        {
            if (_visitors.TryGetValue(client, out var visitor))
            {
                Names.Rename(world, visitor.God, name);
            }
        }
    }

    /// <summary>Takes gods out of the world, who no longer look at it from then on.</summary>
    /// <returns>The windows they looked through.</returns>
    public IReadOnlyList<int> Forget(IEnumerable<Forgotten> forgotten)
    {
        lock (_gate)
        {
            var gone = global::Forget.Those(world, forgotten);

            if (gone.Count == 0)
            {
                return [];
            }

            // What waits to be said or was said lately may be about them
            Forgets++;
            Said.Clear();
            _toSay.Clear();
            var clients = _visitors.Where(v => gone.Contains(v.Value.God)).Select(v => v.Key).ToList();

            foreach (var client in clients)
            {
                Leave(client);
            }

            return clients;
        }
    }

    /// <summary>Lets the world go on for one beat and returns what is worth seeing.</summary>
    public IReadOnlyList<Cue> Turn()
    {
        lock (_gate)
        {
            Life.Step(world, Beat, isWatched: true);
            var cues = world.Cues.ToList();
            world.Cues.Clear();
            return cues;
        }
    }

    /// <summary>Does what a hand did. Returns why it could not be done, or null.</summary>
    public string? Touch(int client, SkyReach reach)
    {
        lock (_gate)
        {
            if (!_visitors.TryGetValue(client, out var visitor))
            {
                return null;
            }

            var kind = (Reach)reach.Kind;
            var at = new Vector3(reach.X, reach.Y, reach.Z);
            var now = DateTimeOffset.UtcNow;

            if (kind == Reach.LetGo)
            {
                Acts.LetGo(world, visitor.God);
                return null;
            }

            if (kind is Reach.Open or Reach.Awake)
            {
                return null;
            }

            if (kind == Reach.Look)
            {
                visitor.Focus = reach.Id >= 1 && reach.Id <= world.People.Count ? reach.Id : 0;
                return null;
            }

            if (!Globe.IsDirection(at))
            {
                visitor.Hand = null;
                return null;
            }

            at = Vector3.Normalize(at);
            visitor.Hand = at;

            if (kind is Reach.Hover or Reach.Move)
            {
                if (kind == Reach.Move)
                {
                    Acts.Move(world, visitor.God, at);
                }

                return null;
            }

            // A finger that hammers on the glass still does one thing at a time
            if (now - visitor.ActedAt < OneAct)
            {
                return null;
            }

            visitor.ActedAt = _touchedAt = now;
            return kind switch
            {
                Reach.Rain => Acts.Rain(world, visitor.God, at),
                Reach.Seed => Acts.Seed(world, visitor.God, at),
                Reach.Star => Acts.Light(world, visitor.God, at),
                Reach.Fish => Acts.DropFish(world, visitor.God, at),
                Reach.Grab => Acts.Grab(world, visitor.God, reach.Id),
                _ => null,
            };
        }
    }

    public void Choose(int client, int person)
    {
        lock (_gate)
        {
            if (_visitors.TryGetValue(client, out var visitor))
            {
                visitor.Chosen = person >= 1 && person <= world.People.Count ? person : 0;
            }
        }
    }

    /// <summary>Who hears it when this window says something: the one whose card is open, or else who asks, or else who is in the middle of the picture.</summary>
    public int ListenerOf(int client)
    {
        lock (_gate)
        {
            return _visitors.TryGetValue(client, out var visitor) ? ListenerOf(visitor) : 0;
        }
    }

    private int ListenerOf(Visitor visitor) => visitor.Chosen > 0 ? visitor.Chosen : world.Prayer?.Who ?? (visitor.Focus > 0 ? visitor.Focus : Cast.Pim);

    /// <summary>Whether one more AI call may be made, and counts it.</summary>
    /// <param name="isSpontaneous">Nobody waits for it. These come seldom, and not at all when nobody has done anything for a while.</param>
    public bool MayCall(bool isSpontaneous)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;

            while (_calls.TryPeek(out var first) && now - first > TimeSpan.FromMinutes(1))
            {
                _calls.Dequeue();
            }

            if (_calls.Count >= (isSpontaneous ? 6 : 14) || (isSpontaneous && (now < _spontaneousAfter || now - _touchedAt > Attention)))
            {
                return false;
            }

            if (isSpontaneous)
            {
                _spontaneousAfter = now.AddSeconds(55);
            }

            _calls.Enqueue(now);
            return true;
        }
    }

    public void Attend()
    {
        lock (_gate)
        {
            _touchedAt = DateTimeOffset.UtcNow;
        }
    }

    /// <summary>Lines up what somebody will say. An answer drops the small talk that waits, and breaks off the small talk that plays.</summary>
    public void Say(Speech speech)
    {
        lock (_gate)
        {
            if (speech.IsUrgent)
            {
                _toSay.RemoveAll(s => !s.IsUrgent);

                if (_saying is { IsUrgent: false })
                {
                    Playing?.Stop();
                }
            }

            if (_toSay.Count < MostWaiting)
            {
                _toSay.Add(speech);
                _isSomethingToSay.Release();
            }
        }
    }

    /// <summary>The next thing to say, or null when what waited was dropped.</summary>
    public async Task<Speech?> NextToSayAsync(CancellationToken stop)
    {
        await _isSomethingToSay.WaitAsync(stop);

        lock (_gate)
        {
            _saying = _toSay.FirstOrDefault();
            Playing = null;

            if (_saying != null)
            {
                _toSay.RemoveAt(0);
            }

            return _saying;
        }
    }

    public SkyBeat Where()
    {
        lock (_gate)
        {
            return new SkyBeat
            {
                Time = world.Time,
                FeastUntil = world.FeastUntil,
                Rite = world.FeastOf >= 0 && world.FeastOf < world.Beliefs.Count ? (int)world.Beliefs[world.FeastOf].Rite : 0,
                Walkers = [.. world.People.Select(p =>
                {
                    var at = Acts.PlaceOf(p);
                    return new SkyBeat.Walker { Id = p.Id, X = at.X, Y = at.Y, Z = at.Z, Doing = (int)p.Doing, Moves = p.IsMoving, Holds = (int)p.Carry, With = p.With, Mood = p.Mood, Wet = p.WetUntil > world.Time };
                })],
                Drifters = [.. world.Clouds.Select(c => new SkyBeat.Drifter { Id = c.Id, X = c.At.X, Y = c.At.Y, Z = c.At.Z, Rains = c.Rain > 0, Color = ColorOf(c.God) })],
                Grazers = [.. world.Sheep.Select(s =>
                {
                    var at = s.HeldBy.Length > 0 ? s.HeldAt : s.To >= 0 ? Vector3.Normalize(Vector3.Lerp(Globe.Places[s.Place], Globe.Places[s.To], s.Step)) : Globe.Places[s.Place];
                    return new SkyBeat.Grazer { Id = s.Id, X = at.X, Y = at.Y, Z = at.Z, Held = s.HeldBy.Length > 0 };
                })],
                Lifted = [.. world.Things.Where(t => t.HeldBy.Length > 0).Select(t => new SkyBeat.Grazer { Id = t.Id, X = t.HeldAt.X, Y = t.HeldAt.Y, Z = t.HeldAt.Z, Held = true })],
                Hands = [.. _visitors.Where(v => v.Value.Hand != null).Select(v => new SkyBeat.Hand { Client = v.Key, Color = ColorOf(v.Value.God), Name = world.NameOf(v.Value.God), X = v.Value.Hand!.Value.X, Y = v.Value.Hand.Value.Y, Z = v.Value.Hand.Value.Z })],
            };
        }
    }

    public int ColorOf(string god) => world.GodOf(god)?.Color ?? -1;

    public SkyThings? ThingsIfChanged()
    {
        lock (_gate)
        {
            var sum = new HashCode();
            sum.Add(world.Stars.Count);

            foreach (var thing in world.Things)
            {
                sum.Add((thing.Id, thing.Place, SizeOf(thing), WaterOf(thing), thing.God));
            }

            var now = sum.ToHashCode();

            if (now == _things)
            {
                return null;
            }

            _things = now;
            return Things();
        }
    }

    public SkyThings Things()
    {
        lock (_gate)
        {
            return new SkyThings
            {
                Things = [.. world.Things.Select(t => (Thing: t, At: Globe.Places[t.Place])).Select(t => new SkyThings.Standing { Id = t.Thing.Id, Kind = (int)t.Thing.Kind, X = t.At.X, Y = t.At.Y, Z = t.At.Z, Size = SizeOf(t.Thing), Look = t.Thing.Look, Color = ColorOf(t.Thing.God), Water = WaterOf(t.Thing) })],
                Lights = [.. world.Stars.Select(s => new SkyThings.Light { Id = s.Id, X = s.At.X, Y = s.At.Y, Z = s.At.Z, Color = ColorOf(s.God) })],
            };
        }
    }

    private static int SizeOf(Thing thing) => (int)MathF.Floor(thing.Size * 12 + 0.001f);

    private static int WaterOf(Thing thing) => (int)MathF.Ceiling(thing.Water * 4);

    public Shown ShownTo(int client)
    {
        lock (_gate)
        {
            var visitor = _visitors.GetValueOrDefault(client) ?? new Visitor("");
            var here = _visitors.Values.Select(v => v.God).ToHashSet();
            var gods = world.Gods.Where(g => here.Contains(g.Key)).Select(g => new ShownGod(g.Name, g.Color, g.Key == visitor.God, world.People.Count(p => p.Trust.GetValueOrDefault(g.Key) >= 12))).ToList();
            var card = visitor.Chosen > 0 ? Cards.Of(world, world.Find(visitor.Chosen), visitor.God) : null;
            var shown = new Shown(ColorOf(visitor.God), gods, ListenerOf(visitor), world.Prayer != null && ListenerOf(visitor) == world.Prayer.Who, Thinking > 0, card, world.Day, "");
            return shown with { Signature = JsonSerializer.Serialize(shown) + (card == null ? "" : string.Concat(card.AboutOthers)) };
        }
    }
}
