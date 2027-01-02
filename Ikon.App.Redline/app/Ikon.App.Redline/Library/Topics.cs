/// <summary>What a change is about. The summary strip counts changes by these.</summary>
public enum Topic
{
    Money,
    Dates,
    Liability,
    Termination,
    Definitions,
    Other,
}

/// <summary>Decides from the words of a change what it may be about. A model only chooses among these, and never adds one.</summary>
public static partial class Topics
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"[€$£¥%]|\b(eur|usd|gbp|chf|sek|euros?|dollars?|pounds?|price[sd]?|pricing|fees?|charges?|payments?|pay|paid|payable|invoic\w+|interest|discount\w*|rebate\w*|refund\w*|credit|costs?|expenses?|tax(es)?|vat|royalt\w+|penalt\w+|amounts?|sums?|remuneration|compensation|per\s?cent|percent\w*|deposit|instal?ments?)\b", Loose)]
    private static partial Regex MoneyWords { get; }

    [GeneratedRegex(@"\b(days?|weeks?|months?|years?|hours?|dates?|deadlines?|within|no later than|not later than|prior to|notice period|period|term|annual\w*|monthly|quarterly|weekly|daily|calendar|business day|january|february|march|april|june|july|august|september|october|november|december|(19|20)\d{2}|delay\w*|late|time limit|lead time|schedule[sd]?|by the end of|upon receipt|promptly|immediately|forthwith|timely)\b", Loose)]
    private static partial Regex DateWords { get; }

    [GeneratedRegex(@"\b(liab\w+|indemn\w+|damages?|loss(es)?|warrant\w+|guarantee\w*|negligen\w+|misconduct|insur\w+|cap|capped|limitation|limit of|exclu\w+|consequential|hold harmless|defects?|defective|remed\w+|claims?|breach\w*|responsib\w+|risk|force majeure|disclaim\w*)\b", Loose)]
    private static partial Regex LiabilityWords { get; }

    [GeneratedRegex(@"\b(terminat\w+|expir\w+|renew\w*|cancel\w*|rescind\w*|end of (the )?term|wind\w* down|cease[sd]?|discontinu\w+|notice of termination|for convenience|for cause|survive[sd]?|survival)\b", Loose)]
    private static partial Regex TerminationWords { get; }

    [GeneratedRegex(@"[""“][^""“”]{1,60}[""”]\s+(shall\s+)?(means?|refers? to|has the meaning|is defined|includes?)\b|\b(definitions?|interpretation|defined terms?)\b", Loose)]
    private static partial Regex DefinitionWords { get; }

    private static readonly (Topic Topic, Func<Regex> Words)[] Rules =
    [
        (Topic.Money, () => MoneyWords), (Topic.Dates, () => DateWords), (Topic.Liability, () => LiabilityWords), (Topic.Termination, () => TerminationWords), (Topic.Definitions, () => DefinitionWords),
    ];

    /// <summary>What a change may be about, the likeliest first. Words that changed count most, then the heading the clause stands under. The rest of the clause only decides between them.
    /// A change with no such word is "other", and only that.</summary>
    /// <param name="changed">The words that went and the words that came.</param>
    /// <param name="heading">The heading the clause stands under.</param>
    /// <param name="clause">Both versions of the clause.</param>
    public static IReadOnlyList<Topic> Of(string changed, string heading, string clause)
    {
        var scored = new List<(Topic Topic, int Score)>();

        foreach (var (topic, words) in Rules)
        {
            var (inChanged, inHeading, inClause) = (words().Matches(changed).Count, words().IsMatch(heading), words().IsMatch(clause));

            // A clause that defines a term is about that definition, whatever else it mentions
            if (topic == Topic.Definitions)
            {
                inChanged = words().IsMatch(clause) && !words().IsMatch(heading) ? Math.Max(inChanged, 1) : inChanged;
            }

            if (inChanged > 0 || inHeading)
            {
                scored.Add((topic, Math.Min(inChanged, 3) * 3 + (inHeading ? 6 : 0) + (inClause ? 1 : 0)));
            }
        }

        return scored.Count == 0 ? [Topic.Other] : [.. scored.OrderByDescending(s => s.Score).ThenBy(s => s.Topic).Select(s => s.Topic)];
    }

    /// <summary>The topic of a change: the model's choice when it is one of those the words allow, and the likeliest of them otherwise.</summary>
    public static Topic Choose(IReadOnlyList<Topic> allowed, string? chosen)
    {
        // A model that names several has chosen the first of them that the words allow
        foreach (var word in (chosen ?? "").Split([',', '/', ' ', '.', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (Enum.TryParse<Topic>(word, ignoreCase: true, out var topic) && !int.TryParse(word, out _) && allowed.Contains(topic))
            {
                return topic;
            }
        }

        return allowed[0];
    }
}

/// <summary>Something about a change that code can see for itself and a reader should not miss.</summary>
/// <param name="Kind">"notOut", "notIn", "duty" or "number" from the changed words; "pointer" (a pointer whose clause is now another one), "under" (an item under another introduction) and "term"
/// (a capital that makes a defined term) from the pairing; "more" with the count of those that a card does not name.</param>
/// <param name="Old">The word or number as it was, or nothing.</param>
/// <param name="New">The word or number as it is, or nothing.</param>
public sealed record Signal(string Kind, string Old, string New);

/// <summary>Finds the small words that turn a clause around: a "not" that went or came, a "shall" that became a "may", a number that changed.</summary>
public static partial class Signals
{
    [GeneratedRegex(@"\b(not|no|never|neither|nor|none|without|unless|except|excluding|cannot)\b|n['’]t\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Negation { get; }

    [GeneratedRegex(@"\b(shall|must|will|is required to|are required to|undertakes? to|agrees? to)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Duty { get; }

    [GeneratedRegex(@"\b(may|might|should|can|could|is entitled to|are entitled to|endeavou?rs?|reasonable efforts|best efforts|at its discretion|at its sole discretion)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Leave { get; }

    [GeneratedRegex(@"(?:[€$£¥]\s?|\b(?:EUR|USD|GBP|CHF)\s+)?\d[\d.,]*\d%?|\d%?")]
    private static partial Regex Figure { get; }

    /// <summary>A card names this many. More are counted.</summary>
    public const int Most = 4;

    public static bool IsDuty(string word) => Duty.IsMatch(word);

    public static IReadOnlyList<Signal> Of(WordDiff? diff)
    {
        var signals = new List<Signal>();

        foreach (var hunk in diff?.Hunks ?? [])
        {
            var (gone, come) = (Negation.Matches(hunk.Old).Select(m => m.Value.ToLowerInvariant()).ToList(), Negation.Matches(hunk.New).Select(m => m.Value.ToLowerInvariant()).ToList());

            // A "not" that went without another coming in its place, or the other way round
            if (gone.Count > come.Count)
            {
                signals.Add(new Signal("notOut", gone.First(w => !come.Remove(w)), ""));
            }
            else if (come.Count > gone.Count)
            {
                signals.Add(new Signal("notIn", "", come.First(w => !gone.Remove(w))));
            }

            if (Duty.Match(hunk.Old) is { Success: true } duty && Leave.Match(hunk.New) is { Success: true } leave && !Duty.IsMatch(hunk.New))
            {
                signals.Add(new Signal("duty", duty.Value.ToLowerInvariant(), leave.Value.ToLowerInvariant()));
            }
            else if (Leave.Match(hunk.Old) is { Success: true } wasLeave && Duty.Match(hunk.New) is { Success: true } nowDuty && !Duty.IsMatch(hunk.Old))
            {
                signals.Add(new Signal("duty", wasLeave.Value.ToLowerInvariant(), nowDuty.Value.ToLowerInvariant()));
            }

            var (was, now) = (Figure.Matches(hunk.Old).Select(m => m.Value).ToList(), Figure.Matches(hunk.New).Select(m => m.Value).ToList());

            // One number in place of one other, and nothing else: "May 25" for "November 16" is a date, and more numbers than one are for the reader to look at
            if (was.Count == 1 && now.Count == 1 && was[0] != now[0] && was[0] == hunk.Old.Trim() && now[0] == hunk.New.Trim())
            {
                signals.Add(new Signal("number", was[0], now[0]));
            }
        }

        // A "not" that went or came is never the one that is left out: negations stand first. The page says how many more there are
        List<Signal> found = [.. signals.Distinct().OrderBy(s => s.Kind is "notOut" or "notIn" ? 0 : 1)];
        return found.Count <= Most ? found : [.. found.Take(Most), new Signal("more", (found.Count - Most).ToString(CultureInfo.InvariantCulture), "")];
    }
}

/// <summary>Finds the parties of a contract, so that a reader can say which one they are.</summary>
public static partial class Parties
{
    private static readonly string[] Roles =
    [
        "Supplier", "Buyer", "Seller", "Purchaser", "Customer", "Client", "Licensor", "Licensee", "Contractor", "Subcontractor", "Company", "Employer", "Employee", "Landlord", "Tenant", "Lessor", "Lessee",
        "Provider", "Vendor", "Consultant", "Distributor", "Manufacturer", "Lender", "Borrower", "Agent", "Principal", "Publisher", "Author", "Operator", "Owner", "Partner", "Reseller", "Subscriber", "User",
        "Discloser", "Recipient", "Investor", "Franchisor", "Franchisee", "Carrier", "Shipper", "Insurer", "Insured", "Guarantor", "Processor", "Controller", "Developer", "You", "We",
    ];

    // ("Supplier"), (the "Buyer"), (hereinafter "the Customer")
    [GeneratedRegex(@"\(\s*(?:each\s+)?(?:hereinafter\s+)?(?:referred to as\s+)?(?:the\s+)?[""“](?:the\s+)?(?<name>\p{Lu}[\p{L}]+(?:\s\p{Lu}[\p{L}]+)?)[""”]")]
    private static partial Regex Named { get; }

    public static bool IsRole(string name) => Roles.Contains(name);

    /// <summary>The names that a text gives in brackets: ("Supplier"), (the "Buyer"), ("Halvard").</summary>
    public static IEnumerable<string> NamedIn(string text) => Named.Matches(text).Select(m => m.Groups["name"].Value);

    [GeneratedRegex(@"[""\u201C](?<term>\p{Lu}[^""\u201C\u201D]{0,60})[""\u201D]", RegexOptions.None, 500)]
    private static partial Regex Term { get; }

    [GeneratedRegex(@"\p{L}+", RegexOptions.None, 500)]
    private static partial Regex Letters { get; }

    /// <summary>The words with a capital letter that a link may carry although they did not change, as <see cref="Figures.Key"/> gives them: ordinary roles, and the terms that the contract defines in quote marks.
    /// A name that it gives a party in brackets and that is no ordinary role, such as a company, is not among them.</summary>
    public static HashSet<string> Sayable(IEnumerable<string> texts)
    {
        var (terms, companies) = (new HashSet<string>(Roles.Select(Figures.Key), StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));

        foreach (var text in texts)
        {
            terms.UnionWith(Term.Matches(text).SelectMany(m => Letters.Matches(m.Groups["term"].Value)).Where(w => char.IsUpper(w.Value[0])).Select(w => Figures.Key(w.Value)));
            companies.UnionWith(NamedIn(text).Where(n => !IsRole(n)).SelectMany(n => Letters.Matches(n)).Select(w => Figures.Key(w.Value)));
        }

        terms.ExceptWith(companies);
        return terms;
    }

    /// <summary>The two parties that the contract names most, as it writes them. Fewer than two when it does not say who they are.</summary>
    public static IReadOnlyList<string> Of(IEnumerable<Unit> units)
    {
        var texts = units.Select(u => u.Text).ToList();
        var whole = string.Join("\n", texts);

        // Names given in brackets at the top count when they are roles or stand before "shall" somewhere
        var named = texts.Take(30).SelectMany(t => Named.Matches(t).Select(m => m.Groups["name"].Value)).Distinct(StringComparer.Ordinal).ToList();
        var counted = named.Concat(Roles).Distinct(StringComparer.Ordinal)
            .Select(name => (Name: name, Acts: Regex.Matches(whole, $@"\b{Regex.Escape(name)}\s+(shall|may|must|will|agrees|undertakes|warrants|is|are|has|have)\b").Count, IsNamed: named.Contains(name)))
            .Where(c => c.Acts >= (c.IsNamed ? 1 : 3))
            .OrderByDescending(c => c.IsNamed && Roles.Contains(c.Name)).ThenByDescending(c => c.Acts).ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => c.Name).Take(2).ToList();

        return counted.Count == 2 ? counted : [];
    }

    /// <summary>The party that a model named, as the contract writes it, or nothing when it named none of them.</summary>
    public static string Choose(IReadOnlyList<string> parties, string? chosen) => parties.FirstOrDefault(p => p.Equals(chosen?.Trim().TrimEnd('.'), StringComparison.OrdinalIgnoreCase)) ?? "";
}
