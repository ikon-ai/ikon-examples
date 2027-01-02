public enum JobKind
{
    Balloon,
    Whales,
    Post,
    Doctor,
    Ring,
}

/// <summary>Where a job goes next.</summary>
/// <param name="PlaceId">A place or an airfield of the world, or "balloon" or "whales".</param>
public sealed record Goal(string PlaceId, float X, float Y, float Z);

public enum JobNews
{
    None,
    Step,
    Done,
    TooLate,
}

/// <summary>A small thing to do, for one pilot or for several who do it together. What counts is checked here, from where everybody really is.</summary>
public sealed class Job(JobKind kind, World world, double startedAt)
{
    private const float BalloonNear = 190;
    private const float WhalesNear = 480;
    private const float DropNear = 270;
    private const float DropHeight = 170;
    private const float RingWithin = 1500;

    private static readonly string[] Towns = ["marrow", "fennel", "pell"];

    private readonly List<string> _left = kind switch
    {
        JobKind.Post => [.. Towns],
        JobKind.Doctor => ["linnet", "tern"],
        JobKind.Ring => ["castle"],
        JobKind.Balloon => ["balloon"],
        _ => ["whales"],
    };

    public JobKind Kind => kind;

    public HashSet<int> Crew { get; } = [];

    public IReadOnlyList<string> Left => _left;

    /// <summary>The last place that was finished.</summary>
    public string LastPlace { get; private set; } = "";

    public Goal? Next(Fix fix, Wildlife life)
    {
        if (_left.Count == 0)
        {
            return null;
        }

        // The post may go to the towns in any order, and the doctor may not
        var id = kind == JobKind.Post ? _left.MinBy(t => fix.DistanceTo(world.Place(t)!.X, world.Place(t)!.Z))! : _left[0];
        return id switch
        {
            "balloon" => new Goal(id, life.BalloonX, life.BalloonY, life.BalloonZ),
            "whales" => new Goal(id, life.WhalesX, 0, life.WhalesZ),
            _ when world.Airfield(id) is { } a => new Goal(id, a.X, a.Height, a.Z),
            _ => new Goal(id, world.Place(id)!.X, world.Place(id)!.Height, world.Place(id)!.Z),
        };
    }

    /// <param name="hour">The hour of this pilot's day.</param>
    public JobNews Watch(Fix fix, Trail trail, Wildlife life, double hour)
    {
        switch (kind)
        {
            case JobKind.Balloon when MathF.Abs(fix.Y - life.BalloonY) < BalloonNear && fix.DistanceTo(life.BalloonX, life.BalloonZ) < BalloonNear:
                return Finish("balloon");

            case JobKind.Post:
                var town = _left.FirstOrDefault(t => fix.DistanceTo(world.Place(t)!.X, world.Place(t)!.Z) < DropNear);

                if (town != null && !fix.IsOnGround && !fix.IsInSea && fix.Y - world.Ground(fix.X, fix.Z) < DropHeight)
                {
                    return Finish(town);
                }

                return Day.IsDark(hour) ? JobNews.TooLate : JobNews.None;

            case JobKind.Ring when trail.Around(world.Place("castle")!.X, world.Place("castle")!.Z, RingWithin, startedAt) >= 335:
                return Finish("castle");

            default:
                return JobNews.None;
        }
    }

    /// <summary>The doctor gets in and out where the aeroplane stands still.</summary>
    public JobNews Stopped(Airfield airfield) => kind == JobKind.Doctor && _left[0] == airfield.Id ? Finish(airfield.Id) : JobNews.None;

    /// <returns>The key of a phrase that says why a picture of the whales would not show them, or null when it does.</returns>
    public static string? WhyNotPhoto(Fix fix, Wildlife life)
    {
        var turn = Geo.Turn(fix.Yaw, Geo.Bearing(fix.X, fix.Z, life.WhalesX, life.WhalesZ));
        return fix.DistanceTo(life.WhalesX, life.WhalesZ) > WhalesNear || fix.Y > 330 ? "photo.far"
            : !life.AreWhalesUp ? "photo.under"
            : MathF.Abs(turn) > 65 ? "photo.away"
            : null;
    }

    public JobNews Photographed() => kind == JobKind.Whales ? Finish("whales") : JobNews.None;

    private JobNews Finish(string place)
    {
        LastPlace = place;
        _left.Remove(place);
        return _left.Count == 0 ? JobNews.Done : JobNews.Step;
    }
}
