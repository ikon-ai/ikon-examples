/// <summary>One step of a form: an attack, whom it goes for, and from which side.</summary>
public sealed record Move(AttackKind Kind, Aim Aim, Side Side);

public enum Hair
{
    Swirl,
    Beehive,
    Mohawk,
    Curls,
    Fountain,
}

public enum HairColor
{
    Coral,
    Gold,
    Lime,
    Sky,
    Cherry,
    Mint,
}

public enum Wears
{
    Crown,
    Sunglasses,
    Moustache,
    Bow,
}

public sealed record Look(Hair Hair, HairColor Color, Wears Wears);

/// <summary>A form of the boss, as data.</summary>
/// <param name="Title">What the form is called, such as "the Two-Handed".</param>
/// <param name="Pace">How long his warnings are: 1 is ordinary, and less is faster.</param>
/// <param name="Toughness">How much he can take: 1 is ordinary.</param>
/// <param name="Learned">The habits that this form answers, for his story.</param>
public sealed record Plan(string Title, Look Look, IReadOnlyList<Move> Moves, double Pace, double Toughness, IReadOnlyList<HabitKind> Learned)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Plan FromJson(string json) => JsonSerializer.Deserialize<Plan>(json, Json) ?? throw new JsonException("The plan is empty");

    /// <summary>The form that he starts his history with.</summary>
    public static Plan First { get; } = new("the Untouched", new Look(Hair.Swirl, HairColor.Coral, Wears.Crown),
        [new(AttackKind.Slap, Aim.Anyone, Side.None), new(AttackKind.Stomp, Aim.Anyone, Side.None), new(AttackKind.Comb, Aim.Anyone, Side.None), new(AttackKind.Slap, Aim.Nearest, Side.None), new(AttackKind.Curlers, Aim.Anyone, Side.None)],
        Pace: 1.1, Toughness: 0.85, Learned: []);
}

/// <summary>Brings any plan within the rules, whoever made it, and makes sure that it answers what people do.</summary>
public static class PlanRules
{
    public const int FewestMoves = 4;
    public const int MostMoves = 6;
    public const int LongestTitle = 26;
    public const double Fastest = 0.8;
    public const double Slowest = 1.5;
    public const double Weakest = 0.5;
    public const double Toughest = 1.5;

    // He answers the strongest habits and leaves the rest alone, or nobody would find a way
    private const int MostAnswers = 2;

    private static readonly Move[] Spare = [new(AttackKind.Stomp, Aim.Anyone, Side.None), new(AttackKind.Comb, Aim.Farthest, Side.None), new(AttackKind.Curlers, Aim.Anyone, Side.None), new(AttackKind.Slap, Aim.Leader, Side.None)];

    /// <param name="habits">What people do, the strongest first.</param>
    public static Plan Check(string? title, Look look, IEnumerable<Move> moves, IReadOnlyList<Habit> habits)
    {
        var kept = new List<Move>();

        foreach (var move in moves.Select(Tidy).OfType<Move>())
        {
            var most = move.Kind is AttackKind.Mirror or AttackKind.Spray or AttackKind.Perfume || Answers.IsAnswer(move, habits) ? 1 : 2;

            if (kept.Count < MostMoves && kept.Count(m => m.Kind == move.Kind) < most && (kept.Count == 0 || kept[^1].Kind != move.Kind))
            {
                kept.Add(move);
            }
        }

        foreach (var move in Spare.Where(_ => kept.Count < FewestMoves).Where(m => kept.All(k => k.Kind != m.Kind)))
        {
            if (kept.Count < FewestMoves)
            {
                kept.Add(move);
            }
        }

        var answered = ToAnswer(habits);

        foreach (var habit in answered.Where(h => !kept.Any(m => Answers.Fits(m, h))))
        {
            Insert(kept, Answers.To(habit)[0], answered);
        }

        // An answer goes for the person whose habit it is, whatever else was planned
        for (var i = 0; i < kept.Count; i++)
        {
            if (answered.FirstOrDefault(h => h.Kind != HabitKind.FallsForAttack && Answers.Fits(kept[i], h)) is { } habit)
            {
                kept[i] = Answers.To(habit).First(a => a.Kind == kept[i].Kind && a.Side == kept[i].Side);
            }
        }

        return new Plan(CleanTitle(title), look, kept, 1, 1, [.. answered.Select(h => h.Kind)]);
    }

    /// <summary>The habits that the next form answers: the strongest of different kinds.</summary>
    public static IReadOnlyList<Habit> ToAnswer(IReadOnlyList<Habit> habits) => [.. habits.Where(h => Answers.To(h).Count > 0).DistinctBy(h => h.Kind).Take(MostAnswers)];

    private static Move? Tidy(Move move)
    {
        if (move.Kind == AttackKind.Return || !Enum.IsDefined(move.Kind) || !Enum.IsDefined(move.Side) || !Enum.IsDefined(move.Aim))
        {
            return null;
        }

        var side = !Kit.TakesSide(move.Kind) ? Side.None
            : move.Kind != AttackKind.Slap && move.Side is not (Side.Left or Side.Right) ? Side.Left
            : move.Side;
        return move with { Side = side, Aim = move.Kind is AttackKind.Mirror or AttackKind.Stomp ? Aim.Anyone : move.Aim };
    }

    private static void Insert(List<Move> moves, Move answer, IReadOnlyList<Habit> answered)
    {
        // It takes the place of a move that answers nothing, and early, so that people meet it soon
        var spot = moves.FindIndex(m => !answered.Any(h => Answers.Fits(m, h)));

        if (spot < 0 || moves.Count < MostMoves)
        {
            spot = Math.Min(1, moves.Count);
            moves.Insert(spot, answer);
        }
        else
        {
            moves[spot] = answer;
        }

        if (moves.Count > MostMoves)
        {
            moves.RemoveAt(moves.Count - 1);
        }
    }

    private static string CleanTitle(string? title)
    {
        var plain = new string([.. (title ?? "").Where(c => char.IsLetter(c) || c is ' ' or '-' or '\'')]).Trim();
        return plain.Length is 0 or > LongestTitle ? "the Offended" : plain;
    }
}

/// <summary>Makes a form without an AI, from the same habits. The fight never has to wait for a model.</summary>
public static class Planner
{
    private static readonly string[] Titles = ["the Unforgiving", "the Freshly Combed", "the Twice Insulted", "the Highly Lacquered", "the Deeply Wounded", "the Fabulous", "the Unbowed", "the Sulking"];

    public static Plan Ready(IReadOnlyList<Habit> habits, int form)
    {
        var luck = new Random(form * 7919);
        var kinds = Enum.GetValues<AttackKind>().Where(k => k != AttackKind.Return).ToArray();
        luck.Shuffle(kinds);
        var answers = PlanRules.ToAnswer(habits).Select(h => Answers.To(h)[0]);
        var look = new Look((Hair)(form % 5), (HairColor)(form * 5 % 6), (Wears)(form * 3 % 4));
        return PlanRules.Check(Titles[form % Titles.Length], look, answers.Concat(kinds.Select(k => new Move(k, (Aim)luck.Next(0, 4), (Side)luck.Next(0, 3)))).Take(5), habits);
    }
}
