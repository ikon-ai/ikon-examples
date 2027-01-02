/// <summary>A line for the commentator.</summary>
/// <param name="Weight">3 for what everybody has to hear, 2 for a big moment, 1 for the rest. A new line takes the place of the one that waits, unless that one is heavier.</param>
public sealed record Line(string Text, int Weight)
{
    /// <summary>How long the line is still news, in seconds. After that it is not said.</summary>
    public double Fresh => Weight switch { 3 => 7, 2 => 3.5, _ => 2 };
}

/// <summary>What the rules know about the moment a line is written for, to hold the line against.</summary>
/// <param name="Leaders">The teams with the most points.</param>
/// <param name="IsLevel">Two teams share the top, or the rope was a draw.</param>
/// <param name="Went">1 when the round could not have gone better, -1 when it could hardly have gone worse, and 0 between.</param>
public sealed record Truth(IReadOnlySet<int> Leaders, bool IsLevel, int Went);

/// <summary>
/// The commentator's ready lines. They need no AI, so they are on the screen in the same moment, and they are what the commentator says when no
/// AI answers. Every number in them comes from the rules.
/// </summary>
public static class Caller
{
    private static readonly string[] Ordinals = ["first", "second", "third", "last"];

    public static string RoundName(Kind kind) => kind switch
    {
        Kind.Run => "the Run",
        Kind.Rope => "the Rope",
        Kind.Beat => "the Beat",
        _ => "the Muster",
    };

    /// <summary>What a person does in the round, for the big screen and the phone.</summary>
    public static string HowTo(Kind kind) => kind switch
    {
        Kind.Run => "Slide up or down. The herd goes where most of you steer.",
        Kind.Rope => "Red and Gold against Blue and Green. Tap to pull.",
        Kind.Beat => "Tap on the beat. Keep it going when the drum stops.",
        _ => "Find your colour. Hold your phones at the same time.",
    };

    // What the commentator shouts when a round opens. The card on the big screen has the whole instruction, and this has to be said before the round begins
    private static string Shout(Kind kind) => kind switch
    {
        Kind.Run => "Steer the herd through the gaps!",
        Kind.Rope => "Tap to pull!",
        Kind.Beat => "Tap with the drum!",
        _ => "Find your colour, and hold!",
    };

    /// <returns>Null for news that needs no words.</returns>
    public static Line? Ready(News news, ref Dice dice)
    {
        var (a, b, c) = (news.A, news.B, news.C);

        return news.What switch
        {
            What.HerdGrew => new Line(Pick(ref dice, $"{a} animals in the herd!", $"That makes {a}. Keep them coming!", $"{a} strong, and the ground is shaking!"), 1),
            What.RoundOpens => new Line($"{(b == Show.Order.Length ? "Last round" : $"Round {b}")}, {RoundName((Kind)a)}! {Shout((Kind)a)}", 3),
            What.GatePassed when b >= 3 => new Line(Pick(ref dice, $"{b} gaps in a row!", $"That is {b} in a row, what a herd!", $"{b} straight! Nobody steers alone today."), 2),
            What.GatePassed => new Line(Pick(ref dice, "Through the gap!", "Clean through!", "They squeeze through!", "Right down the middle!"), 1),
            What.GateMissed => new Line(Pick(ref dice, "Into the fence! Shake it off.", "Oh, that fence was not in the plan!", "Splinters everywhere! Steer together!"), 2),
            What.RunDone => new Line(a == b ? $"All {b} gaps! A perfect run!" : a == 0 ? "Every fence found its herd. On we go!" : $"{a} of {b} gaps. The herd made it home!", 3),
            What.RopeLead => new Line(Pick(ref dice, $"{Teams.SideNames[a]} take the rope!", $"Now {Teams.SideNames[a]} are ahead!", $"It swings to {Teams.SideNames[a]}!"), 1),
            What.RopeNear => new Line(Pick(ref dice, $"{Teams.SideNames[a]} have it nearly over the line!", $"One more heave for {Teams.SideNames[a]}!"), 2),
            What.RopeWon => new Line($"{Teams.SideNames[a]} win the rope in {b} seconds!", 3),
            What.RopeDraw => new Line("Nobody gives a step! The rope is a draw.", 3),
            What.BeatTogether => new Line(a >= 60 ? $"{a} per cent on the beat. Listen to that stomp!" : $"{a} per cent on the beat. Find each other!", 1),
            What.BeatDark => new Line("Here it comes: the drum stops. Keep the beat!", 2),
            What.BeatBack => new Line(a >= 50 ? $"The drum is back, and {a} per cent never lost it!" : $"The drum is back! {a} per cent kept the beat in the dark.", 2),
            What.BeatDone => new Line($"{a} per cent on the beat, and {Teams.Names[b]} stomped best!", 3),
            What.MusterLocked when b == 1 => new Line($"{Teams.Names[a]} are together first, in {c} seconds!", 2),
            What.MusterLocked => new Line($"{Teams.Names[a]} are together, {Ordinals[Math.Clamp(b - 1, 0, 3)]}!", 1),
            What.MusterDone => new Line(a == Teams.Count ? "Every team found its people!" : a == 0 ? "Nobody found their team. It is a big hall!" : a == 1 ? "One team found its people in time!" : $"{a} teams found each other in time!", 3),
            What.Standings when c == 0 => null,
            What.Standings when b == 0 => new Line("It is level at the top!", 2),
            What.Standings => new Line($"{Teams.Names[a]} lead by {b}, with {(c == 1 ? "one round" : $"{c} rounds")} to go.", 2),
            What.Winner when a < 0 => new Line("A shared win at the top. What a stampede!", 3),
            What.Winner => new Line($"{Teams.Names[a]} win the stampede by {b}!", 3),
            _ => null,
        };
    }

    /// <summary>
    /// What a language model may know when it writes a line after a round. Everything in it comes from the rules, and it has no name that a
    /// person typed.
    /// </summary>
    public static string Sheet(Show show, News last)
    {
        var done = show.Phase == Phase.Final;
        var dice = new Dice(1);
        var sheet = new StringBuilder();
        sheet.AppendLine(done ? "The show is over." : $"Round {show.Index + 1} of {Show.Order.Length}, {RoundName(Show.Order[show.Index])}, has just ended.");
        sheet.AppendLine($"What happened: {Ready(last, ref dice)?.Text}");
        sheet.AppendLine(TruthOf(show, last).Went switch
        {
            1 => "How it went: it could not have gone better.",
            -1 => "How it went: badly.",
            _ => "How it went: neither perfectly nor badly. Do not call it perfect, and do not call it a disaster.",
        });

        if (!done)
        {
            sheet.AppendLine($"Points in this round: {Row(show.Gained)}.");
        }

        sheet.AppendLine($"Points in all: {Row(show.Scores)}.");
        sheet.AppendLine($"The herd: {show.Herd.Here} animals. Red and Gold are one half of the hall, Blue and Green the other.");

        if (!done && show.Index + 1 < Show.Order.Length)
        {
            sheet.AppendLine($"Next: {RoundName(Show.Order[show.Index + 1])}.");
        }

        return sheet.ToString();
    }

    /// <summary>What a written line about this moment is held against.</summary>
    public static Truth TruthOf(Show show, News last)
    {
        var top = show.Scores.Max();
        var leaders = Enumerable.Range(0, Teams.Count).Where(team => show.Scores[team] == top).ToHashSet();
        var went = last.What switch
        {
            What.RunDone => last.A == last.B ? 1 : last.A <= last.B / 4 ? -1 : 0,
            What.BeatDone => last.A >= 90 ? 1 : last.A < 35 ? -1 : 0,
            What.MusterDone => last.A == Teams.Count ? 1 : last.A == 0 ? -1 : 0,
            _ => 0,
        };
        return new Truth(leaders, leaders.Count > 1 || last.What == What.RopeDraw, went);
    }

    // What a line may only say when the rules agree. A model likes to call a middling round perfect
    private static readonly string[] Perfect = ["perfect", "flawless", "faultless", "spotless", "clean sweep", "every gap", "never missed", "without a miss", "not a single miss"];
    private static readonly string[] Bad = ["disaster", "terrible", "awful", "hopeless", "dreadful", "shambles", "catastrophe", "worst"];
    private static readonly string[] Level = ["tied", " tie", "level", "neck and neck", "dead heat", "all square", "draw"];
    private static readonly Regex Leading = new(@"\b(Red|Gold|Blue|Green)\b(?:\s+\w+)?\s+(?:leads?|leading|is ahead|are ahead|on top|in front)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether a written line may be said: it is one short line, every number in it is in the sheet it was written from, so the model can't
    /// make up a score, and it claims nothing that <paramref name="truth"/> denies: a perfect or a dreadful round, a draw, or a team in front.
    /// </summary>
    public static bool Holds(string line, string sheet, Truth? truth = null)
    {
        if (truth != null)
        {
            bool Says(string[] words) => words.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase));

            if ((truth.Went != 1 && Says(Perfect)) || (truth.Went != -1 && Says(Bad)) || (!truth.IsLevel && Says(Level)))
            {
                return false;
            }

            foreach (Match match in Leading.Matches(line))
            {
                if (!truth.Leaders.Contains(Array.FindIndex(Teams.Names, name => name.Equals(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase))))
                {
                    return false;
                }
            }
        }

        if (line.Length is 0 or > 220 || line.Contains('\n') || line.Contains('«') || line.Contains('»'))
        {
            return false;
        }

        // A number written in words can't be compared with the sheet, so a line that has one is not said
        if (line.Split(' ', ',', '.', '!', '?', '-', ';', ':').Any(word => NumberWords.Contains(word)))
        {
            return false;
        }

        var known = Numbers(sheet).ToHashSet(StringComparer.Ordinal);
        return Numbers(line).All(known.Contains);
    }

    // "One" is left out: it is said of many things that are no score, such as one herd
    private static readonly HashSet<string> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen",
        "seventeen", "eighteen", "nineteen", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety", "hundred", "thousand",
        "million", "dozen", "double", "twice", "half",
    };

    private static IEnumerable<string> Numbers(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                continue;
            }

            var start = i;

            while (i < text.Length && char.IsAsciiDigit(text[i]))
            {
                i++;
            }

            yield return text[start..i].TrimStart('0') is { Length: > 0 } number ? number : "0";
        }
    }

    private static string Row(int[] points) => string.Join(", ", points.Select((p, team) => $"{Teams.Names[team]} {p}"));

    private static string Pick(ref Dice dice, params string[] lines) => lines[(int)(dice.Next() % (uint)lines.Length)];
}
