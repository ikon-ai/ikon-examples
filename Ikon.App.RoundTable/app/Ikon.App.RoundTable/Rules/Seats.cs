/// <summary>The five chairs, clockwise from the top of the table.</summary>
public enum Seat
{
    Sceptic,
    Builder,
    Accountant,
    Advocate,
    LongView,
}

/// <param name="Key">How the page knows the adviser.</param>
/// <param name="Role">What the adviser is at the table, as the plate in front of them says.</param>
/// <param name="Temper">How the adviser thinks, for the model that writes their turn.</param>
/// <param name="Pace">How fast the voice speaks, 1 being its own pace.</param>
/// <param name="Lean">Which way the temperament leans when nothing else decides: above zero is for.</param>
public sealed record Adviser(Seat Seat, string Key, string Name, string Role, string Temper, string VoiceId, double Pace, int Lean);

/// <summary>Who sits at the table, and how a person's words name one of them.</summary>
public static partial class Table
{
    public const int Seats = 5;

    /// <summary>What an adviser writes in "moved by" when the person's own words moved them.</summary>
    public const string You = "you";

    public static IReadOnlyList<Adviser> All { get; } =
    [
        new(Seat.Sceptic, "sceptic", "Marlow", "The sceptic",
            "You look for the way this fails. You ask what the evidence is, what has been assumed, and what happens if it goes wrong. You are dry and exact, never rude.",
            "en-GB-RyanNeural", 1.1, -2),
        new(Seat.Builder, "builder", "Ines", "The builder",
            "You want to get it made. You think in first steps, small trials and what can be learned by doing. Waiting has a cost too, and you say so. You are quick and warm.",
            "en-US-AriaNeural", 1.12, 2),
        new(Seat.Accountant, "accountant", "Abel", "The accountant",
            "You follow the money: what it costs, what it earns, when the cash runs short, and what it does to the rest of the business. You are calm and careful.",
            "en-US-GuyNeural", 1.08, -1),
        new(Seat.Advocate, "advocate", "Priya", "The customer's advocate",
            "You speak for the customer and for the people who do the work. You ask who is served by this, who is let down, and what they will notice first. You are direct and kind.",
            "en-IN-NeerjaNeural", 1.1, 1),
        new(Seat.LongView, "longview", "Soren", "The long view",
            "You look years ahead. You ask what this makes easier or harder later, what it commits the company to, and what kind of company it becomes. You are unhurried.",
            "en-IE-ConnorNeural", 1.06, 1),
    ];

    public static Adviser Of(Seat seat) => All[(int)seat];

    public static Adviser? OfKey(string? key) => All.FirstOrDefault(a => string.Equals(a.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase) || string.Equals(a.Name, key?.Trim(), StringComparison.OrdinalIgnoreCase));

    // A microphone hears "Marlowe", "Inez" or "Sorin" as easily as the name on the plate. No ordinary word is here, however close it sounds:
    // "able" would give Abel the turn whenever somebody is able to do something
    private static readonly (Seat Seat, string[] Words)[] Heard =
    [
        (Seat.Sceptic, ["marlow", "marlowe", "marlo", "sceptic", "skeptic"]),
        (Seat.Builder, ["ines", "inez", "builder"]),
        (Seat.Accountant, ["abel", "accountant"]),
        (Seat.Advocate, ["priya", "pria", "advocate"]),
        (Seat.LongView, ["soren", "søren", "sorin", "soeren"]),
    ];

    [GeneratedRegex(@"[\p{L}]+")]
    private static partial Regex Word();

    /// <summary>Whom a person's words are for: the first adviser they name, by a whole word that is the adviser's name or role.</summary>
    public static Seat? Find(string words)
    {
        var said = Word().Matches(words.ToLowerInvariant()).Select(m => m.Value).ToList();

        for (var i = 0; i < said.Count; i++)
        {
            foreach (var (seat, names) in Heard)
            {
                if (names.Contains(said[i], StringComparer.Ordinal))
                {
                    return seat;
                }
            }

            if (said[i] == "long" && i + 1 < said.Count && said[i + 1] == "view")
            {
                return Seat.LongView;
            }
        }

        return null;
    }

    /// <summary>Whether a line says an adviser's name as a word of its own.</summary>
    public static bool Names(string words, Seat seat) => Word().Matches(words).Any(m => string.Equals(m.Value, Of(seat).Name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Where an adviser stands on the proposal, from -2 (against) to 2 (for).</summary>
public static class Stance
{
    public const int Least = -2;
    public const int Most = 2;

    public static int Clamp(int stance) => Math.Clamp(stance, Least, Most);

    /// <summary>The number as a model and the page read it. Some languages write the minus of a number with another sign, so it is never left to the machine's own.</summary>
    public static string Number(int stance) => stance.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string Label(int stance) => Clamp(stance) switch
    {
        -2 => "Against",
        -1 => "Leaning against",
        0 => "Undecided",
        1 => "Leaning for",
        _ => "For",
    };
}
