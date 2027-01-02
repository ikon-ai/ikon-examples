public enum HabitKind
{
    DodgesLeft,
    DodgesRight,
    DodgesBack,
    HidesBehindPillar,
    ThrowsFromFar,
    StaysClose,
    HelpsSameFriend,
    FallsForAttack,
}

/// <summary>Something that a person, or most of the people, really does. N times out of Of.</summary>
/// <param name="Name">Who does it, or null for everybody together.</param>
/// <param name="Friend">The friend who is always helped.</param>
/// <param name="Attack">The attack that hits this person again and again.</param>
public sealed record Habit(HabitKind Kind, string? Name, int N, int Of, string? Friend = null, AttackKind? Attack = null)
{
    public double Share => Of == 0 ? 0 : (double)N / Of;

    /// <summary>How sure and how strong the habit is, 0 to 1. A few times prove less than many.</summary>
    public double Weight => Share * Math.Min(1, N / 8.0);

    /// <summary>The habit in plain English, for the AI and for the boss's story.</summary>
    public string Text
    {
        get
        {
            var who = Name ?? "People";
            var s = Name == null ? "" : "s";
            return Kind switch
            {
                HabitKind.DodgesLeft => $"{who} dodge{s} left, {N} times out of {Of}",
                HabitKind.DodgesRight => $"{who} dodge{s} right, {N} times out of {Of}",
                HabitKind.DodgesBack => $"{who} dodge{s} backwards, {N} times out of {Of}",
                HabitKind.HidesBehindPillar => $"{who} hid{(Name == null ? "e" : "es")} behind a pillar, in {N} of {Of} attacks",
                HabitKind.ThrowsFromFar => $"{who} throw{s} from far away, {N} of {Of} throws",
                HabitKind.StaysClose => $"{who} throw{s} from right in front of him, {N} of {Of} throws",
                HabitKind.HelpsSameFriend => $"{who} helped {Friend} up {N} times out of the {Of} times they helped somebody",
                _ => $"The {Attack} hit {(Name ?? "people")} {N} times, out of {Of} hits",
            };
        }
    }
}

/// <summary>Finds the habits in the counts. The numbers in a habit are the counts themselves.</summary>
public static class Habits
{
    // Below these it could be chance
    private const int FewestTimes = 4;
    private const double SmallestShare = 0.6;

    // Whoever hides has to come out to throw
    private const double SmallestShareHidden = 0.5;

    /// <returns>The habits of each person and of everybody together, the strongest first.</returns>
    public static IReadOnlyList<Habit> Find(IReadOnlyCollection<(string Name, Tally Tally)> people)
    {
        var habits = people.SelectMany(p => Of(p.Name, p.Tally)).ToList();

        // What most of them do is the habit of a crowd, not of one busy person
        if (people.Count >= 3)
        {
            var all = new Tally();

            foreach (var (_, tally) in people)
            {
                all.Add(tally);
            }

            var shared = habits.GroupBy(h => h.Kind).Where(g => g.Count() * 2 > people.Count).Select(g => g.Key).ToHashSet();
            habits.AddRange(Of(null, all).Where(h => shared.Contains(h.Kind) && h.Kind != HabitKind.HelpsSameFriend));
        }

        return [.. habits.OrderByDescending(h => h.Weight).ThenByDescending(h => h.N)];
    }

    /// <summary>What is left when somebody is forgotten.</summary>
    public static IReadOnlyList<Habit> Without(IEnumerable<Habit> habits, string name) => [.. habits.Where(h => h.Name != name && h.Friend != name)];

    private static IEnumerable<Habit> Of(string? name, Tally t)
    {
        var (friend, helps) = t.Helps.Count > 0 ? t.Helps.MaxBy(h => h.Value) : default;
        var (attack, hits) = t.Struck.Count > 0 ? t.Struck.MaxBy(h => h.Value) : default;
        Habit[] found =
        [
            new(HabitKind.DodgesLeft, name, t.Left, t.Dodges),
            new(HabitKind.DodgesRight, name, t.Right, t.Dodges),
            new(HabitKind.DodgesBack, name, t.Back, t.Dodges),
            new(HabitKind.HidesBehindPillar, name, t.Hidden, t.Strikes),
            new(HabitKind.ThrowsFromFar, name, t.FarThrows, t.Throws),
            new(HabitKind.StaysClose, name, t.CloseThrows, t.Throws),
            new(HabitKind.HelpsSameFriend, name, helps, t.Helps.Values.Sum(), Friend: friend),
            new(HabitKind.FallsForAttack, name, hits, t.Struck.Values.Sum(), Attack: attack),
        ];

        // Throws come by the dozen, so it takes more of them to show anything
        return found.Where(h => h.Share >= (h.Kind == HabitKind.HidesBehindPillar ? SmallestShareHidden : SmallestShare) && h.N >= (h.Kind is HabitKind.ThrowsFromFar or HabitKind.StaysClose ? FewestTimes * 4 : h.Kind == HabitKind.HelpsSameFriend ? 3 : FewestTimes)
            && h.Attack is null or not AttackKind.Return);
    }
}

/// <summary>What the boss can do about a habit.</summary>
public static class Answers
{
    /// <returns>The moves that punish a habit, the best first.</returns>
    public static IReadOnlyList<Move> To(Habit habit) => habit.Kind switch
    {
        HabitKind.DodgesLeft => [new(AttackKind.Slap, Aim.Dodger, Side.Left)],
        HabitKind.DodgesRight => [new(AttackKind.Slap, Aim.Dodger, Side.Right)],
        HabitKind.DodgesBack => [new(AttackKind.Slap, Aim.Dodger, Side.Back)],
        HabitKind.HidesBehindPillar => [new(AttackKind.Perfume, Aim.Hider, Side.None), new(AttackKind.Flop, Aim.Hider, Side.None)],
        HabitKind.ThrowsFromFar => [new(AttackKind.Mirror, Aim.Anyone, Side.None), new(AttackKind.Flop, Aim.Farthest, Side.None)],
        HabitKind.StaysClose => [new(AttackKind.Sweep, Aim.Nearest, Side.Right), new(AttackKind.Sweep, Aim.Nearest, Side.Left), new(AttackKind.Stomp, Aim.Anyone, Side.None)],
        HabitKind.HelpsSameFriend => [new(AttackKind.Slap, Aim.Favourite, Side.Stay)],
        _ => habit.Attack is { } kind and not AttackKind.Return ? [new(kind, Aim.Anyone, Kit.TakesSide(kind) ? Side.Left : Side.None)] : [],
    };

    public static bool IsAnswer(Move move, IEnumerable<Habit> habits) => habits.Any(h => h.Kind != HabitKind.FallsForAttack && Fits(move, h));

    /// <summary>Whether a move does something about a habit. The side has to fit too, or it would only look like an answer.</summary>
    public static bool Fits(Move move, Habit habit) => habit.Kind == HabitKind.FallsForAttack ? move.Kind == habit.Attack : To(habit).Any(a => a.Kind == move.Kind && a.Side == move.Side);
}
