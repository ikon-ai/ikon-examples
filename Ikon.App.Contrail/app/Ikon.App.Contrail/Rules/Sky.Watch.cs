/// <summary>What the people in one sky see of each other's trails and names.</summary>
public sealed partial class Sky
{
    private readonly Dictionary<string, Standing> _standings = [];

    // Friends in a sky of their own have asked each other in, and somebody alone has nobody to protect
    private bool HasStrangers => !isForFriends && Here.Select(p => p.UserId).Distinct().Skip(1).Any();

    /// <summary>The trails to check now.</summary>
    public IReadOnlyList<(Pilot Pilot, TrailLook Look)> TrailsToCheck(double now) =>
        HasStrangers ? [.. Here.Select(p => (p, p.Watch.Wish(now)!)).Where(w => w.Item2 != null)] : [];

    /// <summary>The parts of trails that were held back and that others may see from now on. Their pages have not drawn them.</summary>
    public IReadOnlyList<(Pilot Pilot, IReadOnlyList<IReadOnlyList<Dot>> Strokes)> TrailsReleased(double now) =>
        [.. _pilots.Values.Select(p => (p, p.Watch.TakeReleased(now))).Where(r => r.Item2.Count > 0)];

    /// <summary>Whether a page gets what others may see of a pilot's trail. The pilot's own page draws its trail itself.</summary>
    public bool Follows(Pilot viewer, Pilot pilot) => viewer != pilot && !viewer.Standing.Hides.Contains(pilot.UserId);

    /// <summary>What one pilot sees of another's trail when their page opens.</summary>
    public IReadOnlyList<IReadOnlyList<Dot>> SeenBy(Pilot viewer, Pilot pilot, double now) =>
        viewer.Standing.Hides.Contains(pilot.UserId) ? [] : isForFriends || viewer.UserId == pilot.UserId ? pilot.Trail.Strokes(now) : pilot.Watch.Seen(now);

    /// <summary>What a pilot would keep: their own newest drawing, with what they can see beside it of those who are still here.</summary>
    public IReadOnlyList<Stroke> DrawingOf(Pilot pilot, IReadOnlyList<IReadOnlyList<Dot>> own, double now) =>
        Drawing.Gather(pilot.UserId, own, Here.Where(p => p != pilot).Select(p => (p.UserId, SeenBy(pilot, p, now))));

    /// <summary>Everybody as strangers see them.</summary>
    public IEnumerable<(int Id, Fix Fix)> Shown(double now)
    {
        // Without a stranger nothing is checked, so nothing is held back either
        var isWatched = HasStrangers;
        return Here.Select(p => (p.Id, p.Fix with { Flags = FlagsShown(p, now, isWatched) })).Concat(_computers.Select(c => (c.Key, c.Value.Pilot.Fix)));
    }

    private FixFlags FlagsShown(Pilot pilot, double now, bool isWatched) =>
        isForFriends ? pilot.Fix.Flags
        : pilot.Watch.IsHidden(now) ? (pilot.Fix.Flags & ~FixFlags.Trail) | FixFlags.Refused
        : isWatched && pilot.Watch.IsHeld ? pilot.Fix.Flags | FixFlags.Held
        : pilot.Fix.Flags;

    /// <returns>Why somebody can't be hidden, or null.</returns>
    public string? WhyNotHide(Pilot viewer, int id) =>
        id < 0 ? "That one is flown by the computer." : Find(id) is not { } pilot ? "That pilot has left." : pilot.UserId == viewer.UserId ? "That is you." : null;

    /// <summary>Takes a pilot's trail and name out of one person's sky, also when that pilot comes back later.</summary>
    public string? Hide(Pilot viewer, int id)
    {
        var reason = WhyNotHide(viewer, id);

        if (reason == null)
        {
            viewer.Standing.Hides.Add(Find(id)!.UserId);
            _news.Add(new SkyNews.Changed(viewer));
        }

        return reason;
    }

    public IEnumerable<int> HiddenFrom(Pilot viewer) => _pilots.Values.Where(p => viewer.Standing.Hides.Contains(p.UserId)).Select(p => p.Id);

    /// <summary>What somebody is called for one pilot. One whom they hide goes by the callsign that the app gave.</summary>
    public string NameFor(Pilot viewer, int id) =>
        Find(id) is { } pilot && viewer.Standing.Hides.Contains(pilot.UserId) ? Callsign.For(pilot.Color, pilot.Id) : NameOf(id);

    private Standing StandingOf(string userId, double now)
    {
        foreach (var gone in _standings.Where(s => s.Value.IsBlank(now) && _pilots.Values.All(p => p.UserId != s.Key)).Select(s => s.Key).ToList())
        {
            _standings.Remove(gone);
        }

        return _standings.TryGetValue(userId, out var standing) ? standing : _standings[userId] = new Standing();
    }
}
