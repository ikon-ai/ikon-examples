/// <summary>The riders on the move: their poses come in, are checked, and go out to everybody.</summary>
public partial class DetourApp
{
    private const int PoseSize = 22;
    private static readonly TimeSpan BetweenSends = TimeSpan.FromMilliseconds(66);
    private static readonly TimeSpan BetweenBells = TimeSpan.FromMilliseconds(250);

    // A friend who joins starts this far behind somebody who is already riding
    private const float Behind = 14;

    /// <summary>What the server knows about one rider's way.</summary>
    /// <param name="Trail">A place they rode through a moment ago, so it is certainly a place for a bicycle.</param>
    private sealed record Track(RiderPose Pose, long At, (Spot Spot, float Heading) Trail);

    private readonly ConcurrentDictionary<int, Track> _tracks = new();
    private readonly ConcurrentDictionary<int, long> _bells = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private int _placings;

    private void ListenToRiders()
    {
        app.OnMessage<RiderPose>(async (pose, client) => Ride(client, pose));
        app.OnMessage<BellRing>(async (_, client) => await RingAsync(client));
        SendRidersAsync().ObserveInBackground();
    }

    /// <summary>Puts a rider behind a friend who is on the way, or else at the start of the hunt.</summary>
    private void Place(Rider rider)
    {
        var friend = _tracks.Where(t => t.Key != rider.Id && t.Value.Pose.Started).Select(t => t.Value).FirstOrDefault();
        var hunt = _run.Value.Hunt;
        var (spot, heading) = friend?.Trail ?? (Beside(hunt.Start, hunt.Heading, rider.Color), hunt.Heading);
        _tracks.TryRemove(rider.Id, out _);
        _placement.SetFor(rider.Id, new Placement(Interlocked.Increment(ref _placings), spot.X, spot.Y, heading));
    }

    private static Spot Beside(Spot start, float heading, int number)
    {
        var (back, side) = (number / 2 * 2.6f, number == 0 ? 0 : number % 2 == 0 ? -1.3f : 1.3f);
        return new Spot(start.X - MathF.Sin(heading) * back + MathF.Cos(heading) * side, start.Y - MathF.Cos(heading) * back - MathF.Sin(heading) * side);
    }

    private void Ride(int client, RiderPose pose)
    {
        if (pose.Placing != _placement.ValueFor(client).Number || !float.IsFinite(pose.X + pose.Y + pose.Heading + pose.Hop + pose.Lean + pose.Speed))
        {
            return;
        }

        var now = _clock.ElapsedMilliseconds;
        var spot = new Spot(pose.X, pose.Y);
        var before = _tracks.GetValueOrDefault(client);
        var from = before == null ? new Spot(_placement.ValueFor(client).X, _placement.ValueFor(client).Y) : new Spot(before.Pose.X, before.Pose.Y);

        if (!Rules.CouldRide(from, spot, before == null ? 0 : (now - before.At) / 1000.0))
        {
            return;
        }

        var trail = before?.Trail ?? (spot, pose.Heading);
        _tracks[client] = new Track(pose, now, trail.Spot.To(spot) > Behind * 2 ? (from, pose.Heading) : trail);

        if (pose.Started && _run.Value.Began == null)
        {
            Change(run => run.Began == null ? run with { Began = DateTimeOffset.UtcNow } : run);
        }

        if (_run.Value is { IsDone: false, Clue: { } clue } && _city.Find(clue.PlaceId) is { } place && spot.To(new Spot(place.X, place.Y)) <= place.Reach)
        {
            Change(run => Rules.Arrive(_city, run, client, spot, DateTimeOffset.UtcNow));
        }
    }

    private async Task RingAsync(int client)
    {
        var now = _clock.ElapsedMilliseconds;

        if (now - _bells.GetValueOrDefault(client, -1000) < BetweenBells.TotalMilliseconds)
        {
            return;
        }

        _bells[client] = now;
        await app.SendMessageAsync(new BellRing { Rider = client }, [.. _riders.Value.Where(r => r.Id != client).Select(r => r.Id)]);
    }

    private async Task SendRidersAsync()
    {
        using var timer = new PeriodicTimer(BetweenSends);

        while (await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            var riders = _riders.Value;

            // Somebody alone sees only their own bicycle, and their page moves that itself
            if (riders.Count < 2)
            {
                continue;
            }

            try
            {
                await app.SendMessageAsync(new Peloton { Time = (int)_clock.ElapsedMilliseconds, Riders = Pack(riders) }, [.. riders.Select(r => r.Id)]);
            }
            catch (Exception e)
            {
                // The next message has everything this one had
                Log.Instance.Debug($"The riders of room {Room} were not sent: {e.Message}");
            }
        }
    }

    /// <summary>The bytes that schema/Peloton.tp describes and ride-link.ts reads.</summary>
    private byte[] Pack(IReadOnlyList<Rider> riders)
    {
        var known = riders.Select(r => (r.Id, Track: _tracks.GetValueOrDefault(r.Id))).Where(r => r.Track != null).ToList();
        var bytes = new byte[known.Count * PoseSize];
        var at = bytes.AsSpan();

        foreach (var (id, track) in known)
        {
            var pose = track!.Pose;
            BinaryPrimitives.WriteInt32LittleEndian(at, id);
            BinaryPrimitives.WriteInt32LittleEndian(at[4..], (int)track.At);
            BinaryPrimitives.WriteUInt16LittleEndian(at[8..], (ushort)Math.Clamp(pose.X * 20, 0, ushort.MaxValue));
            BinaryPrimitives.WriteUInt16LittleEndian(at[10..], (ushort)Math.Clamp(pose.Y * 20, 0, ushort.MaxValue));
            BinaryPrimitives.WriteInt16LittleEndian(at[12..], (short)(Math.IEEERemainder(pose.Heading, Math.Tau) * 1000));
            at[14] = (byte)(sbyte)Math.Clamp(pose.Lean * 100, -127, 127);
            at[15] = (byte)Math.Clamp(pose.Hop * 20, 0, 255);
            at[16] = (byte)Math.Clamp(pose.Speed * 10, 0, 255);
            at[17] = (byte)(pose.Pedalling ? 1 : 0);
            BinaryPrimitives.WriteInt32LittleEndian(at[18..], pose.Placing);
            at = at[PoseSize..];
        }

        return bytes;
    }
}
