/// <summary>One line or one set of bars in a chart. A value is null where the file has nothing.</summary>
public sealed record Series(string Name, IReadOnlyList<double?> Values, IReadOnlyList<string> Texts);

/// <summary>A chart ready to draw. The browser decides nothing about it. It holds sums, averages and counts, and never the two numbers of one row.</summary>
/// <param name="Kind">"columns", "line", "bars", "pair" or "grid".</param>
/// <param name="Grid">For "grid": how many rows fall in each square, for two columns set against each other.</param>
/// <param name="Note">What the chart leaves out, in words, or nothing.</param>
/// <param name="Levels">Lines across the chart that a sentence can light up, such as the typical month.</param>
public sealed record Chart(string Kind, string Title, IReadOnlyList<string> Labels, IReadOnlyList<Series> Series, Grid? Grid, string XName, string YName, string Note, IReadOnlyList<Level>? Levels = null);

/// <summary>
/// Two columns set against each other without any row's numbers: the plane is cut into squares, and each square says how many rows fall in it.
/// The edges are round numbers at or beyond the smallest and largest value, so they are not a row's numbers either.
/// </summary>
/// <param name="Cells">For each square with rows in it: its column from the left, its row from the bottom, and how many rows it holds.</param>
public sealed record Grid(int Columns, int Rows, double XFrom, double XTo, double YFrom, double YTo, IReadOnlyList<int[]> Cells);

/// <summary>A value that a chart can draw a line at, with its name.</summary>
public sealed record Level(string Label, double Value, string Text);

/// <summary>Something true about the file that a story can be told around.</summary>
/// <param name="Id">One letter. A draft names the finding and its figures by it.</param>
/// <param name="Head">The finding as a headline that the desk wrote itself, with its figures as {keys}.</param>
/// <param name="Plain">The finding as sentences that the desk wrote itself. They stand in when a model's sentences are refused.</param>
/// <param name="Names">Names from the file that belong to this finding: its columns and the labels of its groups. A sentence may use them as they are.</param>
/// <param name="Weight">How much there is to tell. The heaviest findings are offered first.</param>
/// <param name="Labels">The label of every group or stretch of time of the finding, also of those that its chart has no room for. A figure about one of them has to stand beside it.</param>
public sealed record Finding(string Id, string Kind, string Title, string Head, IReadOnlyList<string> Plain, Chart Chart, IReadOnlyList<Fact> Facts, IReadOnlyList<string> Names, double Weight, IReadOnlyList<string>? Labels = null);

/// <summary>A column to add up, average or count.</summary>
/// <param name="Op">"sum", "mean" or "count".</param>
public sealed record Amount(int Column, string Name, string Op, string Unit, bool IsRating)
{
    /// <summary>What the amount of all rows is called.</summary>
    public string Whole => Op switch
    {
        "sum" => $"Total {Name}",
        "mean" => $"Average {Name}",
        _ => "Rows",
    };

    /// <summary>The amount as a sentence names it: a column that is averaged says so.</summary>
    public string Said => Op switch
    {
        "sum" => Name,
        "mean" => $"Average {Name}",
        _ => "The number of rows",
    };
}

/// <summary>A column that puts rows in groups: stretches of time, or the values of a text column.</summary>
public sealed record Dim(int Column, string Name, Grain Grain, bool IsTime);

/// <summary>What the desk made of a file before anybody wrote a word.</summary>
/// <param name="Limits">What the file cannot tell, written for all findings that are offered. A story writes its own for the findings it tells.</param>
/// <param name="Refused">Findings that were left out because one of their figures did not come out of the rows a second time.</param>
public sealed record Reading(IReadOnlyList<Finding> Findings, IReadOnlyList<string> Limits, int Refused, IReadOnlyList<Amount>? Amounts = null, Dim? Time = null, IReadOnlyList<Dim>? Groups = null);

/// <summary>A first or last stretch of time that the file's days do not fill, such as a June whose rows end on the 5th.</summary>
/// <param name="First">The label of a first stretch that begins after its start, or null.</param>
/// <param name="Last">The label of a last stretch that ends before its end, or null.</param>
/// <param name="IsLeftOut">Whether enough whole stretches are left to tell change over time without these.</param>
public sealed record Cover(string? First, string? Last, DateTime From, DateTime To, bool IsLeftOut);

/// <summary>Finds what is in a file. All arithmetic of a story is done here and checked again by <see cref="Proofs"/>.</summary>
public static partial class Desk
{
    public const int MostFindings = 9;
    private const int MostBars = 12;
    private const int GridColumns = 16;
    private const int GridRows = 10;

    // "Order no", "Invoice number" and "#" name a code. "Number of orders", "No. of returns" and "# of visits" name an amount, so these words count only at the end of a name
    [GeneratedRegex(@"(^|[\s\-#])(id|code|zip|postcode|postal|phone|sku|index|row|key)($|[\s\-.])|(^|[\s\-])(no|nr|num|number)\.?\s*$|#\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IdName { get; }

    // A column of whole numbers from 1 to 5 with such a name counts things and is no score
    [GeneratedRegex(@"\b(quantit(y|ies)|qty|units?|items?|counts?|pieces|pcs|orders|sold|bought|visits|returns|number|amount|total|purchases|tickets|seats|people|headcount|staff|guests|nights|rooms)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountedName { get; }

    [GeneratedRegex(@"%|percent|\brate\b|ratio|average|\bavg\b|\bmean\b|price|score|rating|margin|share|\bage\b|temperature|satisf|\bnps\b|stars|\bdays?\b|\bhours?\b|\bminutes?\b|duration|\btime\b|weight|height|distance", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AveragedName { get; }

    [GeneratedRegex(@"rating|score|satisf|\bnps\b|stars|likely|recommend|agree|quality", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RatingName { get; }

    [GeneratedRegex(@"revenue|sales|income|turnover|amount|cost|spend|spent|profit|value|budget|actual|eur|usd|gbp|€|\$|£", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MoneyName { get; }

    // Whole words: "Plants sold" is no plan and "Priority" is not "prior"
    [GeneratedRegex(@"\b(budget(ed|s)?|plan(ned|s)?|targets?|forecasts?|goal|expected|quota|last year|previous|prior)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlanName { get; }

    [GeneratedRegex(@"\b(actuals?|spent|spend|spending|revenue|sales|results?|outcome|achieved|real|this year|current)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RealName { get; }

    private sealed record Group(string Label, double Value, int Rows, DateTime? Start);

    private sealed class Made
    {
        public required string Kind { get; init; }
        public required string Title { get; init; }
        public required string Head { get; init; }
        public required IReadOnlyList<string> Plain { get; init; }
        public required Chart Chart { get; init; }
        public required List<Fact> Facts { get; init; }
        public required IEnumerable<string> Names { get; init; }
        public required double Weight { get; init; }
        public IEnumerable<string> Labels { get; init; } = [];
    }

    /// <param name="proof">The rows that every figure is taken from a second time: the file's own, unless a test gives others to see that a figure which does not come out again is refused.</param>
    public static Reading Read(Sheet sheet, Sheet? proof = null)
    {
        var amounts = Amounts(sheet);
        var time = TimeOf(sheet);
        var groups = GroupsOf(sheet, time != null);
        var made = new List<Made>();

        foreach (var (amount, place) in amounts.Take(3).Select((a, i) => (a, i)))
        {
            if (time != null)
            {
                made.AddRange(OverTime(sheet, amount, time, isFirst: place == 0));
            }

            foreach (var dim in groups.Take(place == 0 ? 2 : 1))
            {
                made.AddRange(ByGroup(sheet, amount, dim, isFirst: place == 0));
            }

            if (amount.IsRating && Scores(sheet, amount) is { } scores)
            {
                made.Add(scores);
            }
        }

        if (Gap(sheet, amounts, groups.FirstOrDefault() ?? time) is { } gap)
        {
            made.Add(gap);
        }

        made.AddRange(Linked(sheet, amounts));

        // A file without any amount is told by how many rows each group has. A file whose amounts gave fewer than three findings gets one such count too
        foreach (var dim in groups.Take(amounts.Count == 0 ? 3 : made.Count < 3 ? 1 : 0))
        {
            made.AddRange(ByGroup(sheet, new Amount(dim.Column, "rows", "count", "", false), dim, isFirst: true));
        }

        var findings = new List<Finding>();
        var refused = 0;

        var kinds = new Dictionary<string, int>();

        // The heaviest first, but each further finding of a kind counts for less, so that a story is not five trends
        while (findings.Count < MostFindings && made.Count > 0)
        {
            var one = made.MaxBy(m => m.Weight * Math.Pow(0.7, kinds.GetValueOrDefault(m.Kind)))!;
            made.Remove(one);

            // Every figure is taken from the rows a second time, by its working alone
            if (one.Facts.Count == 0 || !one.Facts.All(f => Proofs.Holds(proof ?? sheet, f)))
            {
                refused++;
                continue;
            }

            kinds[one.Kind] = kinds.GetValueOrDefault(one.Kind) + 1;
            var id = ((char)('a' + findings.Count)).ToString();
            findings.Add(new Finding(id, one.Kind, one.Title, Keyed(one.Head, id), [.. one.Plain.Select(p => Keyed(p, id))], one.Chart, [.. one.Facts.Select(f => f with { Key = $"{id}.{f.Key}" })],
                [.. one.Names.Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)], one.Weight, [.. one.Labels.Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)]));
        }

        return new Reading(findings, Limits.Of(sheet, amounts, time, groups, findings), refused, amounts, time, groups);
    }

    private static string Keyed(string text, string id) => Regex.Replace(text, @"\{([a-z]+)\}", m => $"{{{id}.{m.Groups[1].Value}}}");

    /// <summary>The number columns that are amounts and not codes: money first, then scores, then other amounts to add up, then the rest. Within each of these they are in the file's order.</summary>
    public static IReadOnlyList<Amount> Amounts(Sheet sheet)
    {
        var amounts = new List<Amount>();

        foreach (var (column, i) in sheet.Columns.Select((c, i) => (c, i)))
        {
            var name = Cells.Spaced(column.Name);

            if (column.Kind != Kind.Number || IdName.IsMatch(name))
            {
                continue;
            }

            var values = sheet.Rows.Select(row => row[i]).OfType<double>().ToList();
            var whole = values.All(v => v == Math.Floor(v));

            // 1, 2, 3 and so on down the rows numbers them
            if (values.Count < 2 || whole && values.Count >= 5 && values.Distinct().Count() == values.Count && values.Max() - values.Min() == values.Count - 1)
            {
                continue;
            }

            // Whole numbers from 1 to 5 are a score, unless the name says that they count something: five units sold are added up
            var isRating = whole && values.Count >= 8 && values.Min() >= 0 && values.Max() <= 10 && values.Distinct().Count() >= 2 && (RatingName.IsMatch(name) || values.Min() >= 1 && values.Max() <= 5 && !CountedName.IsMatch(name));
            var op = isRating || column.Unit == "%" || AveragedName.IsMatch(name) ? "mean" : "sum";
            amounts.Add(new Amount(i, column.Name, op, column.Unit, isRating));
        }

        // What a story is most likely about comes first: money, then scores, then other amounts
        return [.. amounts.OrderBy(a => a.Op == "sum" && (a.Unit is not ("" or "%") || MoneyName.IsMatch(Cells.Spaced(a.Name))) ? 0 : a.IsRating ? 1 : a.Op == "sum" ? 2 : 3)];
    }

    /// <summary>The first date column, in stretches coarse enough that a chart can show them all.</summary>
    public static Dim? TimeOf(Sheet sheet)
    {
        foreach (var (column, i) in sheet.Columns.Select((c, i) => (c, i)))
        {
            if (column.Kind != Kind.Date)
            {
                continue;
            }

            var dates = sheet.Rows.Select(row => row[i]).OfType<DateTime>().ToList();

            foreach (var grain in new[] { column.Grain, Grain.Month, Grain.Quarter, Grain.Year }.Where(g => Coarser(g, column.Grain)))
            {
                var stretches = dates.Select(d => Times.Start(d, grain)).Distinct().Count();

                if (stretches >= 2 && stretches <= (grain == Grain.Day ? 31 : 60))
                {
                    return new Dim(i, column.Name, grain, true);
                }
            }
        }

        return null;

        static bool Coarser(Grain grain, Grain than) => grain == than || than is Grain.Day or Grain.Week || than == Grain.Month && grain != Grain.Month || than == Grain.Quarter && grain == Grain.Year;
    }

    /// <summary>The text columns whose values put rows in a handful of groups, or name each row of a short table.</summary>
    public static IReadOnlyList<Dim> GroupsOf(Sheet sheet, bool hasTime)
    {
        var dims = new List<Dim>();

        foreach (var (column, i) in sheet.Columns.Select((c, i) => (c, i)))
        {
            if (column.Kind != Kind.Text || IdName.IsMatch(Cells.Spaced(column.Name)))
            {
                continue;
            }

            var values = sheet.Rows.Select(row => row[i]).OfType<string>().ToList();
            var distinct = values.Distinct(StringComparer.Ordinal).Count();
            var isRepeated = distinct >= 2 && distinct <= 24 && values.Count >= distinct * 2;
            var namesRows = !hasTime && dims.Count == 0 && distinct == values.Count && distinct is >= 2 and <= 40 && values.Count == sheet.Rows.Count;

            if (isRepeated || namesRows)
            {
                dims.Add(new Dim(i, column.Name, Grain.Day, false));
            }
        }

        return dims;
    }

    private static List<Group> Grouped(Sheet sheet, Dim dim, Amount amount)
    {
        var sums = new Dictionary<string, (double Sum, int Rows, DateTime? Start)>(StringComparer.Ordinal);
        var order = new List<string>();

        foreach (var row in sheet.Rows)
        {
            var value = amount.Op == "count" ? row[amount.Column] != null ? 1.0 : (double?)null : row[amount.Column] as double?;

            if (row[dim.Column] is not { } cell || value is not { } number)
            {
                continue;
            }

            var label = Proofs.Label(cell, dim.Grain);

            if (!sums.TryGetValue(label, out var sum))
            {
                order.Add(label);
                sum = (0, 0, cell is DateTime date ? Times.Start(date, dim.Grain) : null);
            }

            sums[label] = (sum.Sum + number, sum.Rows + 1, sum.Start);
        }

        var groups = order.Select(label => new Group(label, amount.Op == "mean" ? sums[label].Sum / sums[label].Rows : sums[label].Sum, sums[label].Rows, sums[label].Start));
        return dim.IsTime ? [.. groups.OrderBy(g => g.Start)] : [.. groups];
    }

    private static double Whole(Sheet sheet, Amount amount)
    {
        var sum = 0.0;
        var rows = 0;

        foreach (var row in sheet.Rows)
        {
            if (amount.Op == "count" ? row[amount.Column] != null : row[amount.Column] is double)
            {
                sum += amount.Op == "count" ? 1 : (double)row[amount.Column]!;
                rows++;
            }
        }

        return amount.Op == "mean" ? sum / rows : sum;
    }

    private static Measure Of(Amount amount, Dim dim, string label) => new(amount.Op, amount.Column, [new Filter(dim.Column, label, dim.Grain)]);

    private static Measure Of(Amount amount) => new(amount.Op, amount.Column, []);

    private static Term TermOf(Amount amount, Dim dim, Group group) => new($"{amount.Said} where {dim.Name} is {group.Label}", group.Value, Print.Number(group.Value, amount.Unit), Of(amount, dim, group.Label));

    private static Fact Is(string key, string name, double value, string unit, Says says, IReadOnlyList<string> marks, Measure from) =>
        new(key, name, value, Print.Number(value, unit), Shape.Number, says, marks, new Working("is", [new Term(name, value, Print.Number(value, unit), from)]));

    private static Fact WholeFact(Sheet sheet, Amount amount)
    {
        var whole = Whole(sheet, amount);
        return amount.Op == "count"
            ? new Fact("total", "Rows", whole, Print.Count(whole), Shape.Count, Says.Plain, [], new Working("is", [new Term("Rows", whole, Print.Count(whole), Of(amount))]))
            : Is("total", amount.Whole, whole, amount.Unit, Says.Plain, [], Of(amount));
    }

    private static Fact Compare(string key, string name, string op, Term first, Term second, Says says, IReadOnlyList<string> marks, string unit = "")
    {
        var value = op switch
        {
            "minus" => first.Value - second.Value,
            "change" => (first.Value - second.Value) / Math.Abs(second.Value),
            _ => first.Value / second.Value,
        };
        var (text, shape) = op switch
        {
            "minus" => (Print.Number(Math.Abs(value), unit), Shape.Number),
            "times" => (Print.Times(value), Shape.Times),
            _ => (Print.Percent(value), Shape.Percent),
        };
        return new Fact(key, name, value, text, shape, says, marks, new Working(op, [first, second]));
    }

    private static Says Way(double change) => change > 0 ? Says.Up : change < 0 ? Says.Down : Says.Plain;

    /// <summary>The stretches of time as a chart has them: those without rows are there too, as gaps.</summary>
    private static (List<string> Labels, List<double?> Values) WithGaps(List<Group> groups, Grain grain)
    {
        var labels = new List<string>();
        var values = new List<double?>();
        var byStart = groups.ToDictionary(g => g.Start!.Value);

        for (var at = groups[0].Start!.Value; at <= groups[^1].Start!.Value && labels.Count < 400; at = Times.Next(at, grain))
        {
            // Days without rows are ordinary and are not drawn as gaps
            if (grain == Grain.Day && !byStart.ContainsKey(at))
            {
                continue;
            }

            labels.Add(Times.Label(at, grain));
            values.Add(byStart.TryGetValue(at, out var group) ? group.Value : null);
        }

        return (labels, values);
    }

    /// <summary>
    /// Whether the file's days fill its first and its last stretch of time. A file of daily rows that ends on 5 June has no whole June, and to tell June beside May would call that a fall.
    /// A stretch counts as whole when the gap to its edge is no longer than the gaps between nine in ten of the file's days, so a file of working days is not short of a weekend.
    /// </summary>
    public static Cover? CoverOf(Sheet sheet, Dim time)
    {
        if (sheet.Columns[time.Column].Grain != Grain.Day || time.Grain == Grain.Day)
        {
            return null;
        }

        var days = sheet.Rows.Select(row => row[time.Column]).OfType<DateTime>().Select(d => d.Date).Distinct().Order().ToList();

        if (days.Count < 3)
        {
            return null;
        }

        var gaps = days.Zip(days.Skip(1)).Select(s => (s.Second - s.First).Days).Order().ToList();
        var usual = gaps[(gaps.Count - 1) * 9 / 10];
        var first = days[0].AddDays(-usual) >= Times.Start(days[0], time.Grain) ? Times.Label(days[0], time.Grain) : null;
        var last = days[^1].AddDays(usual) < Times.Next(Times.Start(days[^1], time.Grain), time.Grain) ? Times.Label(days[^1], time.Grain) : null;

        if (first == null && last == null)
        {
            return null;
        }

        var whole = days.Select(d => Times.Label(d, time.Grain)).Distinct(StringComparer.Ordinal).Count(label => label != first && label != last);
        return new Cover(first, last, days[0], days[^1], whole >= 3);
    }

    private static IEnumerable<Made> OverTime(Sheet sheet, Amount amount, Dim time, bool isFirst)
    {
        var groups = Grouped(sheet, time, amount);
        var cover = CoverOf(sheet, time);

        // A stretch that the file's days do not fill is not set beside whole ones
        if (cover is { IsLeftOut: true })
        {
            groups = [.. groups.Where(g => g.Label != cover.First && g.Label != cover.Last)];
        }

        if (groups.Count < 3)
        {
            yield break;
        }

        var (labels, values) = WithGaps(groups, time.Grain);
        var chart = new Chart(labels.Count > 14 ? "line" : "columns", $"{amount.Said} by {Times.Word(time.Grain)}", labels, [new Series(amount.Said, values, [.. values.Select(v => v is { } n ? Print.Number(n, amount.Unit) : "")])], null, time.Name, amount.Name, "");
        var names = labels.Append(amount.Name).Append(time.Name);
        var word = Times.Word(time.Grain);
        var first = groups[0];
        var last = groups[^1];
        var peak = groups.MaxBy(g => g.Value)!;
        var low = groups.MinBy(g => g.Value)!;
        var facts = new List<Fact>
        {
            WholeFact(sheet, amount),
            Is("first", $"{amount.Said} {When(first)}", first.Value, amount.Unit, Says.Plain, [first.Label], Of(amount, time, first.Label)),
            Is("last", $"{amount.Said} {When(last)}", last.Value, amount.Unit, Says.Plain, [last.Label], Of(amount, time, last.Label)),
            Is("peak", $"{amount.Said} {When(peak)}, the highest {word}", peak.Value, amount.Unit, Says.Top, [peak.Label], Of(amount, time, peak.Label)),
            Is("low", $"{amount.Said} {When(low)}, the lowest {word}", low.Value, amount.Unit, Says.Bottom, [low.Label], Of(amount, time, low.Label)),
        };
        var plain = new List<string> { $"{amount.Said} came to {{first}} {When(first)} and {{last}} {When(last)}.", $"The highest {word} was {Named(peak)}, at {{peak}}, and the lowest was {Named(low)}, at {{low}}." };
        var head = $"{amount.Said} came to {{last}} {When(last)}";
        var weight = 1.0;

        if (first.Value != 0 && first.Value != last.Value)
        {
            var change = Compare("change", $"Change in {amount.Said} from {Named(first)} to {Named(last)}", "change", TermOf(amount, time, last), TermOf(amount, time, first), Way(last.Value - first.Value), [first.Label, last.Label]);
            facts.Add(change);
            head = $"{amount.Said} {(change.Value > 0 ? "rose" : "fell")} {{change}} from {Named(first)} to {Named(last)}";
            plain.Insert(1, $"That is a {(change.Value > 0 ? "rise" : "fall")} of {{change}}.");
            weight += Math.Min(1.5, Math.Abs(change.Value));
        }

        // A change to or from a stretch that the file does not fill says little, so it is told late
        if (cover is { IsLeftOut: false })
        {
            weight *= 0.5;
        }

        yield return new Made { Kind = "trend", Title = chart.Title, Head = head, Plain = plain, Chart = chart, Facts = facts, Names = names, Labels = labels, Weight = weight * (isFirst ? 1 : 0.7) };

        if (!isFirst)
        {
            yield break;
        }

        // The biggest step between two stretches that follow each other without a gap. Days are held to this too: "from one day to the next" is not said of 3 and 20 March
        var steps = groups.Zip(groups.Skip(1)).Where(s => Times.Next(s.First.Start!.Value, time.Grain) == s.Second.Start!.Value).ToList();

        if (groups.Count >= 4 && steps.Count > 0)
        {
            var (before, after) = steps.MaxBy(s => Math.Abs(s.Second.Value - s.First.Value));
            var jump = after.Value - before.Value;

            if (jump != 0)
            {
                var stepFacts = new List<Fact>
                {
                    Is("before", $"{amount.Said} {When(before)}", before.Value, amount.Unit, Says.Plain, [before.Label], Of(amount, time, before.Label)),
                    Is("after", $"{amount.Said} {When(after)}", after.Value, amount.Unit, Says.Plain, [after.Label], Of(amount, time, after.Label)),
                    Compare("jump", $"{(jump > 0 ? "Rise" : "Fall")} in {amount.Said} from {Named(before)} to {Named(after)}", "minus", TermOf(amount, time, after), TermOf(amount, time, before), Way(jump), [before.Label, after.Label], amount.Unit) with { Also = Says.Top },
                };
                var stepPlain = new List<string> { $"The biggest change from one {word} to the next was a {(jump > 0 ? "rise" : "fall")} of {{jump}}, from {{before}} {When(before)} to {{after}} {When(after)}." };
                var stepWeight = 0.8;

                if (before.Value != 0)
                {
                    var rate = Compare("rate", $"{(jump > 0 ? "Rise" : "Fall")} in {amount.Said} from {Named(before)} to {Named(after)}, as a share of {Named(before)}", "change", TermOf(amount, time, after), TermOf(amount, time, before), Way(jump), [before.Label, after.Label]) with { Also = Says.Top };
                    stepFacts.Add(rate);
                    stepWeight += Math.Min(1.5, Math.Abs(rate.Value));
                }

                yield return new Made
                {
                    Kind = "step", Title = $"The biggest change between two {word}s", Head = $"{amount.Said} {(jump > 0 ? "rose" : "fell")} {{jump}} between {Named(before)} and {Named(after)}", Plain = stepPlain, Chart = chart, Facts = stepFacts, Names = names, Labels = labels,
                    Weight = stepWeight,
                };
            }
        }

        if (Odd(sheet, amount, time, groups, chart, names, $"a typical {word}") is { } odd)
        {
            yield return odd;
        }

        string Named(Group group) => Times.Said(group.Label, time.Grain);

        string When(Group group) => $"{(time.Grain == Grain.Day ? "on" : "in")} {Named(group)}";
    }

    private static IEnumerable<Made> ByGroup(Sheet sheet, Amount amount, Dim dim, bool isFirst)
    {
        var groups = Grouped(sheet, dim, amount).OrderByDescending(g => g.Value).ToList();

        if (groups.Count < 2 || groups[0].Value == groups[^1].Value)
        {
            yield break;
        }

        var drawn = groups.Take(MostBars).ToList();
        var note = groups.Count > drawn.Count ? $"The {drawn.Count} highest of {groups.Count} are drawn." : "";
        var chart = new Chart("bars", $"{amount.Said} by {dim.Name}", [.. drawn.Select(g => g.Label)], [new Series(amount.Said, [.. drawn.Select(g => (double?)g.Value)], [.. drawn.Select(g => Text(g.Value))])], null, dim.Name, amount.Name, note);
        var names = groups.Select(g => g.Label).Append(amount.Name).Append(dim.Name).ToList();
        var top = groups[0];
        var bottom = groups[^1];
        var whole = WholeFact(sheet, amount);
        var facts = new List<Fact>
        {
            whole,
            GroupFact("top", top, Says.Top),
            GroupFact("bottom", bottom, Says.Bottom),
        };
        var subject = amount.Op == "count" ? "rows" : amount.Said;
        var plain = new List<string> { $"{top.Label} had the highest {subject}, {{top}}.", $"{bottom.Label} had the lowest, {{bottom}}." };
        var head = $"{top.Label} leads on {subject} with {{top}}";
        var weight = amount.Op == "mean" && whole.Value != 0 ? 0.9 + Math.Min(1, (top.Value - bottom.Value) / Math.Abs(whole.Value) * 2) : 0.9;

        if (amount.Op != "mean" && groups.All(g => g.Value >= 0) && whole.Value > 0)
        {
            var share = Compare("share", $"{top.Label}'s share of {whole.Name}", "share", TermFor(top), whole.Working.Terms[0], Says.Top, [top.Label]);
            facts.Add(share);
            plain.Insert(1, $"That is {{share}} of the whole.");
            head = $"{top.Label} has {{share}} of {(amount.Op == "count" ? "the rows" : amount.Said)}";
            weight += Math.Min(1, share.Value * groups.Count - 1) * 0.5;
        }

        if (bottom.Value > 0)
        {
            var times = Compare("times", $"{top.Label} compared with {bottom.Label}", "times", TermFor(top), TermFor(bottom), Says.Plain, [top.Label, bottom.Label]);

            if (times.Value >= 1.2)
            {
                facts.Add(times);
                weight += Math.Min(0.5, (times.Value - 1) / 10);
            }
        }

        yield return new Made { Kind = "ranking", Title = chart.Title, Head = head, Plain = plain, Chart = chart, Facts = facts, Names = names, Labels = groups.Select(g => g.Label), Weight = weight * (isFirst ? 1 : 0.7) };

        if (isFirst && Odd(sheet, amount, dim, groups, chart, names, $"a typical {dim.Name}") is { } odd)
        {
            yield return odd;
        }

        string Text(double value) => amount.Op == "count" ? Print.Count(value) : Print.Number(value, amount.Unit);

        Term TermFor(Group group) => amount.Op == "count" ? new Term($"Rows where {dim.Name} is {group.Label}", group.Value, Print.Count(group.Value), Of(amount, dim, group.Label)) : TermOf(amount, dim, group);

        Fact GroupFact(string key, Group group, Says says)
        {
            var term = TermFor(group);
            return new Fact(key, term.Name, group.Value, term.Text, amount.Op == "count" ? Shape.Count : Shape.Number, says, [group.Label], new Working("is", [term]));
        }
    }

    /// <summary>One group that is far from the others: at least 3.5 of their usual distances from the middle one, scaled as for a bell curve.</summary>
    private static Made? Odd(Sheet sheet, Amount amount, Dim dim, List<Group> groups, Chart chart, IEnumerable<string> names, string typicalWord)
    {
        if (groups.Count < 6)
        {
            return null;
        }

        var values = groups.Select(g => g.Value).ToList();
        var middle = Proofs.Median(values);
        var spread = Proofs.Median([.. values.Select(v => Math.Abs(v - middle))]);

        if (spread <= 0 || middle <= 0)
        {
            return null;
        }

        var odd = groups.MaxBy(g => Math.Abs(g.Value - middle))!;
        var distance = 0.6745 * Math.Abs(odd.Value - middle) / spread;

        // Far from the others by their own spread, and by half as much again in plain size: six averages that hardly differ have no odd one out
        if (distance < 3.5 || odd.Value <= 0 || Math.Max(odd.Value / middle, middle / odd.Value) < 1.5)
        {
            return null;
        }

        var isHigh = odd.Value > middle;
        var value = TermOf(amount, dim, odd);
        var typical = new Term($"{amount.Said} of {typicalWord}: the middle one of the {groups.Count}", middle, Print.Number(middle, amount.Unit), new Measure(amount.Op, amount.Column, [], new Filter(dim.Column, "", dim.Grain), "median"));
        var level = new Level($"{char.ToUpperInvariant(typicalWord[0])}{typicalWord[1..]}", middle, typical.Text);
        var facts = new List<Fact>
        {
            new("odd", value.Name, odd.Value, value.Text, Shape.Number, isHigh ? Says.Top : Says.Bottom, [odd.Label], new Working("is", [value])),
            new("typical", typical.Name, middle, typical.Text, Shape.Number, Says.Plain, [level.Label], new Working("is", [typical])),
        };
        var plain = new List<string> { $"{odd.Label} stands apart, at {{odd}}.", $"The middle one of the {groups.Count} was {{typical}}." };
        var head = $"{odd.Label} stands apart at {{odd}}";

        if (isHigh)
        {
            facts.Add(Compare("times", $"{odd.Label} compared with {typicalWord}", "times", value, typical, Says.Plain, [odd.Label, level.Label]));
            head = $"{odd.Label} was {{times}} {typicalWord}";
        }

        return new Made { Kind = "outlier", Title = $"{odd.Label} against the rest", Head = head, Plain = plain, Chart = chart with { Levels = [level] }, Facts = facts, Names = names, Labels = groups.Select(g => g.Label), Weight = 1.2 + Math.Min(1, distance / 10) };
    }

    /// <summary>How many rows gave each score.</summary>
    private static Made? Scores(Sheet sheet, Amount amount)
    {
        var count = new Amount(amount.Column, amount.Name, "count", "", false);
        var dim = new Dim(amount.Column, amount.Name, Grain.Day, false);
        var groups = Grouped(sheet, dim, count).OrderBy(g => double.Parse(g.Label, CultureInfo.InvariantCulture)).ToList();

        if (groups.Count < 2)
        {
            return null;
        }

        var all = WholeFact(sheet, count) with { Key = "rows", Name = $"Rows with a {amount.Name}" };
        var mean = Is("mean", amount.Whole, Whole(sheet, amount), amount.Unit, Says.Plain, [], Of(amount));
        var best = groups[^1];
        var worst = groups[0];
        var chart = new Chart("columns", $"How many gave each {amount.Name}", [.. groups.Select(g => g.Label)], [new Series("Rows", [.. groups.Select(g => (double?)g.Value)], [.. groups.Select(g => Print.Count(g.Value))])], null, amount.Name, "Rows", "");
        var facts = new List<Fact>
        {
            mean, all,
            Compare("best", $"Share of rows where {amount.Name} is {best.Label}, the highest given", "share", Rows(best), all.Working.Terms[0], Says.Plain, [best.Label]) with { Also = Says.Top },
            Compare("worst", $"Share of rows where {amount.Name} is {worst.Label}, the lowest given", "share", Rows(worst), all.Working.Terms[0], Says.Plain, [worst.Label]) with { Also = Says.Bottom },
        };
        return new Made
        {
            Kind = "scores", Title = chart.Title, Head = $"{amount.Name} averages {{mean}}, and {{best}} gave it {best.Label}",
            Plain = [$"{amount.Name} averages {{mean}} across {{rows}} rows.", $"{{best}} of them gave {best.Label}, the highest given, and {{worst}} gave {worst.Label}, the lowest."],
            Chart = chart, Facts = facts, Names = groups.Select(g => g.Label).Append(amount.Name), Labels = groups.Select(g => g.Label), Weight = 1.25,
        };

        Term Rows(Group group) => new($"Rows where {amount.Name} is {group.Label}", group.Value, Print.Count(group.Value), Of(count, dim, group.Label));
    }

    /// <summary>
    /// A plan and what came of it side by side, such as a budget and what was spent. The second amount has to be named as an outcome ("Actual", "Spent", "Sales"),
    /// or as the plan without its plan word ("Units" beside "Forecast units"): any other amount beside a budget, such as a headcount, is not compared with it.
    /// </summary>
    private static Made? Gap(Sheet sheet, IReadOnlyList<Amount> amounts, Dim? dim)
    {
        var sums = amounts.Where(a => a.Op == "sum").ToList();
        var plan = sums.FirstOrDefault(a => PlanName.IsMatch(Cells.Spaced(a.Name)));
        var bare = plan == null ? "" : PlanName.Replace(Cells.Spaced(plan.Name), "").Trim();
        var real = sums.FirstOrDefault(a => a != plan && a.Unit == plan?.Unit && !PlanName.IsMatch(Cells.Spaced(a.Name))
            && (RealName.IsMatch(Cells.Spaced(a.Name)) || bare.Length > 0 && string.Equals(Cells.Spaced(a.Name).Trim(), bare, StringComparison.OrdinalIgnoreCase)));

        if (plan == null || real == null)
        {
            return null;
        }

        var planned = WholeFact(sheet, plan) with { Key = "planned" };
        var came = WholeFact(sheet, real) with { Key = "came" };

        if (planned.Value <= 0 || came.Value == planned.Value)
        {
            return null;
        }

        var gap = Compare("gap", $"{real.Whole} compared with {plan.Whole}", "minus", came.Working.Terms[0], planned.Working.Terms[0], Way(came.Value - planned.Value), [], real.Unit);
        var rate = Compare("rate", $"{real.Whole} compared with {plan.Whole}, as a share of {plan.Whole}", "change", came.Working.Terms[0], planned.Working.Terms[0], Way(came.Value - planned.Value), []);
        var over = came.Value > planned.Value;
        var facts = new List<Fact> { planned, came, gap, rate };
        var plain = new List<string> { $"{real.Name} came to {{came}} against a {plan.Name} of {{planned}}.", $"That is {{rate}} {(over ? "above" : "below")} it, a difference of {{gap}}." };
        var chart = new Chart("pair", $"{plan.Name} and {real.Name}", ["All rows"], [new Series(plan.Name, [planned.Value], [planned.Text]), new Series(real.Name, [came.Value], [came.Text])], null, "", plan.Name, "");
        var names = new List<string> { plan.Name, real.Name };
        var labels = new List<string>();
        var widest = 0.0;

        if (dim != null)
        {
            var planGroups = Grouped(sheet, dim, plan);
            var realGroups = Grouped(sheet, dim, real).ToDictionary(g => g.Label, StringComparer.Ordinal);
            var both = planGroups.Where(g => realGroups.ContainsKey(g.Label)).Select(g => (Plan: g, Real: realGroups[g.Label])).ToList();

            if (both.Count >= 2)
            {
                var drawn = (dim.IsTime ? both : [.. both.OrderByDescending(b => b.Plan.Value)]).Take(dim.IsTime ? 14 : MostBars).ToList();
                chart = new Chart("pair", $"{plan.Name} and {real.Name} by {dim.Name}", [.. drawn.Select(b => b.Plan.Label)],
                    [new Series(plan.Name, [.. drawn.Select(b => (double?)b.Plan.Value)], [.. drawn.Select(b => Print.Number(b.Plan.Value, plan.Unit))]), new Series(real.Name, [.. drawn.Select(b => (double?)b.Real.Value)], [.. drawn.Select(b => Print.Number(b.Real.Value, real.Unit))])],
                    null, dim.Name, plan.Name, both.Count > drawn.Count ? $"{drawn.Count} of {both.Count} are drawn." : "");
                names.AddRange(both.Select(b => b.Plan.Label).Append(dim.Name));
                labels.AddRange(both.Select(b => b.Plan.Label));
                var (widePlan, wideReal) = both.MaxBy(b => Math.Abs(b.Real.Value - b.Plan.Value));

                if (wideReal.Value != widePlan.Value)
                {
                    var isOver = wideReal.Value > widePlan.Value;
                    facts.Add(Compare("widest", $"{real.Name} compared with {plan.Name} where {dim.Name} is {widePlan.Label}, the widest gap", "minus", TermOf(real, dim, wideReal), TermOf(plan, dim, widePlan), Way(wideReal.Value - widePlan.Value), [widePlan.Label], real.Unit) with { Also = Says.Top });
                    plain.Add($"The widest gap was in {widePlan.Label}, {{widest}} {(isOver ? "above" : "below")} its {plan.Name}.");

                    if (widePlan.Value > 0)
                    {
                        var wide = Compare("widestrate", $"{real.Name} compared with {plan.Name} where {dim.Name} is {widePlan.Label}, as a share of that {plan.Name}", "change", TermOf(real, dim, wideReal), TermOf(plan, dim, widePlan), Way(wideReal.Value - widePlan.Value), [widePlan.Label]) with { Also = Says.Top };
                        facts.Add(wide);
                        widest = Math.Abs(wide.Value);
                    }
                }
            }
        }

        return new Made
        {
            Kind = "gap", Title = chart.Title, Head = $"{real.Name} came in {{rate}} {(over ? "above" : "below")} {plan.Name}", Plain = plain, Chart = chart, Facts = facts, Names = names, Labels = labels,
            Weight = 1.1 + Math.Min(1, Math.Max(Math.Abs(rate.Value), widest) * 3),
        };
    }

    /// <summary>
    /// Pairs of amounts that move together, row by row: the closest pair that rises together and the closest where one falls as the other rises.
    /// A pair that is all but a straight line is one amount written twice, such as a price and the same price with tax, and tells nothing.
    /// </summary>
    private static IEnumerable<Made> Linked(Sheet sheet, IReadOnlyList<Amount> amounts)
    {
        var pairs = (from x in amounts.Take(5)
            from y in amounts.Take(5)
            where x.Column < y.Column
            let points = sheet.Rows.Where(row => row[x.Column] is double && row[y.Column] is double).Select(row => ((double)row[x.Column]!, (double)row[y.Column]!)).ToList()
            where points.Count >= 10
            let r = Proofs.Link(points)
            where double.IsFinite(r) && Math.Abs(r) is >= 0.5 and < 0.98
            orderby Math.Abs(r) descending
            select (x, y, points, r)).ToList();

        foreach (var (first, second, dots, link) in pairs.Where(p => p.r < 0).Take(1).Concat(pairs.Where(p => p.r > 0).Take(1)))
        {
            var rows = new Term($"Rows with both {first.Name} and {second.Name}", dots.Count, Print.Count(dots.Count), new Measure("count", first.Column, []));
            var chart = new Chart("grid", $"{first.Name} set against {second.Name}", [], [], GridOf(dots), first.Name, second.Name, "The darker a square, the more rows fall in it.");
            var facts = new List<Fact>
            {
                new("link", $"How closely {first.Name} and {second.Name} move together, from −1 to 1", link, Print.Link(link), Shape.Link, Says.Plain, [],
                    new Working("link", [new Term(first.Name, 0, "", new Measure("count", first.Column, [])), new Term(second.Name, 0, "", new Measure("count", second.Column, []))])),
            };

            // The working of this count counts the rows that have the first number, so the count is only right when each of those rows has the second number too
            if (sheet.Rows.Count(row => row[first.Column] is double) == dots.Count)
            {
                facts.Add(new Fact("rows", rows.Name, dots.Count, rows.Text, Shape.Count, Says.Plain, [], new Working("is", [rows])));
            }

            var way = link > 0 ? "higher" : "lower";
            yield return new Made
            {
                Kind = "link", Title = chart.Title, Head = $"Where {first.Name} is higher, {second.Name} tends to be {way}: {{link}} on a scale to {(link > 0 ? "1" : "−1")}",
                Plain = [$"Rows with a higher {first.Name} tend to have a {way} {second.Name}: the two move together at {{link}}, where {(link > 0 ? "1" : "−1")} would be a straight line and 0 no link at all."],
                Chart = chart, Facts = facts, Names = [first.Name, second.Name], Weight = 0.9 + Math.Abs(link) - 0.5 + (link < 0 ? 0.25 : 0),
            };
        }
    }

    /// <summary>How many rows fall in each square of a coarse grid. No number of a row is in it, only where it lies among 16 by 10 squares.</summary>
    public static Grid GridOf(IReadOnlyList<(double X, double Y)> points)
    {
        var (xFrom, xTo) = Edges(points.Min(p => p.X), points.Max(p => p.X));
        var (yFrom, yTo) = Edges(points.Min(p => p.Y), points.Max(p => p.Y));
        var counts = new Dictionary<(int Column, int Row), int>();

        foreach (var (x, y) in points)
        {
            var square = (Square(x, xFrom, xTo, GridColumns), Square(y, yFrom, yTo, GridRows));
            counts[square] = counts.GetValueOrDefault(square) + 1;
        }

        return new Grid(GridColumns, GridRows, xFrom, xTo, yFrom, yTo, [.. counts.OrderBy(c => c.Key.Item2).ThenBy(c => c.Key.Item1).Select(c => new[] { c.Key.Item1, c.Key.Item2, c.Value })]);

        static int Square(double value, double from, double to, int squares) => Math.Clamp((int)((value - from) / (to - from) * squares), 0, squares - 1);

        static (double From, double To) Edges(double least, double most)
        {
            var from = Round(least, up: false);
            var to = Round(most, up: true);
            return to > from ? (from, to) : (from, from + 1);
        }

        // To two digits that count, away from the values: 1,234,567 becomes 1,200,000 as a lower edge and 1,300,000 as an upper one
        static double Round(double value, bool up)
        {
            if (value == 0)
            {
                return 0;
            }

            var unit = Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(value))) - 1);
            return (up ? Math.Ceiling(value / unit) : Math.Floor(value / unit)) * unit;
        }
    }
}
