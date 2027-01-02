/// <summary>What a model hands in: which findings make the story, and the words around their figures. A figure is written as its key in braces, such as {b.change}.</summary>
public sealed class Draft
{
    public string Headline { get; set; } = "";

    public string Standfirst { get; set; } = "";

    public List<DraftPart> Parts { get; set; } = [];
}

public sealed class DraftPart
{
    public string Finding { get; set; } = "";

    public string Heading { get; set; } = "";

    public List<string> Sentences { get; set; } = [];
}

/// <summary>A stretch of a sentence: words, or one figure.</summary>
/// <param name="Fact">The key of the figure, or null for words.</param>
public sealed record Piece(string Text, string? Fact = null);

/// <summary>A printed sentence.</summary>
/// <param name="Marks">The labels of the part's chart that light up while it is read.</param>
/// <param name="IsDesk">The desk wrote it from a fixed pattern, because no model's sentence could be printed in its place.</param>
public sealed record Line(IReadOnlyList<Piece> Pieces, IReadOnlyList<string> Marks, bool IsDesk);

public sealed record Part(string Finding, string Heading, Chart Chart, IReadOnlyList<Line> Lines);

/// <summary>
/// A story as it is kept and shown, to its owner and to anybody the owner gives its link. It holds the names of columns and groups, and sums, averages and counts with their workings.
/// It holds no row of the file. Where a group or a date has a single row, that group's figure is that row's number.
/// </summary>
/// <param name="Facts">The figures that the printed sentences carry.</param>
/// <param name="LeftOut">Why each of the model's sentences that is not printed was refused.</param>
/// <param name="IsDeskOnly">No model's words are in it: every printed sentence and every heading is the desk's own.</param>
public sealed record Story(Line Headline, Line Standfirst, IReadOnlyList<Part> Parts, IReadOnlyList<Fact> Facts, IReadOnlyList<string> Limits, IReadOnlyList<string> LeftOut, bool IsDeskOnly, int Rows, int Columns)
{
    /// <summary>Every word of the story that a reader sees, for the check before it gets a link.</summary>
    public IEnumerable<string> Words() => new[] { Text(Headline), Text(Standfirst) }
        .Concat(Parts.SelectMany(p => p.Lines.Select(Text).Append(p.Heading).Append(p.Chart.Title).Append(p.Chart.XName).Append(p.Chart.YName).Append(p.Chart.Note).Concat(p.Chart.Labels).Concat((p.Chart.Levels ?? []).Select(l => l.Label)).Concat(p.Chart.Series.Select(s => s.Name))))
        .Concat(Facts.SelectMany(f => f.Working.Terms.Select(t => t.Name).Append(f.Name)))
        .Concat(Limits)
        .Where(w => w.Length > 0)
        .Distinct(StringComparer.Ordinal);

    public string Title => Text(Headline);

    private string Text(Line line) => string.Concat(line.Pieces.Select(p => p.Fact == null ? p.Text : Facts.FirstOrDefault(f => f.Key == p.Fact)?.Text ?? ""));
}

/// <summary>Reads a draft as an editor would, and prints only what the desk's own figures bear out.</summary>
public static partial class Editor
{
    public const int MostParts = 5;
    public const int MostLines = 3;
    public const int LongestHeadline = 110;
    public const int LongestStandfirst = 260;
    public const int LongestSentence = 260;
    public const int LongestHeading = 48;

    public const string OwnNumber = "It gave a number that the desk did not supply.";
    public const string NoFigure = "It carried no figure that could be checked.";
    public const string UnknownFigure = "It asked for a figure that the desk does not have.";
    public const string SaysWhy = "It said why something happened, which the file cannot show.";
    public const string SaysNext = "It said what comes next, which the file cannot show.";
    public const string WrongWay = "Its words and its figure pointed in different directions.";
    public const string WrongName = "It put a figure beside a name that the figure is not about.";
    public const string TooLong = "It was too long.";
    public const string TooMany = "Its part already had as many sentences as a part holds.";
    public const string NoRoom = "Its part was one too many for a story, or was a second part about the same finding.";
    public const string Unprintable = "It was empty, or it held a link, an address, a phone number, a line break or markup.";

    [GeneratedRegex(@"\{([a-z]\.[a-z]+)\}")]
    private static partial Regex Key { get; }

    [GeneratedRegex(@"\b(zero|one(?! +((day|week|month|quarter|year) +)?to the next)|ones|both|once|single|pair|percentage|trillions?|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundreds?|thousands?|millions?|billions?|half|halved|halves|thirds?|a quarter|quarter of|double[ds]?|doubling|twice|triple[ds]?|tripling|dozens?|percent|per cent|second|fourth|fifth|sixth|seventh|eighth|ninth|tenth|majority|minority|most of|nearly all|almost all|none of|couple|several|handful)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberWord { get; }

    // "From one month to the next" counts nothing, so that "one" is let through. The word between may be a blank by then: a column called Month is a name of the file

    [GeneratedRegex(@"\b(because|due to|thanks to|caus(e|es|ed|ing)|driven by|drove|drives|as a result|result of|results? in|led to|leads to|leading to|explains?|explained by|owing to|why|thanks|blame[ds]?|credit(ed)? to|fuell?ed|sparked|triggered|prompted)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Cause { get; }

    [GeneratedRegex(@"\b(will|won't|shall|going to|expect(s|ed|ing)?|forecasts?|predict(s|ed|ion)?|likely to|set to|on track|next year|next month|next quarter|outlook|projected)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Future { get; }

    [GeneratedRegex(@"\b(rose|rise[sn]?|rising|grew|grow(s|n|th|ing)?|increas(e|es|ed|ing)|climb(s|ed|ing)?|gain(s|ed|ing)?|jump(s|ed|ing)?|surg(e|es|ed|ing)|soar(s|ed|ing)?|improv(e|es|ed|ing|ement)|overshot|overran|overrun|overspen[dt]|leap(s|t|ed|ing)?|rocket(s|ed|ing)?|boom(s|ed|ing)?|recover(s|ed|y|ing)?|rebound(s|ed|ing)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Rising { get; }

    [GeneratedRegex(@"\b(fell|fall(s|en|ing)?|drop(s|ped|ping)?|declin(e|es|ed|ing)|decreas(e|es|ed|ing)|slid|slip(s|ped|ping)?|shrank|shrink(s|ing)?|shrunk|lost|loses?|loss(es)?|dip(s|ped|ping)?|plung(e|es|ed|ing)|sank|sink(s|ing)?|undershot|underspen[dt]|shortfall|collaps(e|es|ed|ing)|crash(es|ed|ing)?|slump(s|ed|ing)?|tumbl(e|es|ed|ing)|plummet(s|ed|ing)?|slide[sd]?|sliding|weaken(s|ed|ing)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Falling { get; }

    [GeneratedRegex(@"\b(up|higher|more|above|ahead|over|exceed(s|ed|ing)?|beat|topped)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Upward { get; }

    [GeneratedRegex(@"\b(down|lower|less|fewer|below|behind|under|short)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Downward { get; }

    [GeneratedRegex(@"\b(highest|biggest|largest|greatest|most|top|best|strongest|leads?|led|leading|peak(s|ed)?|busiest)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex High { get; }

    [GeneratedRegex(@"\b(lowest|smallest|least|bottom|worst|weakest|fewest|trail(s|ed|ing)?|quietest|slowest)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Low { get; }

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(January|February|March|April|May|June|July|August|September|October|November|December|Jan|Feb|Mar|Apr|Jun|Jul|Aug|Sep|Oct|Nov|Dec)(?: ((?:19|20)\d\d))?(?![\p{L}\p{N}])", RegexOptions.CultureInvariant)]
    private static partial Regex MonthWord { get; }

    /// <summary>The story from the desk's findings and a model's draft. Without a draft, or where a draft's words are refused, the desk's own sentences are printed.</summary>
    public static Story Edit(Sheet sheet, Reading reading, Draft? draft)
    {
        var leftOut = new List<string>();
        var parts = new List<(Finding Finding, Part Part, bool IsDesk)>();

        foreach (var written in draft?.Parts ?? [])
        {
            var finding = reading.Findings.FirstOrDefault(f => f.Id == (written.Finding ?? "").Trim().ToLowerInvariant());

            if (finding == null || parts.Count == MostParts || parts.Any(p => p.Finding == finding))
            {
                leftOut.AddRange((written.Sentences ?? []).Select(_ => finding == null ? UnknownFigure : NoRoom));
                continue;
            }

            var lines = new List<Line>();

            foreach (var sentence in written.Sentences ?? [])
            {
                if (lines.Count == MostLines)
                {
                    leftOut.Add(TooMany);
                }
                else if (WhyNot(sentence, [finding], LongestSentence) is { } reason)
                {
                    leftOut.Add(reason);
                }
                else
                {
                    lines.Add(Printed(sentence, [finding], isDesk: false));
                }
            }

            var isOwnHeading = WhyNotHeading(written.Heading ?? "", finding) != null;
            parts.Add((finding, new Part(finding.Id, isOwnHeading ? finding.Title : written.Heading!.Trim(), finding.Chart, lines.Count > 0 ? lines : DeskLines(finding)), isOwnHeading && lines.Count == 0));
        }

        // A story has at least three parts when the file gives that many findings
        foreach (var finding in reading.Findings.Where(f => parts.All(p => p.Finding != f)).Take(Math.Max(0, 3 - parts.Count)))
        {
            parts.Add((finding, new Part(finding.Id, finding.Title, finding.Chart, DeskLines(finding)), true));
        }

        var told = parts.Select(p => p.Finding).ToList();
        var headline = Top(draft?.Headline, told, LongestHeadline, leftOut) ?? Printed(told[0].Head, told, isDesk: true);
        var standfirst = Top(draft?.Standfirst, told, LongestStandfirst, leftOut) ?? Printed(told.Count > 1 ? $"{told[1].Head}." : told[0].Plain[0], told, isDesk: true);
        var printed = parts.SelectMany(p => p.Part.Lines).Append(headline).Append(standfirst).SelectMany(l => l.Pieces).Select(p => p.Fact).OfType<string>().ToHashSet();

        // The closing part is about the findings that are told: a column that only an untold finding uses plays no part in this story
        var limits = reading.Amounts == null ? reading.Limits : Limits.Of(sheet, reading.Amounts, reading.Time, reading.Groups ?? [], told);
        var isDeskOnly = headline.IsDesk && standfirst.IsDesk && parts.All(p => p.IsDesk);
        return new Story(headline, standfirst, [.. parts.Select(p => p.Part)], [.. reading.Findings.SelectMany(f => f.Facts).Where(f => printed.Contains(f.Key))], limits, leftOut, isDeskOnly, sheet.Rows.Count, sheet.Columns.Count);
    }

    /// <summary>Whether a file gave enough for a story at all.</summary>
    public static string? WhyNoStory(Reading reading) => reading.Findings.Count == 0 ? "The file has nothing that a story can be told around. It needs a column of numbers, or a column whose values repeat." : null;

    private static Line? Top(string? text, IReadOnlyList<Finding> told, int longest, List<string> leftOut)
    {
        if (text is not { Length: > 0 })
        {
            return null;
        }

        if (WhyNot(text, told, longest) is { } reason)
        {
            leftOut.Add(reason);
            return null;
        }

        return Printed(text, told, isDesk: false);
    }

    private static List<Line> DeskLines(Finding finding) => [.. finding.Plain.Take(MostLines).Select(p => Printed(p, [finding], isDesk: true))];

    private static Line Printed(string sentence, IReadOnlyList<Finding> about, bool isDesk)
    {
        var facts = about.SelectMany(f => f.Facts).ToDictionary(f => f.Key);
        var labels = about.SelectMany(f => f.Chart.Labels.Concat((f.Chart.Levels ?? []).Select(l => l.Label))).ToHashSet(StringComparer.Ordinal);
        var pieces = new List<Piece>();
        var at = 0;

        foreach (Match key in Key.Matches(sentence.Trim()))
        {
            if (key.Index > at)
            {
                pieces.Add(new Piece(sentence.Trim()[at..key.Index]));
            }

            pieces.Add(new Piece(facts[key.Groups[1].Value].Text, key.Groups[1].Value));
            at = key.Index + key.Length;
        }

        if (at < sentence.Trim().Length)
        {
            pieces.Add(new Piece(sentence.Trim()[at..]));
        }

        var marks = pieces.Where(p => p.Fact != null).SelectMany(p => facts[p.Fact!].Marks).Where(labels.Contains).Distinct(StringComparer.Ordinal).ToList();
        return new Line(pieces, marks, isDesk);
    }

    /// <summary>Why a model's sentence is not printed, or null when it is.</summary>
    /// <param name="about">The findings whose figures and names the sentence may use.</param>
    public static string? WhyNot(string? sentence, IReadOnlyList<Finding> about, int longest)
    {
        sentence = (sentence ?? "").Trim();

        if (sentence.Length == 0 || sentence.Any(char.IsControl) || sentence.Contains('<') || Decency.Address(Key.Replace(sentence, " ")) != null)
        {
            return Unprintable;
        }

        if (sentence.Length > longest)
        {
            return TooLong;
        }

        var facts = about.SelectMany(f => f.Facts).ToDictionary(f => f.Key);
        var keys = Key.Matches(sentence);

        if (keys.Any(k => !facts.ContainsKey(k.Groups[1].Value)) || Key.Replace(sentence, "").IndexOfAny(['{', '}']) >= 0)
        {
            return UnknownFigure;
        }

        if (keys.Count == 0)
        {
            return NoFigure;
        }

        // The sentence with spaces where its keys and the file's own names stand, so that a place in it is the same place in the sentence
        var bare = WithoutNames(Key.Replace(sentence, key => new string(' ', key.Length)), about.SelectMany(f => f.Names));

        if (bare.Any(char.IsDigit) || NumberWord.IsMatch(bare))
        {
            return OwnNumber;
        }

        if (Cause.IsMatch(bare))
        {
            return SaysWhy;
        }

        if (Future.IsMatch(bare))
        {
            return SaysNext;
        }

        var used = keys.Select(k => facts[k.Groups[1].Value]).ToList();

        if (!PointsItsWay(bare, keys, facts))
        {
            return WrongWay;
        }

        // "Highest" and "lowest" are claims too. Only a figure that the desk found to be an extreme may stand in a sentence that makes one
        if (High.IsMatch(bare) && !used.Any(f => f.Says == Says.Top || f.Also == Says.Top) || Low.IsMatch(bare) && !used.Any(f => f.Says == Says.Bottom || f.Also == Says.Bottom))
        {
            return WrongWay;
        }

        return IsBesideItsName(sentence, keys, facts, about) ? null : WrongName;
    }

    /// <summary>
    /// Whether the words of a sentence point the way its figures point. A rise is printed without a sign, so the words have to say which way it went.
    /// A word that states a direction (rose, fell, climbed) needs a figure that went that way in the sentence: a rise or a fall, or two figures of one finding
    /// that the desk can set against each other, such as its first and its last. And for each rise or fall, the nearest word of direction, weak ones such as
    /// "above" and "below" too, has to be its own: "revenue fell [a rise] while returns rose [a fall]" is refused for both figures.
    /// </summary>
    private static bool PointsItsWay(string bare, MatchCollection keys, Dictionary<string, Fact> facts)
    {
        var words = new (Regex Found, bool IsUp, bool IsStrong)[] { (Rising, true, true), (Falling, false, true), (Upward, true, false), (Downward, false, false) }
            .SelectMany(kind => kind.Found.Matches(bare).Select(m => (At: m.Index, End: m.Index + m.Length, kind.IsUp, kind.IsStrong))).ToList();
        var used = keys.Select(k => (Key: k, Fact: facts[k.Groups[1].Value])).ToList();
        var ways = used.Select(u => u.Fact.Says).Where(says => says is Says.Up or Says.Down).ToHashSet();

        // Two plain figures that the desk compared give a direction too: "climbed from [first] to [last]" is checked against which of the two is larger
        foreach (var (from, to) in new[] { ("first", "last"), ("before", "after"), ("planned", "came") })
        {
            foreach (var later in used.Select(u => u.Fact).Where(f => f.Key.EndsWith($".{to}", StringComparison.Ordinal)))
            {
                if (used.Select(u => u.Fact).FirstOrDefault(f => f.Key == $"{later.Key[..later.Key.IndexOf('.')]}.{from}") is { } earlier && later.Value != earlier.Value)
                {
                    ways.Add(later.Value > earlier.Value ? Says.Up : Says.Down);
                }
            }
        }

        if (words.Any(word => word.IsStrong && !ways.Contains(word.IsUp ? Says.Up : Says.Down)))
        {
            return false;
        }

        foreach (var (key, fact) in used.Where(u => u.Fact.Says is Says.Up or Says.Down))
        {
            // Of two words equally near, the one that states the direction counts, and then the one before the figure: "fell [figure] over the year"
            var nearest = words
                .OrderBy(word => word.End <= key.Index ? key.Index - word.End : Math.Abs(word.At - (key.Index + key.Length)))
                .ThenByDescending(word => word.IsStrong)
                .ThenBy(word => word.At)
                .Select(word => (bool?)word.IsUp)
                .FirstOrDefault();

            if (nearest != (fact.Says == Says.Up))
            {
                return false;
            }
        }

        return true;
    }

    public static string? WhyNotHeading(string heading, Finding finding)
    {
        heading = heading.Trim();

        if (heading.Length is 0 or > LongestHeading || heading.Any(char.IsControl) || heading.IndexOfAny(['{', '}', '<']) >= 0 || Decency.Address(heading) != null)
        {
            return Unprintable;
        }

        var bare = WithoutNames(heading, finding.Names);

        if (bare.Any(char.IsDigit) || NumberWord.IsMatch(bare))
        {
            return OwnNumber;
        }

        if (Cause.IsMatch(bare) || Future.IsMatch(bare))
        {
            return SaysWhy;
        }

        // A heading has no figure of its own, so it may only point the way that one of the finding's figures points
        return Rising.IsMatch(bare) && finding.Facts.All(f => f.Says != Says.Up) || Falling.IsMatch(bare) && finding.Facts.All(f => f.Says != Says.Down) ? WrongWay : null;
    }

    /// <summary>
    /// The sentence with spaces in place of the names that the file itself gave, so that a year in a label is not taken for a number of the model's own.
    /// A month's label may be written with the month in full: "December 2025" for "Dec 2025".
    /// </summary>
    private static string WithoutNames(string text, IEnumerable<string> names)
    {
        var known = names.Where(IsAName).ToList();

        foreach (var name in known.Concat(known.Select(Times.LongMonth).OfType<string>()).Distinct(StringComparer.Ordinal).OrderByDescending(n => n.Length))
        {
            text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])", found => new string(' ', found.Length), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        return text;
    }

    /// <summary>Whether a label can be told from a number of the model's own: one with a letter, or as long as a year.</summary>
    private static bool IsAName(string label) => label.Any(char.IsLetter) || label.Length >= 4;

    /// <summary>
    /// Whether every figure that is about one or two groups or stretches of time has one of them as the last name before it or the first name after it.
    /// "North led with [South's figure]" and "came to [the figure of 2020] in 2023" are the mistakes this refuses. The names are those of all groups of the
    /// findings, also of groups that a chart has no room for, and a month counts as named by its name alone or in full ("December" for "Dec 2025").
    /// A sentence that names no group at all passes: "that is [figure] above plan" follows a sentence that said whose figure it is.
    /// </summary>
    private static bool IsBesideItsName(string sentence, MatchCollection keys, Dictionary<string, Fact> facts, IReadOnlyList<Finding> about)
    {
        var labels = about.SelectMany(f => f.Labels ?? f.Chart.Labels).Where(IsAName).Distinct(StringComparer.Ordinal).ToList();
        var known = labels.ToHashSet(StringComparer.Ordinal);
        var named = new List<(int At, int End, IReadOnlyList<string> Labels)>();

        foreach (var label in labels.OrderByDescending(l => l.Length))
        {
            // A label of four or more characters is a name in any case, so that "north led with" South's figure is refused too. A shorter one only as the file spells it: "no" is not the answer No
            foreach (Match found in Regex.Matches(sentence, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(label)}(?![\p{{L}}\p{{N}}])", label.Length >= 4 ? RegexOptions.IgnoreCase | RegexOptions.CultureInvariant : RegexOptions.CultureInvariant))
            {
                Name(found, [label]);
            }
        }

        foreach (Match found in MonthWord.Matches(sentence))
        {
            var month = Times.MonthOf(found.Groups[1].Value);
            var year = found.Groups[2].Success ? int.Parse(found.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
            var meant = labels.Where(l => Times.MonthOfLabel(l) is { } labelled && labelled.Month == month && (year == 0 || labelled.Year == 0 || labelled.Year == year)).ToList();

            // "December" in a file with two Decembers names neither of them
            Name(found, meant.Count == 1 ? meant : []);
        }

        foreach (Match key in keys)
        {
            var marks = facts[key.Groups[1].Value].Marks.Where(known.Contains).ToList();

            if (marks.Count == 0 || named.Count == 0)
            {
                continue;
            }

            // The name it belongs to is the last one before it or the first one after it: "Legal had {x}", "{x} in Dec 2025"
            var before = named.Where(n => n.End <= key.Index).OrderByDescending(n => n.End).Select(n => n.Labels).FirstOrDefault();
            var after = named.Where(n => n.At >= key.Index + key.Length).OrderBy(n => n.At).Select(n => n.Labels).FirstOrDefault();

            if (!(before ?? []).Intersect(marks, StringComparer.Ordinal).Any() && !(after ?? []).Intersect(marks, StringComparer.Ordinal).Any())
            {
                return false;
            }
        }

        return true;

        // "Mar 2025" is not also a mention of a label "Mar"
        void Name(Match found, IReadOnlyList<string> meant)
        {
            if (!named.Any(n => found.Index < n.End && n.At < found.Index + found.Length))
            {
                named.Add((found.Index, found.Index + found.Length, meant));
            }
        }
    }
}

/// <summary>What may be shown to somebody who did not write it.</summary>
public static partial class Decency
{
    private const double Limit = 0.35;

    [GeneratedRegex(@"://|@|\bwww\.|[\p{L}\p{N}-]{2,}\.\p{L}{2,}|\b(dot|at)\s+(com|net|org|gmail|hotmail|outlook|yahoo)\b|\+?\d(?:[\s().-]*\d){8,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Reach { get; }

    /// <param name="scores">What a moderation model found, from 0 to 1. An answer without any score does not pass, and neither does one with a score that is not a number.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count > 0 && found.All(s => s.Score < Limit);
    }

    /// <summary>The first thing in a text that could reach a person or a site: a link, an address, a phone number. Null when there is none.</summary>
    public static string? Address(string text) => Reach.Match(text) is { Success: true } found ? found.Value : null;
}
