/// <summary>What a model found for one requirement in one offer, kept under the requirement's id.</summary>
/// <param name="Part">Which part of the offer it was found in, from 0. A long offer is read in several parts (<see cref="Brief.Parts"/>).</param>
public sealed record Finding(string Req, Claim Claim, int Part = 0);

/// <summary>A comparison as its owner keeps it: what they need, how prices are counted, and what a model claimed about each offer. Nothing that code works out is kept: the cells, the scores and the ranking are made again from this and the offers each time.</summary>
/// <param name="Findings">For each offer's id: what the model said.</param>
/// <param name="Picks">For each offer's id: which reading the owner chose for a number with two (<see cref="Prover.PickKey"/>).</param>
/// <param name="Unread">For each offer's id and requirement's id: the parts of the offer in which nobody has looked for the requirement yet. A requirement that is not named here was looked for in the whole offer.</param>
public sealed record Board(IReadOnlyList<Requirement> Requirements, Terms Terms, IReadOnlyDictionary<string, IReadOnlyList<Finding>> Findings, IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Picks,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<int>>>? Unread = null)
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<int>>> NoneUnread = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<int>>>();

    public static Board Empty { get; } = new([], new Terms(), new Dictionary<string, IReadOnlyList<Finding>>(), new Dictionary<string, IReadOnlyDictionary<string, int>>());

    /// <summary>A comparison that was saved before long offers were read in parts has no such list: everything in it was looked for.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<int>>> Unread { get; init; } = Unread ?? NoneUnread;

    /// <summary>The parts of an offer in which nobody has looked for a requirement yet.</summary>
    public IReadOnlyList<int> UnreadOf(string offer, string requirement) => Unread.TryGetValue(offer, out var own) && own.TryGetValue(requirement, out var parts) ? parts : [];

    /// <summary>The board without anything that belongs to an offer or a requirement that is gone.</summary>
    public Board Pruned(IReadOnlyCollection<string> offers)
    {
        var known = Requirements.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        return this with
        {
            Findings = Findings.Where(f => offers.Contains(f.Key)).ToDictionary(f => f.Key, f => (IReadOnlyList<Finding>)[.. f.Value.Where(x => known.Contains(x.Req))], StringComparer.Ordinal),
            Picks = Picks.Where(p => offers.Contains(p.Key)).ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, int>)p.Value.Where(x => known.Contains(x.Key.Split(':')[0])).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal),
                StringComparer.Ordinal),
            Unread = Unread.Where(u => offers.Contains(u.Key)).ToDictionary(u => u.Key, u => (IReadOnlyDictionary<string, IReadOnlyList<int>>)u.Value.Where(x => known.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal),
                StringComparer.Ordinal),
        };
    }

    /// <summary>The requirements that nobody has looked for in the whole of an offer yet.</summary>
    public IReadOnlyList<Requirement> Missing(string offer)
    {
        var found = Findings.TryGetValue(offer, out var list) ? list.Select(f => f.Req).ToHashSet(StringComparer.Ordinal) : [];
        return [.. Requirements.Where(r => !found.Contains(r.Id) || UnreadOf(offer, r.Id).Count > 0)];
    }

    /// <summary>For each part of an offer that still has to be read: the requirements to look for in it. A requirement that nobody has looked for at all is looked for in every part.</summary>
    /// <param name="parts">How many parts the offer is read in.</param>
    public IReadOnlyDictionary<int, IReadOnlyList<Requirement>> ToRead(string offer, int parts)
    {
        var found = Findings.TryGetValue(offer, out var list) ? list.Select(f => f.Req).ToHashSet(StringComparer.Ordinal) : [];
        var work = new SortedDictionary<int, IReadOnlyList<Requirement>>();

        for (var part = 0; part < parts; part++)
        {
            List<Requirement> asked = [.. Requirements.Where(r => UnreadOf(offer, r.Id) is { Count: > 0 } unread ? unread.Contains(part) : !found.Contains(r.Id))];

            if (asked.Count > 0)
            {
                work[part] = asked;
            }
        }

        return work;
    }

    /// <summary>The board with a note that these requirements are being looked for in an offer, and in none of its parts yet. Until a part has been read, the cell says "not looked for"; until all have been,
    /// it says that the offer was read in part.</summary>
    public Board Asking(string offer, IEnumerable<Requirement> asked, int parts)
    {
        var found = Findings.TryGetValue(offer, out var list) ? list.Select(f => f.Req).ToHashSet(StringComparer.Ordinal) : [];
        var own = (Unread.TryGetValue(offer, out var before) ? before : new Dictionary<string, IReadOnlyList<int>>()).ToDictionary(u => u.Key, u => u.Value, StringComparer.Ordinal);

        foreach (var requirement in asked.Where(r => !own.ContainsKey(r.Id) && !found.Contains(r.Id) && Requirements.Any(x => x.Id == r.Id)))
        {
            own[requirement.Id] = [.. Enumerable.Range(0, parts)];
        }

        var unread = Unread.ToDictionary(u => u.Key, u => u.Value, StringComparer.Ordinal);
        unread[offer] = own;
        return this with { Unread = unread };
    }

    /// <summary>The board with what a model said of one part of an offer about the requirements it was asked for. It replaces what was there for those requirements from that part, so a reply that is read again while it is still
    /// being written is not counted twice. A claim for a requirement that has been taken off the list meanwhile is dropped, and so is one with a number that was never asked.</summary>
    /// <param name="asked">The requirements as they were numbered for the model.</param>
    /// <param name="isEnded">The reply is whole. Only then does the part count as read, and only for the requirements that the reply answers: one that it leaves out is asked again.</param>
    public Board With(string offer, IReadOnlyList<Requirement> asked, IReadOnlyList<Claim> claims, int part = 0, bool isEnded = true)
    {
        var (known, replaced) = (Requirements.Select(r => r.Id).ToHashSet(StringComparer.Ordinal), asked.Select(r => r.Id).ToHashSet(StringComparer.Ordinal));
        List<Finding> added = [.. claims.Where(c => c.Req >= 1 && c.Req <= asked.Count && known.Contains(asked[c.Req - 1].Id)).Select(c => new Finding(asked[c.Req - 1].Id, c, part))];
        var findings = Findings.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);
        findings[offer] = [.. (Findings.TryGetValue(offer, out var before) ? before : []).Where(f => !(replaced.Contains(f.Req) && f.Part == part)), .. added];

        if (!isEnded || !Unread.TryGetValue(offer, out var own))
        {
            return this with { Findings = findings };
        }

        var answered = added.Select(f => f.Req).ToHashSet(StringComparer.Ordinal);
        var unread = Unread.ToDictionary(u => u.Key, u => u.Value, StringComparer.Ordinal);
        unread[offer] = own.Select(u => (u.Key, Parts: (IReadOnlyList<int>)(answered.Contains(u.Key) ? [.. u.Value.Where(p => p != part)] : u.Value))).Where(u => u.Parts.Count > 0).ToDictionary(u => u.Key, u => u.Parts, StringComparer.Ordinal);
        return this with { Findings = findings, Unread = unread };
    }

    public Board WithPick(string offer, string key, int pick)
    {
        var picks = Picks.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var own = (picks.TryGetValue(offer, out var before) ? before : new Dictionary<string, int>()).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        own[key] = pick;
        picks[offer] = own;
        return this with { Picks = picks };
    }

    /// <summary>The board with another list of requirements. A requirement whose wording, kind and unit are unchanged keeps what was found for it.</summary>
    public Board WithRequirements(IReadOnlyList<Requirement> requirements) => (this with { Requirements = global::Requirements.Tidy(requirements) }).Pruned([.. Findings.Keys.Concat(Picks.Keys).Concat(Unread.Keys)]);
}

/// <summary>An offer made ready: its words, and how it writes its numbers and dates.</summary>
public sealed record Offer(Indexed Indexed, Writing Writing)
{
    public Offer(Doc doc) : this(new Indexed(doc), Numbers.WritingOf(doc.Blocks.Select(b => b.Text)))
    {
    }

    public string Id => Indexed.Doc.Id;
}

/// <summary>An offer at the head of its column.</summary>
public sealed record Head(string Id, string Name, int Pages);

/// <summary>Everything the page draws: the requirements, a column for each offer with its cells, and where each offer stands.</summary>
/// <param name="Cells">For each offer, in the order of <see cref="Offers"/>: a cell for each requirement, in order.</param>
/// <param name="RatesDay">The day of the exchange rates that prices were converted with.</param>
public sealed record Table(IReadOnlyList<Requirement> Requirements, Terms Terms, IReadOnlyList<Head> Offers, IReadOnlyList<IReadOnlyList<Cell>> Cells, Ranking Ranking, string RatesDay)
{
    public static Table Of(Board board, IReadOnlyList<Offer> offers)
    {
        var columns = offers.Select(offer =>
        {
            var findings = board.Findings.TryGetValue(offer.Id, out var list) ? list : [];
            var picks = board.Picks.TryGetValue(offer.Id, out var own) ? own : null;
            return board.Requirements.Select(r => Prover.Prove(r, board.Terms, [.. findings.Where(f => f.Req == r.Id).Select(f => f.Claim)], offer.Indexed, offer.Writing, picks, board.UnreadOf(offer.Id, r.Id).Count > 0)).ToList();
        }).ToList();

        for (var r = 0; r < board.Requirements.Count; r++)
        {
            SameUnit(board.Requirements[r], columns, r);
        }

        List<IReadOnlyList<Cell>> cells = [.. columns];
        var heads = offers.Select(o => new Head(o.Id, o.Indexed.Doc.Name, o.Indexed.Doc.Pages)).ToList();
        return new Table(board.Requirements, board.Terms, heads, cells, Ranked(board.Requirements, heads, cells), Rates.Day.ToString("d MMM yyyy", CultureInfo.InvariantCulture));
    }

    /// <summary>A number without a unit in the requirement is compared only when every offer gives it in the same unit: "2 years" and "24 months" are not 2 and 24, and "SEK 950" is not more than "110".
    /// When the offers differ, none of the cells is scored, and each says why.</summary>
    private static void SameUnit(Requirement requirement, List<List<Cell>> columns, int row)
    {
        if (requirement.Kind is not (Kind.Lower or Kind.Higher) || requirement.Unit.Length > 0)
        {
            return;
        }

        static string Name(string unit) => unit.Length == 0 ? "no unit" : unit == Prover.Money ? "money" : $"{unit}s".Replace("%s", "%", StringComparison.Ordinal);
        var units = columns.Select(c => c[row]).Where(c => c.State == State.Stated).Select(c => c.Unit).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        if (units.Count < 2)
        {
            return;
        }

        var why = $"The offers give this in different units ({string.Join(", ", units.Select(Name))}), and the requirement names none. Set its unit in \u201CWhat you need\u201D, and the code converts.";

        foreach (var column in columns.Where(c => c[row].State == State.Stated))
        {
            var cell = column[row];
            column[row] = cell with { State = State.NotProven, Value = null, Claim = cell.Shown, Shown = "", Why = why };
        }
    }

    private static Ranking Ranked(IReadOnlyList<Requirement> requirements, IReadOnlyList<Head> offers, IReadOnlyList<IReadOnlyList<Cell>> cells)
    {
        var column = offers.Select((o, i) => (o.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var row = requirements.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);

        // Only a stated cell has a value. A cell that nobody has read for, or only in part of the offer, says nothing yet. A price summed from a part of an offer may lack a fee, so it is no price yet either
        return Scoring.Rank(requirements, [.. offers.Select(o => o.Id)], (r, o) => cells[column[o]][row[r]] switch
        {
            { State: State.Pending or State.PartRead } => new Said(null, Gap.Unread),
            { State: State.Stated, IsPartRead: true } when requirements[row[r]].Kind == Kind.Price => new Said(null, Gap.Unread),
            { State: State.Stated, Value: { } value } => new Said(value),
            { State: State.NotProven } => new Said(null, Gap.NotProven),
            { State: State.TwoReadings } => new Said(null, Gap.TwoReadings),
            _ => new Said(null, Gap.NotStated),
        });
    }

    /// <summary>Whether every offer has been read for everything that is scored or must be had. Only such a table is shared.</summary>
    public bool IsRead => Ranking.Standings.All(s => s.Out != OutWhy.Unread);

    /// <summary>Whether no offer waits for its owner to choose between two readings of a scored cell or a must-have. Only such a table is shared: a reader can't choose.</summary>
    public bool IsSettled => Ranking.Standings.All(s => s.Out != OutWhy.TwoReadings);

    /// <summary>The same cells under other weights. Nothing is read or proven again.</summary>
    /// <param name="weights">A weight for each requirement, in order. A list of another length changes nothing.</param>
    public Table Weighed(IReadOnlyList<int> weights)
    {
        if (weights.Count != Requirements.Count)
        {
            return this;
        }

        var weighed = Requirements.Select((r, i) => r with { Weight = Math.Clamp(weights[i], 0, global::Requirements.MostWeight) }).ToList();
        return this with { Requirements = weighed, Ranking = Ranked(weighed, Offers, Cells) };
    }

    /// <summary>What a reader of a link gets: the table, the scores and the quoted words. No id of an offer, no place in its text, nothing that a model claimed and code did not prove.</summary>
    /// <param name="isNamed">Whether the offers keep their names. Names that did not pass their check become "Offer A", "Offer B".</param>
    public Table ForReader(bool isNamed)
    {
        var heads = Offers.Select((o, i) => new Head(Letter(i), isNamed ? o.Name : $"Offer {Letter(i).ToUpperInvariant()}", 0)).ToList();
        var cells = Cells.Select(column => (IReadOnlyList<Cell>)[.. column.Select(c => c.ForReader())]).ToList();
        return this with { Offers = heads, Cells = cells, Ranking = Ranked(Requirements, heads, cells) };
    }

    private static string Letter(int index) => ((char)('a' + index)).ToString();

    /// <summary>Every word of the table that a reader would see and that a person or an offer wrote: the requirements, their units, and the quoted words. The offers' names are checked by themselves.</summary>
    public IEnumerable<string> Words() => Requirements.SelectMany(r => new[] { r.Text, r.Unit }).Concat(Cells.SelectMany(c => c).SelectMany(c => c.ForReader().Evidence).SelectMany(e => new[] { e.Quote, e.Beside }))
        .Where(w => w.Length > 0).Distinct(StringComparer.Ordinal);

    public IEnumerable<string> Names() => Offers.Select(o => o.Name);

    /// <summary>How many cells are in each state, for the line under the table and for measuring.</summary>
    public IReadOnlyDictionary<State, int> Count() => Cells.SelectMany(c => c).GroupBy(c => c.State).ToDictionary(g => g.Key, g => g.Count());
}
