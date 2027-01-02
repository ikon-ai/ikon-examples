public enum RoundStage
{
    None,

    /// <summary>Everybody shapes a lump of their own.</summary>
    Shaping,

    /// <summary>The time is up and an AI is guessing.</summary>
    Guessing,

    /// <summary>The guesses are shown.</summary>
    Shown,
}

/// <summary>What one person made in a challenge, and what the AI took it for.</summary>
/// <param name="Guess">Empty when there was no guess that could be shown.</param>
public sealed record Entry(int Seat, string Guess, bool IsFunniest);

/// <summary>A challenge: "make a duck in 60 seconds".</summary>
public sealed record Round(RoundStage Stage, string Subject, DateTimeOffset EndsAt, IReadOnlyList<Entry> Entries)
{
    public static Round None { get; } = new(RoundStage.None, "", DateTimeOffset.MinValue, []);

    public bool Has(int seat) => Entries.Any(e => e.Seat == seat);
}

public static class RoundRules
{
    public static readonly TimeSpan Time = TimeSpan.FromSeconds(60);

    /// <summary>Things that can be made of one lump in a minute, and guessed wrong in a funny way.</summary>
    public static readonly IReadOnlyList<string> Subjects =
    [
        "a duck", "a teapot", "a snail", "a mushroom", "a boot", "a whale", "a rocket", "a banana", "a cat", "a snowman", "a heart", "a fish",
        "a chair", "a cactus", "a rabbit", "a hat", "a pear", "a bird", "a key", "a turtle", "a star", "a croissant", "an elephant", "a ghost",
    ];

    public static string? WhyNotStart(Round round) => round.Stage is RoundStage.Shaping or RoundStage.Guessing ? "A challenge is going on already." : null;

    /// <param name="pick">Any number: it chooses what to make.</param>
    /// <param name="seats">Everybody who is there at the start. Who comes later watches.</param>
    public static Round Start(IEnumerable<int> seats, int pick, DateTimeOffset now) =>
        new(RoundStage.Shaping, Subjects[(int)((uint)pick % (uint)Subjects.Count)], now + Time, [.. seats.Distinct().Select(s => new Entry(s, "", false))]);

    public static bool IsTimeUp(Round round, DateTimeOffset now) => round.Stage == RoundStage.Shaping && now >= round.EndsAt;

    public static Round Guess(Round round) => round.Stage == RoundStage.Shaping ? round with { Stage = RoundStage.Guessing } : round;

    /// <summary>Somebody left. Their lump is out of the challenge, and a challenge with nobody in it is over.</summary>
    public static Round Leave(Round round, int seat)
    {
        if (round.Stage is RoundStage.None or RoundStage.Shown)
        {
            return round;
        }

        var left = round with { Entries = [.. round.Entries.Where(e => e.Seat != seat)] };
        return left.Entries.Count == 0 ? Round.None : left;
    }

    /// <summary>Shows the guesses. The AI says which is the funniest, and it can only choose a lump that has a guess.</summary>
    /// <param name="guesses">For each seat what the AI took its lump for, already checked. A seat without one gets no guess.</param>
    /// <param name="funniest">The seat the AI chose.</param>
    public static Round Show(Round round, IReadOnlyDictionary<int, string> guesses, int funniest)
    {
        if (round.Stage != RoundStage.Guessing)
        {
            return round;
        }

        var guessed = round.Entries.Select(e => e with { Guess = guesses.TryGetValue(e.Seat, out var guess) ? guess : "" }).ToList();
        var winner = guessed.FirstOrDefault(e => e.Seat == funniest && e.Guess.Length > 0) ?? guessed.FirstOrDefault(e => e.Guess.Length > 0);
        return round with { Stage = RoundStage.Shown, Entries = [.. guessed.Select(e => e with { IsFunniest = e == winner && guessed.Count > 1 })] };
    }
}
