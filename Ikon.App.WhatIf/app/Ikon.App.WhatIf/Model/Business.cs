/// <summary>Where a number comes from. It is shown on its card, and a guess is never shown as anything else.</summary>
public enum Basis
{
    Said,
    Public,
    Guess,

    /// <summary>Set by hand on the card.</summary>
    Chosen,
}

/// <param name="Low">With High: how far off the number may well be. The range of results lets it vary that much.</param>
/// <param name="Note">The person's own words, or what a public source says.</param>
/// <param name="Link">The public source.</param>
public sealed record Assumption(double Value, double Low, double High, Basis Basis, string Note = "", string Link = "")
{
    public static Assumption Said(double value, string words = "") => new(value, value, value, Basis.Said, words);

    public static Assumption Guess(double value, double low, double high) => new(value, Math.Min(value, low), Math.Max(value, high), Basis.Guess);

    /// <summary>Somebody decided it, so there is nothing to be wrong about.</summary>
    public Assumption Exactly() => this with { Low = Value, High = Value };

    /// <summary>The number itself was changed, so what was known about the old one no longer holds.</summary>
    public Assumption Choose(double value) => new(value, value, value, Basis.Chosen);
}

/// <summary>When in the day people come.</summary>
public enum CrowdShape
{
    Even,
    Morning,
    Lunch,
    Afternoon,
    AfterWork,
    Evening,
    Online,
}

public enum TwistKind
{
    Rain,
    Dry,
    Warm,
    Cold,
    Closed,
    Crowd,
}

/// <summary>Something that happens on some days.</summary>
/// <param name="Factor">For Crowd: 0.8 is a fifth fewer people. For Warm and Cold: degrees.</param>
/// <param name="Weekdays">Only on these days of the week, one bit for each from Sunday on. 0 is on all of them.</param>
/// <param name="IsGuess">The person never said how much, and it stays a guess when it is kept.</param>
/// <param name="Every">2 is every other week, or every other day when no weekdays are given.</param>
public sealed record Twist(TwistKind Kind, DateOnly From, DateOnly To, double Factor = 1, int Weekdays = 0, int Every = 1, bool IsGuess = false)
{
    public const int Weekend = 1 << (int)DayOfWeek.Saturday | 1 << (int)DayOfWeek.Sunday;

    public bool Covers(DateOnly day)
    {
        if (day < From || day > To || (Weekdays != 0 && (Weekdays & 1 << (int)day.DayOfWeek) == 0))
        {
            return false;
        }

        if (Every <= 1)
        {
            return true;
        }

        // Weeks begin on Monday, so that a weekend is never cut in two. The first of the days counts as the first time
        var first = From;

        while (Weekdays != 0 && (Weekdays & 1 << (int)first.DayOfWeek) == 0)
        {
            first = first.AddDays(1);
        }

        return (Weekdays == 0 ? day.DayNumber - first.DayNumber : WeekOf(day) - WeekOf(first)) % Every == 0;

        // Day 0, the first of January of the year 1, was a Monday
        static int WeekOf(DateOnly date) => date.DayNumber / 7;
    }
}

/// <summary>A business as the simulation understands it. It never changes: a change makes another one.</summary>
public sealed record Business
{
    /// <summary>Stays the same however the numbers change. The examples have none, and differ by name.</summary>
    public string Id { get; init; } = "";

    public required string Name { get; init; }

    /// <summary>What it calls the thing that a group comes for, for Mode.Classes.</summary>
    public string Session { get; init; } = Nouns.AnySession;

    /// <summary>What most of the money at the start went to, such as "the boat", or empty.</summary>
    public string Bought { get; init; } = "";

    public required Mode Mode { get; init; }

    public required Look Look { get; init; }

    /// <summary>ISO 4217.</summary>
    public required string Currency { get; init; }

    /// <summary>Where it is, as people say it. Empty when nobody knows.</summary>
    public string Town { get; init; } = "";

    public required DateOnly From { get; init; }

    public required DateOnly To { get; init; }

    public Assumption Season { get; init; } = new(0, 0, 0, Basis.Guess);

    /// <summary>The days it is open, from Sunday on.</summary>
    public required IReadOnlyList<bool> OpenOn { get; init; }

    /// <summary>Minutes from midnight. Closing after midnight is more than 1440.</summary>
    public required int Opens { get; init; }

    public required int Closes { get; init; }

    public Assumption Hours { get; init; } = new(0, 0, 0, Basis.Guess);

    public required CrowdShape Crowd { get; init; }

    public required IReadOnlyDictionary<Dial, Assumption> Dials { get; init; }

    /// <summary>The number of visitors was told or guessed for this price and these hours. Other ones bring more or fewer.</summary>
    public required Anchor Anchor { get; init; }

    public required Climate Climate { get; init; }

    public IReadOnlyList<Twist> Twists { get; init; } = [];

    /// <summary>The season that is shown. Two versions of a business always share it.</summary>
    public ulong Seed { get; init; } = 1;

    public double this[Dial dial] => Dials.TryGetValue(dial, out var known) ? known.Value : global::Dials.Of(dial, Mode).Default;

    [JsonIgnore]
    public int DaysLong => To.DayNumber - From.DayNumber + 1;

    [JsonIgnore]
    public bool IsAllYear => DaysLong >= 300;

    /// <summary>What the time from From to To is called.</summary>
    [JsonIgnore]
    public string Period => IsAllYear ? "year" : "season";

    [JsonIgnore]
    public Money Money => Money.Of(Currency);

    /// <summary>Whether it is the same business, perhaps with other numbers. What was worked out for one doesn't belong to another.</summary>
    public bool IsSameAs(Business other) => Id == other.Id && Name == other.Name && Mode == other.Mode;

    public Business With(Dial dial, Assumption value) => this with { Dials = new Dictionary<Dial, Assumption>(Dials) { [dial] = value } };
}

public sealed record Anchor(double Price, int Opens, int Closes);
