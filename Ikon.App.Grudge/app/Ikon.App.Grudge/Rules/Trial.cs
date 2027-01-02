/// <param name="Wins">The share of the fights that the computer fighters won.</param>
/// <param name="Seconds">How long a fight was on average.</param>
/// <param name="Tally">What the first fighter did in all of them together.</param>
public sealed record Outcome(double Wins, double Seconds, Tally Tally);

/// <summary>Lets computer fighters fight a form before people do, and makes it easier or harder until it is right.</summary>
public static class Trial
{
    /// <summary>Ordinary fighters should win more often than not, but not always.</summary>
    public const double FewestWins = 0.55;
    public const double MostWins = 0.85;

    /// <summary>Somebody who keeps the habit that the form answers must still have a fair chance.</summary>
    public const double FewestWinsWithHabit = 0.3;

    /// <summary>How many fights a form is judged by.</summary>
    public const int Fights = 16;
    private const int Rounds = 7;
    private const int LongestFight = 200 * Mover.Rate;

    /// <param name="habits">What the form answers.</param>
    /// <returns>The hardest pace and toughness that are fair, or null when nothing makes the form fair.</returns>
    public static Plan? Prove(Plan plan, IReadOnlyList<Habit> habits)
    {
        var (easy, hard) = (0.0, 1.0);
        Plan? fair = null;

        // Harder after every fair try and easier after every unfair one, by half of what is left
        for (var round = 0; round < Rounds; round++)
        {
            var level = (easy + hard) / 2;
            var tried = At(plan, level);
            var alone = Run(tried, [Style.Ordinary], Fights).Wins;
            var isFair = alone >= FewestWins
                && StylesOf(habits).All(style => WinsAtLeast(FewestWinsWithHabit, tried, [style], Fights))
                && WinsAtLeast(FewestWins, tried, [.. Enumerable.Repeat(Style.Ordinary, 4)], Fights / 2);

            if (!isFair)
            {
                hard = level;
                continue;
            }

            fair = tried;

            if (alone <= MostWins)
            {
                return fair;
            }

            easy = level;
        }

        return fair;
    }

    /// <summary>Ordinary fighters who can't let go of a habit.</summary>
    public static IEnumerable<Style> StylesOf(IReadOnlyList<Habit> habits) => PlanRules.ToAnswer(habits).Select(h => StyleOf(h.Kind)).OfType<Style>();

    public static Style? StyleOf(HabitKind kind) => kind switch
    {
        HabitKind.DodgesLeft => Style.Ordinary with { Side = Side.Left },
        HabitKind.DodgesRight => Style.Ordinary with { Side = Side.Right },
        HabitKind.DodgesBack => Style.Ordinary with { Side = Side.Back },
        HabitKind.HidesBehindPillar => Style.Ordinary with { Hides = true },
        HabitKind.ThrowsFromFar => Style.Ordinary with { Distance = 16 },
        HabitKind.StaysClose => Style.Ordinary with { Distance = 7 },
        _ => null,
    };

    /// <param name="level">0 is the easiest that a form may be and 1 the hardest.</param>
    private static Plan At(Plan plan, double level) => plan with
    {
        Pace = PlanRules.Slowest + (PlanRules.Fastest - PlanRules.Slowest) * level,
        Toughness = PlanRules.Weakest + (PlanRules.Toughest - PlanRules.Weakest) * level,
    };

    /// <summary>Fights only until it is clear, because this runs beside the arena.</summary>
    private static bool WinsAtLeast(double share, Plan plan, IReadOnlyList<Style> styles, int fights)
    {
        var needed = (int)Math.Ceiling(share * fights);
        var wins = 0;

        for (var i = 0; i < fights && wins < needed && wins + fights - i >= needed; i++)
        {
            wins += One(plan, styles, SeedOf(i)).Mode == BossMode.Beaten ? 1 : 0;
        }

        return wins >= needed;
    }

    private static int SeedOf(int fight) => fight * 31 + 5;

    public static Outcome Run(Plan plan, IReadOnlyList<Style> styles, int fights)
    {
        var (wins, steps, tally) = (0, 0L, new Tally());

        for (var i = 0; i < fights; i++)
        {
            var fight = One(plan, styles, SeedOf(i));
            wins += fight.Mode == BossMode.Beaten ? 1 : 0;
            steps += fight.Length;
            tally.Add(fight.Fighters[0].Tally);
        }

        return new Outcome((double)wins / fights, (double)steps / fights / Mover.Rate, tally);
    }

    /// <summary>One fight from the first throw to the end.</summary>
    public static Fight One(Plan plan, IReadOnlyList<Style> styles, int seed)
    {
        var fight = new Fight(plan, seed);
        var computers = styles.Select((style, i) => (Player: new Computer(style, seed * 101 + i), Fighter: fight.Join($"c{i}", $"C{i}")!)).ToList();
        fight.Prepare(plan);

        while (fight.Mode is not (BossMode.Beaten or BossMode.Gloats) && fight.Step < LongestFight)
        {
            foreach (var (player, fighter) in computers)
            {
                fighter.Hands = player.Play(fight, fighter);
            }

            fight.Advance();
        }

        return fight;
    }
}
