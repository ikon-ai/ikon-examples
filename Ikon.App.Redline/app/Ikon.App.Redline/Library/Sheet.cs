/// <summary>One change that a reader has to look at: a clause whose words changed, or a run of clauses that are new or gone.</summary>
/// <param name="Id">Its number on the page, from 1, in the order of the new version.</param>
/// <param name="Pairs">Which pairs of the comparison it is: one, or the clauses of a run that came or went together.</param>
/// <param name="Kind">"changed", "added" or "removed".</param>
/// <param name="Topics">What it may be about, the likeliest first.</param>
/// <param name="Mark">A fingerprint of both versions of the clause. An explanation is shown only with the words it was written and checked for.</param>
/// <param name="IsWithheld">Its words went and came together with words that stayed: a clause too long to compare word by word, or one that is new or gone here and stands mostly in the other version too.
/// Its owner sees them. A reader with a link does not.</param>
public sealed record Change(int Id, IReadOnlyList<int> Pairs, string Kind, bool IsMoved, string OldLabel, string NewLabel, string Heading, IReadOnlyList<Topic> Topics, IReadOnlyList<Signal> Signals, IReadOnlyList<Hunk> Hunks, string Mark, Ground Ground,
    bool IsWithheld = false);

/// <summary>What a model wrote about a change, after the check.</summary>
/// <param name="Text">The sentence or two that passed, or nothing.</param>
/// <param name="Refused">Why what the model wrote is not shown, or null.</param>
/// <param name="Favours">The party that the model thinks the change favours, as the contract writes it, or nothing.</param>
/// <param name="Weight">How much the model thinks it matters: "low", "medium", "high" or nothing.</param>
public sealed record Explained(int Id, string Mark, string Text, Topic Topic, string Favours, string Weight, Why? Refused);

/// <summary>Everything that was written about one comparison.</summary>
/// <param name="Left">How many changes got no explanation because there were more than a comparison explains.</param>
public sealed record Explanations(IReadOnlyList<Explained> All, bool IsDone, int Left = 0)
{
    public static Explanations None { get; } = new([], true);

    public int RefusedCount => All.Count(e => e.Refused != null);
}

/// <summary>Puts a comparison into the shapes that the page draws: all of it for its owner, and only the changed words for a reader with a link.</summary>
public static class Sheet
{
    /// <summary>A comparison explains at most this many changes. The page says so when there are more.</summary>
    public const int MostExplained = 60;

    /// <summary>A clause that is new or gone shares at least this much of its words with one clause of the other version when it was moved and reworded, not written or deleted.</summary>
    public const double Recast = 0.7;

    public static IReadOnlyList<Change> Changes(Comparison compared)
    {
        var names = Ground.NamesOf(compared.Old.Concat(compared.New).Select(u => u.Text));
        var changes = new List<Change>();
        var seen = new HashSet<int>();
        var run = new List<int>();
        var partsOf = compared.Pairs.Select((p, index) => (Pair: p, Index: index)).Where(p => p.Pair.Kind == PairKind.Part).ToLookup(p => p.Pair.Owner, p => p.Index);
        Dictionary<string, int>[]? bagsOld = null, bagsNew = null;

        foreach (var row in compared.Rows)
        {
            var pair = compared.Pairs[row.Pair];

            // A clause that moved has a line on each side. It counts where it stands now
            if (pair.New >= 0 && row.New < 0)
            {
                continue;
            }

            // Clauses that came or went one after the other are one change: a whole part that is new, or gone. A heading begins the next one,
            // unless it stands under the heading that began this one, as "K.1 Pages" stands under "K. Advertising"
            if (run.Count > 0 && (pair.Kind != compared.Pairs[run[0]].Kind || (Of(pair).IsHeading && !(Of(compared.Pairs[run[0]]) is { IsHeading: true, Label.Length: > 0 } first && Of(pair).Label.StartsWith(first.Label, StringComparison.Ordinal)))))
            {
                EndRun();
            }

            if (pair.Kind is PairKind.Added or PairKind.Removed)
            {
                run.Add(row.Pair);
                continue;
            }

            if (!pair.IsReal || !seen.Add(row.Pair))
            {
                continue;
            }

            var (before, after) = (compared.Old[pair.Old], compared.New[pair.New]);
            var (oldText, newText) = (pair.OldText ?? before.Text, pair.NewText ?? after.Text);

            // The marks of the words as they stand in the text that the model and the check are given, which is more than the clause when another was joined to it
            var diff = pair.Whole ?? pair.Diff!;
            var signals = Signals.Of(diff);
            var ground = new Ground(oldText, newText, diff, $"{before.Heading} {after.Heading} {before.Label} {after.Label}", names, signals);
            Add([row.Pair, .. partsOf[row.Pair]], "changed", pair.IsMoved, before.Label, after.Label, after.Heading, ground, diff.Hunks,
                Topics.Of($"{Around(oldText, diff.Removed)} {Around(newText, diff.Added)}", after.Heading, $"{oldText} {newText}"), pair.Sign == null ? signals : [pair.Sign, .. signals],
                diff.IsCoarse || diff.Hunks.Any(h => IsRecast(h.Old, BagsNew()) || IsRecast(h.New, BagsOld())));
        }

        EndRun();
        return changes;

        Unit Of(Pair pair) => pair.Old >= 0 ? compared.Old[pair.Old] : compared.New[pair.New];

        Dictionary<string, int>[] BagsOld() => bagsOld ??= [.. compared.Old.Select(u => Align.Bag(u.Text))];

        Dictionary<string, int>[] BagsNew() => bagsNew ??= [.. compared.New.Select(u => Align.Bag(u.Text))];

        // A short clause that came or went ("No refunds.") is a change like any other, and so is a heading: nothing that is new or gone is left out
        void EndRun()
        {
            var units = run.Select(p => Of(compared.Pairs[p])).ToList();
            var pairs = run.ToList();
            run.Clear();

            if (units.Count == 0)
            {
                return;
            }

            var isNew = compared.Pairs[pairs[0]].Kind == PairKind.Added;
            var text = string.Join("\n", units.Select(u => u.Text));
            var (first, last) = (units.FirstOrDefault(u => u.Label.Length > 0)?.Label ?? "", units.LastOrDefault(u => u.Label.Length > 0)?.Label ?? "");

            // "6" for a part with its clauses 6.1 and 6.2, "3.2 to 3.4" for clauses side by side. "3.10" does not stand under "3.1"
            var label = first == last || last.StartsWith(first + ".", StringComparison.Ordinal) || last.StartsWith(first + "(", StringComparison.Ordinal) || last.StartsWith(first + ", ", StringComparison.Ordinal) ? first : $"{first} to {last}";
            var heading = units[0].Heading;
            var ground = new Ground(isNew ? "" : text, isNew ? text : "", null, $"{heading} {label}", names, []);
            var others = isNew ? BagsOld() : BagsNew();
            Add(pairs, isNew ? "added" : "removed", false, isNew ? "" : label, isNew ? label : "", heading, ground, [.. units.Select(u => isNew ? new Hunk("", u.Text) : new Hunk(u.Text, ""))], Topics.Of(text, heading, text), [],
                units.Any(u => IsRecast(u.Text, others)));
        }

        void Add(IReadOnlyList<int> pairs, string kind, bool isMoved, string oldLabel, string newLabel, string heading, Ground ground, IReadOnlyList<Hunk> hunks, IReadOnlyList<Topic> topics, IReadOnlyList<Signal> signals, bool isWithheld)
        {
            var mark = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"{ground.Old}\n\f\n{ground.New}")))[..16];
            changes.Add(new Change(changes.Count + 1, pairs, kind, isMoved, oldLabel, newLabel, heading, topics, signals, hunks, mark, ground, isWithheld));
        }
    }

    /// <summary>Whether most of a clause's words, or of a long stretch that went or came, stand in one or two clauses of the other version: it was moved and reworded or cut in two, and most of its words stayed.</summary>
    private static bool IsRecast(string text, Dictionary<string, int>[] others)
    {
        var words = Align.Bag(text);
        var count = words.Values.Sum();

        if (count < 8)
        {
            return false;
        }

        // The two clauses that have most of its words: a clause that was cut in two stands in both
        var best = others.Select(other => (Other: other, Shared: words.Sum(w => Math.Min(w.Value, other.GetValueOrDefault(w.Key))))).OrderByDescending(o => o.Shared).Take(2).ToList();
        return best.Count > 0 && words.Sum(w => Math.Min(w.Value, best.Sum(b => b.Other.GetValueOrDefault(w.Key)))) >= Recast * count;
    }

    /// <summary>The changed words with the word or two beside them: of "30 days" only the number changes, and the "days" says what it is about.</summary>
    private static string Around(string text, IReadOnlyList<Span> changed)
    {
        var words = new StringBuilder();

        foreach (var span in changed)
        {
            var (from, to) = (Math.Max(0, span.Start - 24), Math.Min(text.Length, span.End + 24));

            // Whole words only: half a word could pass for another
            from = from == 0 ? 0 : text.IndexOf(' ', from) is var gap and >= 0 && gap < span.Start ? gap : span.Start;
            to = to == text.Length ? to : text.LastIndexOf(' ', to) is var last && last > span.End ? last : span.End;
            words.Append(text, from, to - from).Append(" | ");
        }

        return words.ToString();
    }

    /// <summary>The explanations that still belong to the words on the page, by the number of their change.</summary>
    private static Dictionary<int, Explained> Fitting(IReadOnlyList<Change> changes, Explanations explanations)
    {
        var marks = changes.ToDictionary(c => c.Id, c => c.Mark);
        return explanations.All.Where(e => marks.GetValueOrDefault(e.Id) == e.Mark).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
    }

    private static object Card(Change change, Explained? explained, bool isReader) => new
    {
        id = change.Id,
        kind = change.Kind,
        parts = change.Pairs.Count,
        moved = change.IsMoved,
        oldLabel = change.OldLabel,
        newLabel = change.NewLabel,

        // A heading is words of the contract that did not change, so a reader with a link does not get it
        heading = isReader ? "" : change.Heading,
        topic = (explained?.Topic ?? change.Topics[0]).ToString().ToLowerInvariant(),

        // Words that went and came in one stretch with words that stayed are not for a reader either
        held = isReader && change.IsWithheld,
        signals = change.Signals.Where(s => !(isReader && change.IsWithheld) || s.Kind is "pointer" or "under").Select(s => new { kind = s.Kind, old = s.Old, @new = s.New }),
        hunks = isReader && change.IsWithheld ? [] : change.Hunks.Select(h => new { old = h.Old, @new = h.New }),
    };

    /// <summary>The comparison as its owner reads it: both versions line by line, the changes, and what was set aside.</summary>
    public static string View(Comparison compared, IReadOnlyList<Change> changes, string oldName, string newName)
    {
        var changeOf = changes.SelectMany(c => c.Pairs.Select(p => (Pair: p, c.Id))).ToDictionary(c => c.Pair, c => c.Id);
        var (gone, come) = (new Dictionary<int, IReadOnlyList<Span>>(), new Dictionary<int, IReadOnlyList<Span>>());

        foreach (var pair in compared.Pairs.Where(p => p is { Kind: PairKind.Changed or PairKind.Reference or PairKind.Capitals or PairKind.Joined or PairKind.Part, Diff: not null }))
        {
            if (pair.Old >= 0)
            {
                gone[pair.Old] = pair.Diff!.Removed;
            }

            if (pair.New >= 0)
            {
                come[pair.New] = pair.Diff!.Added;
            }
        }

        return JsonSerializer.Serialize(new
        {
            oldName,
            newName,
            parties = Parties.Of(compared.New),
            old = compared.Old.Select(u => Line(u, gone)),
            @new = compared.New.Select(u => Line(u, come)),
            rows = compared.Rows.Select(r => new[] { r.Old, r.New, changeOf.GetValueOrDefault(r.Pair), Quiet(compared.Pairs[r.Pair]), compared.Pairs[r.Pair].IsMoved ? r.Pair + 1 : 0 }),
            changes = changes.Select(c => Card(c, null, false)),
            quiet = QuietList(compared),
        }, Stored.Json);

        static object Line(Unit unit, Dictionary<int, IReadOnlyList<Span>> marks) => new
        {
            l = unit.Number.Length > 0 ? unit.Label : "",
            h = unit.IsHeading,
            t = unit.Text,
            m = marks.TryGetValue(unit.Index, out var spans) ? spans.Select(s => new[] { s.Start, s.End }) : [],
        };
    }

    // 0 nothing to say, 1 written differently, 2 renumbered, 3 words that differ without being a change (a pointer at a renumbered clause, a capital letter, a clause that was joined or cut), 4 a real change
    private static int Quiet(Pair pair) => pair.Kind switch { PairKind.Same => 0, PairKind.Formatting => 1, PairKind.Renumbered => 2, PairKind.Reference or PairKind.Capitals or PairKind.Joined => 3, _ => 4 };

    // A clause that moved and was also renumbered, or differs in a capital, is listed under what else differs, and says that it moved
    private static IEnumerable<object> QuietList(Comparison compared) => compared.Pairs.Where(p => p.IsQuiet).OrderBy(p => p.New).Select(p => (object)new
    {
        kind = p.Kind == PairKind.Same ? "moved" : p.Kind.ToString().ToLowerInvariant(),
        moved = p.IsMoved,
        oldLabel = p.Old >= 0 ? compared.Old[p.Old].Label : "",
        newLabel = p.New >= 0 ? compared.New[p.New].Label : "",
        row = p.New,
        oldRow = p.Old,
    });

    /// <summary>What was written about the changes, for the page: by the number of the change.</summary>
    public static string Notes(IReadOnlyList<Change> changes, Explanations explanations)
    {
        var fitting = Fitting(changes, explanations);
        return JsonSerializer.Serialize(new
        {
            done = explanations.IsDone,
            left = explanations.Left,
            refused = fitting.Values.Count(e => e.Refused != null),
            notes = fitting.Values.OrderBy(e => e.Id).Select(Note),
        }, Stored.Json);
    }

    private static object Note(Explained e) => new { id = e.Id, text = e.Text, topic = e.Topic.ToString().ToLowerInvariant(), favours = e.Favours, weight = e.Weight, refused = e.Refused?.ToString().ToLowerInvariant() ?? "" };

    /// <summary>The comparison as somebody with its link reads it: the changes with the words that went and came, what code saw, and the explanations that name nothing but changed words, roles and defined terms.
    /// No word that only stayed the same, no heading, no name of a file, and no name of a party that is not an ordinary role such as "Supplier".</summary>
    public static string Shared(Comparison compared, IReadOnlyList<Change> changes, Explanations explanations)
    {
        var fitting = Fitting(changes, explanations);
        var texts = compared.Old.Concat(compared.New).Select(u => u.Text).ToList();
        var parties = Parties.Of(compared.New) is { } found && found.All(Parties.IsRole) ? found : [];
        var known = Parties.Sayable(texts);
        var notes = changes.Where(c => fitting.ContainsKey(c.Id)).Select(c => ForReader(c, fitting[c.Id], parties, known)).ToList();
        return JsonSerializer.Serialize(new
        {
            oldName = "",
            newName = "",
            parties,
            changes = changes.Select(c => Card(c, fitting.GetValueOrDefault(c.Id), true)),
            quietCount = compared.Pairs.Count(p => p.IsQuiet),
            notes = new { done = true, left = explanations.Left, refused = notes.Count(e => e.Refused != null), notes = notes.Select(Note) },
        }, Stored.Json);
    }

    /// <summary>An explanation as a reader with the link gets it. One that states a number, a date or a name which is not among the changed words would carry words that stayed the same, and is left out.</summary>
    /// <param name="known">Words with a capital letter that may be said anyway: ordinary roles and the terms that the contract defines.</param>
    public static Explained ForReader(Change change, Explained explained, IReadOnlyList<string> parties, IReadOnlySet<string> known)
    {
        if (explained.Refused != null || explained.Text.Length == 0)
        {
            return explained with { Favours = "" };
        }

        var changed = string.Join(" ", change.Hunks.SelectMany(h => (string[])[h.Old, h.New]));
        var isOnlyChanged = !change.IsWithheld && Figures.Unproven(explained.Text, changed, known, withUnits: false) == null;
        return isOnlyChanged ? explained with { Favours = parties.Contains(explained.Favours) ? explained.Favours : "" } : explained with { Text = "", Favours = "", Weight = "", Refused = Why.Unchanged };
    }

    /// <summary>What a link would leave out, for the owner to read before it is made.</summary>
    /// <returns>How many changes a reader gets without their words, and how many explanations a reader does not get.</returns>
    public static (int Withheld, int LeftOut) HeldBack(string shared)
    {
        using var read = JsonDocument.Parse(shared);
        return (read.RootElement.GetProperty("changes").EnumerateArray().Count(c => c.GetProperty("held").GetBoolean()),
            read.RootElement.GetProperty("notes").GetProperty("notes").EnumerateArray().Count(n => n.GetProperty("refused").GetString() == "unchanged"));
    }

    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        // These hold one of a few fixed words of the app, never a word of a contract or a model
        JsonValueKind.Object => element.EnumerateObject().Where(p => p.Name is not ("kind" or "topic" or "refused" or "weight")).SelectMany(p => Strings(p.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        JsonValueKind.String => [element.GetString()!],
        _ => [],
    };

    /// <summary>Every word in what a reader with the link would get, for the check before a link is made. It is read out of that very text, so nothing can be shared that was not checked.</summary>
    public static IReadOnlyList<string> SharedWords(string shared)
    {
        using var read = JsonDocument.Parse(shared);
        return [.. Strings(read.RootElement).Where(w => w.Length > 0)];
    }
}
