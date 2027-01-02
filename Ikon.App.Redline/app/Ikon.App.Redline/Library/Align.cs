/// <summary>What became of a clause between the two versions.</summary>
public enum PairKind
{
    /// <summary>The same words.</summary>
    Same,

    /// <summary>The same words, written differently: gaps, quote marks, dashes, the mark at the end.</summary>
    Formatting,

    /// <summary>The same words under another number.</summary>
    Renumbered,

    /// <summary>The only words that differ are numbers of clauses that were renumbered, so it points where it pointed before.</summary>
    Reference,

    /// <summary>The same words, some with a capital letter where they had none or the other way round: a word became a defined term, or stopped being one.</summary>
    Capitals,

    /// <summary>The same words in another paragraph: a clause that was joined to the one beside it, or one of two that a clause was cut into.</summary>
    Joined,

    /// <summary>A clause that was joined or cut and has words of its own that went or came. It belongs to the change of the clause it was joined to.</summary>
    Part,

    Changed,
    Added,
    Removed,
}

/// <summary>A clause of the old version with the clause of the new version that it became.</summary>
/// <param name="Old">Its place in the old version, or -1 when it is new.</param>
/// <param name="New">Its place in the new version, or -1 when it is gone.</param>
/// <param name="IsMoved">It stands at another place among the clauses around it.</param>
/// <param name="OldText">The old words that the new clause is compared with, when they are more than the old clause: it and the clause that was joined to it.</param>
/// <param name="NewText">The same for a clause that was cut in two.</param>
/// <param name="Whole">The difference between OldText and NewText, when they are more than the clause itself. Diff then marks only the words of this clause.</param>
/// <param name="Owner">For a part: the pair whose change it belongs to.</param>
/// <param name="Sign">What code found that the words alone do not show: a pointer at a clause that is now another one, an item under another introduction, a capital that makes a defined term.</param>
public sealed record Pair(int Old, int New, PairKind Kind, bool IsMoved, WordDiff? Diff, string? OldText = null, string? NewText = null, WordDiff? Whole = null, int Owner = -1, Signal? Sign = null)
{
    /// <summary>Whether a reader has to look at it. Everything else is set aside in the quiet list.</summary>
    public bool IsReal => Kind is PairKind.Changed or PairKind.Added or PairKind.Removed;

    /// <summary>Whether it is in the quiet list: moved without a change of words, renumbered, or written differently.</summary>
    public bool IsQuiet => !IsReal && Kind != PairKind.Part && (IsMoved || Kind != PairKind.Same);
}

/// <summary>One line of the two columns: a clause on the left, on the right, or on both.</summary>
/// <param name="Pair">The pair that the clause or clauses belong to. A moved pair has two lines, one for each side.</param>
public sealed record Row(int Old, int New, int Pair);

public sealed record Comparison(IReadOnlyList<Unit> Old, IReadOnlyList<Unit> New, IReadOnlyList<Pair> Pairs, IReadOnlyList<Row> Rows);

/// <summary>Finds for every clause of the old version the clause of the new one that it became, also when it was renumbered, moved or reworded.</summary>
public static partial class Align
{
    /// <summary>Two clauses that share fewer of their words than this are not the same clause.</summary>
    public const double Alike = 0.6;

    /// <summary>Between the same two unchanged clauses, less in common is enough.</summary>
    public const double AlikeInPlace = 0.34;

    /// <summary>Two clauses of one version count as one clause of the other when together they share this much of its words.</summary>
    public const double JoinedAlike = 0.5;

    private const string PointingWord = @"(?:sub-?)?(?:sections?|clauses?|articles?|paragraphs?)|§+";
    private const string NumberOfClause = @"\d{1,3}(?:\.\d{1,3})*(?:\([a-z0-9]{1,5}\))*";

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.None, Clauses.PatternTime)]
    private static partial Regex Word { get; }

    [GeneratedRegex("^" + NumberOfClause + "$", RegexOptions.None, Clauses.PatternTime)]
    private static partial Regex ClauseNumber { get; }

    // "clause", or "clauses 2.2, 4 and": a word that points at a clause stands directly before the number, with nothing but other clause numbers in between
    [GeneratedRegex(@"(?:\b(?:" + PointingWord + @"))\s*(?:" + NumberOfClause + @"\s*(?:,\s*(?:and|or)\b|,|\band\b|\bor\b|\bto\b|[-\u2013])\s*)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Clauses.PatternTime)]
    private static partial Regex Pointing { get; }

    // Every clause number that a text points at: "under clause 3.5", "clauses 2.2 and 8.1"
    [GeneratedRegex(@"(?:\b(?:" + PointingWord + @"))\s*(?<n>" + NumberOfClause + @")(?:\s*(?:,\s*(?:and|or)\b|,|\band\b|\bor\b|\bto\b|[-\u2013])\s*(?<n>" + NumberOfClause + "))*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Clauses.PatternTime)]
    private static partial Regex Pointers { get; }

    [GeneratedRegex(@"^(?:\([a-z0-9]{1,5}\))+", RegexOptions.None, Clauses.PatternTime)]
    private static partial Regex Brackets { get; }

    // A term that a version defines: a word with a capital letter in quote marks, as in '"Services" means' and '(the "Buyer")'
    [GeneratedRegex(@"[""\u201C](?<term>[^""\u201C\u201D]{1,60})[""\u201D]", RegexOptions.None, Clauses.PatternTime)]
    private static partial Regex Defined { get; }

    public static Comparison Run(Source before, Source after, CancellationToken stop = default) => Run(Clauses.Of(before), Clauses.Of(after), stop);

    public static Comparison Run(IReadOnlyList<Unit> before, IReadOnlyList<Unit> after, CancellationToken stop = default)
    {
        var (toNew, toOld) = (new int[before.Count], new int[after.Count]);
        Array.Fill(toNew, -1);
        Array.Fill(toOld, -1);
        var (plainOld, plainNew) = (before.Select(u => Plain.Of(u.Text)).ToArray(), after.Select(u => Plain.Of(u.Text)).ToArray());

        // 1. Clauses with the same words belong together, wherever they stand and whatever number they carry. First those whose words stand once in each version
        var (placesOld, placesNew) = (Places(plainOld), Places(plainNew));

        foreach (var (words, olds) in placesOld)
        {
            if (olds.Count == 1 && placesNew.TryGetValue(words, out var news) && news.Count == 1)
            {
                Tie(olds[0], news[0]);
            }
        }

        // A heading like "General" may stand in several places. Each is paired with the one between the same neighbours, and what is left over in order
        var (gapOld, gapNew) = Gaps(toNew, toOld);

        foreach (var (words, olds) in placesOld.Where(p => p.Value.Count > 1 || (placesNew.TryGetValue(p.Key, out var n) && n.Count > 1)))
        {
            if (!placesNew.TryGetValue(words, out var news))
            {
                continue;
            }

            foreach (var i in olds)
            {
                if (news.FirstOrDefault(j => toOld[j] < 0 && gapNew[j] == gapOld[i], -1) is var j and >= 0)
                {
                    Tie(i, j);
                }
            }

            foreach (var i in olds.Where(i => toNew[i] < 0))
            {
                if (news.FirstOrDefault(j => toOld[j] < 0, -1) is var j and >= 0)
                {
                    Tie(i, j);
                }
            }
        }

        stop.ThrowIfCancellationRequested();

        // 2. Of the rest, the clauses that share most of their words, with those between the same neighbours first
        var (bagsOld, bagsNew) = (before.Select(u => Bag(u.Text)).ToArray(), after.Select(u => Bag(u.Text)).ToArray());
        var index = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        for (var j = 0; j < after.Count; j++)
        {
            if (toOld[j] < 0)
            {
                foreach (var word in bagsNew[j].Keys)
                {
                    (index.TryGetValue(word, out var list) ? list : index[word] = []).Add(j);
                }
            }
        }

        (gapOld, gapNew) = Gaps(toNew, toOld);
        var likely = new List<(double Score, int Old, int New)>();

        for (var i = 0; i < before.Count; i++)
        {
            if (toNew[i] >= 0)
            {
                continue;
            }

            stop.ThrowIfCancellationRequested();
            var shared = new Dictionary<int, int>();

            foreach (var word in bagsOld[i].Keys)
            {
                // A word that stands in a great many clauses says nothing about which one this is
                if (index.TryGetValue(word, out var list) && list.Count <= 60)
                {
                    foreach (var j in list)
                    {
                        shared[j] = shared.GetValueOrDefault(j) + 1;
                    }
                }
            }

            // Clauses between the same neighbours are looked at even when they share only common words
            var near = Enumerable.Range(0, after.Count).Where(j => toOld[j] < 0 && gapNew[j] == gapOld[i]).Take(12);

            foreach (var j in shared.OrderByDescending(s => s.Value).Take(12).Select(s => s.Key).Union(near))
            {
                var alike = Likeness(bagsOld[i], bagsNew[j]);
                var isInPlace = gapNew[j] == gapOld[i];
                var isSameNumber = before[i].Number.Length > 0 && before[i].Number == after[j].Number;

                // A heading has too few words to be found by them anywhere but in its own place
                var least = Math.Min(bagsOld[i].Values.Sum(), bagsNew[j].Values.Sum()) < 6 ? isInPlace ? 0.4 : 2 : isInPlace ? AlikeInPlace : Alike;

                if (alike >= least && before[i].IsHeading == after[j].IsHeading)
                {
                    likely.Add((alike + (isInPlace ? 0.25 : 0) + (isSameNumber ? 0.05 : 0), i, j));
                }
            }
        }

        foreach (var (_, i, j) in likely.OrderByDescending(l => l.Score).ThenBy(l => l.Old).ThenBy(l => l.New))
        {
            if (toNew[i] < 0 && toOld[j] < 0)
            {
                Tie(i, j);
            }
        }

        // 3. The longest run of pairs that kept their order stayed where they were. The others moved
        var stayed = InOrder(toNew);
        // Where each numbered clause stands now, by its whole label. A paragraph without a number has the label of the clause above it and says nothing about where that clause went
        var numbers = new Dictionary<string, string>(StringComparer.Ordinal);
        var unsure = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < before.Count; i++)
        {
            if (before[i].Number.Length == 0 || before[i].Label.Length == 0)
            {
                continue;
            }

            // A clause that is gone, or one that a paragraph without a number became, is at no label now
            var now = toNew[i] >= 0 && after[toNew[i]].Number.Length > 0 ? after[toNew[i]].Label : "";

            if (!numbers.TryAdd(before[i].Label, now) && numbers[before[i].Label] != now)
            {
                unsure.Add(before[i].Label);
            }
        }

        foreach (var label in unsure)
        {
            numbers[label] = "";
        }

        var labelsNow = after.Where(u => u.Number.Length > 0).Select(u => u.Label).ToHashSet(StringComparer.Ordinal);
        var terms = before.Concat(after).SelectMany(u => Defined.Matches(u.Text)).SelectMany(m => Word.Matches(m.Groups["term"].Value)).Where(w => char.IsUpper(w.Value[0])).Select(w => w.Value.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        var pairs = new List<Pair>();
        var (pairOld, pairNew) = (new int[before.Count], new int[after.Count]);

        for (var i = 0; i < before.Count; i++)
        {
            stop.ThrowIfCancellationRequested();
            pairOld[i] = pairs.Count;

            if (toNew[i] < 0)
            {
                pairs.Add(new Pair(i, -1, PairKind.Removed, false, null));
                continue;
            }

            var j = toNew[i];
            pairNew[j] = pairs.Count;
            var isMoved = !stayed[i];
            var isEqual = plainOld[i] == plainNew[j];
            var diff = isEqual ? null : Words.Diff(before[i].Text, after[j].Text);

            // An item of a list means what the sentence that introduces the list makes of it: "loss of data" under "is liable for" and under "is not liable for"
            var (homeOld, homeNew) = (before[i].Parent, after[j].Parent);
            var isUnderAnother = homeOld >= 0 && homeNew >= 0 ? toNew[homeOld] != homeNew : (homeOld >= 0 || homeNew >= 0) && isMoved;
            var under = isUnderAnother
                ? new Signal("under", homeOld >= 0 ? before[homeOld].Label : "", homeNew >= 0 ? after[homeNew].Label : "")
                : null;

            // Words that differ only in gaps ("30 %" for "30%") are the same words
            if (isEqual || diff!.Hunks.Count == 0)
            {
                if (under != null)
                {
                    var (wasUnder, isUnder) = (homeOld >= 0 ? $"{before[homeOld].Text} {before[i].Text}" : before[i].Text, homeNew >= 0 ? $"{after[homeNew].Text} {after[j].Text}" : after[j].Text);
                    pairs.Add(new Pair(i, j, PairKind.Changed, isMoved, new WordDiff([], [], []), wasUnder, isUnder, Words.Diff(wasUnder, isUnder), Sign: under));
                    continue;
                }

                if (PointsElsewhere(before[i].Text, numbers, labelsNow) is { } pointer)
                {
                    pairs.Add(new Pair(i, j, PairKind.Changed, isMoved, new WordDiff([], [], []), Sign: pointer));
                    continue;
                }

                var kind = before[i].Number != after[j].Number ? PairKind.Renumbered : before[i].Text != after[j].Text ? PairKind.Formatting : PairKind.Same;
                pairs.Add(new Pair(i, j, kind, isMoved, null));
                continue;
            }

            if (string.Equals(plainOld[i], plainNew[j], StringComparison.OrdinalIgnoreCase))
            {
                // A capital letter is set aside unless it makes or unmakes a term that the contract defines
                var term = under ?? TermIn(diff, terms);
                pairs.Add(new Pair(i, j, term == null ? PairKind.Capitals : PairKind.Changed, isMoved, diff, Sign: term));
                continue;
            }

            var what = under == null && PointsAsBefore(before[i].Text, diff, numbers) ? PairKind.Reference : PairKind.Changed;
            pairs.Add(new Pair(i, j, what, isMoved, diff, Sign: under));
        }

        for (var j = 0; j < after.Count; j++)
        {
            if (toOld[j] < 0)
            {
                pairNew[j] = pairs.Count;
                pairs.Add(new Pair(-1, j, PairKind.Added, false, null));
            }
        }

        Join(before, after, pairs, pairOld, isOld: true, stop);
        Join(after, before, pairs, pairNew, isOld: false, stop);
        return new Comparison(before, after, pairs, Rows(toNew, toOld, stayed, pairOld, pairNew));

        void Tie(int i, int j) => (toNew[i], toOld[j]) = (j, i);
    }

    /// <summary>
    /// Finds the clauses that are gone only because their words now stand in the clause beside them, and the new ones that were cut out of the clause beside them.
    /// Such a clause is no change, and the clause beside it is compared with the words of both.
    /// </summary>
    /// <param name="side">The version that the lone clauses are in.</param>
    /// <param name="other">The version that has their words in one clause.</param>
    /// <param name="pairOf">For each clause of this side, its pair.</param>
    private static void Join(IReadOnlyList<Unit> side, IReadOnlyList<Unit> other, List<Pair> pairs, int[] pairOf, bool isOld, CancellationToken stop)
    {
        // For a clause that others were joined to: all of them, in their order
        var joined = new Dictionary<int, List<int>>();

        for (var i = 0; i < side.Count; i++)
        {
            var lone = pairs[pairOf[i]];

            if (lone.Kind != (isOld ? PairKind.Removed : PairKind.Added) || Word.Matches(side[i].Text).Count < 4)
            {
                continue;
            }

            stop.ThrowIfCancellationRequested();
            var words = Bag(side[i].Text);

            foreach (var step in (int[])[-1, 1])
            {
                // The nearest clause on that side that has a partner
                var k = i + step;

                while (k >= 0 && k < side.Count && pairs[pairOf[k]] is { Kind: PairKind.Removed or PairKind.Added } or { Kind: PairKind.Joined, Old: < 0 } or { Kind: PairKind.Joined, New: < 0 })
                {
                    k += step;
                }

                if (k < 0 || k >= side.Count || pairs[pairOf[k]] is not { Kind: PairKind.Changed or PairKind.Joined, IsMoved: false, Sign: null } beside || (isOld ? beside.NewText : beside.OldText) != null)
                {
                    continue;
                }

                var parts = joined.GetValueOrDefault(k) ?? [k];
                var with = parts.Append(i).Order().ToList();
                var whole = other[isOld ? beside.New : beside.Old].Text;
                var (before, both) = (string.Join(" ", parts.Select(p => side[p].Text)), string.Join(" ", with.Select(p => side[p].Text)));
                var (inWhole, alike) = (Bag(whole), Likeness(both, whole));

                // Most of its words are in the other version's clause, and together with it the clauses here are that clause more than they are without it
                if (words.Sum(w => Math.Min(w.Value, inWhole.GetValueOrDefault(w.Key))) < 0.7 * words.Values.Sum() || alike < JoinedAlike || alike <= Likeness(before, whole))
                {
                    continue;
                }

                // Its words are compared once, when all that was joined to the clause is known
                joined[k] = with;
                pairs[pairOf[i]] = lone with { Kind = PairKind.Joined, Owner = pairOf[k] };
                break;
            }
        }

        foreach (var (k, with) in joined)
        {
            stop.ThrowIfCancellationRequested();
            var beside = pairs[pairOf[k]];
            var (both, whole) = (string.Join(" ", with.Select(p => side[p].Text)), other[isOld ? beside.New : beside.Old].Text);
            var diff = isOld ? Words.Diff(both, whole) : Words.Diff(whole, both);
            var at = 0;

            foreach (var part in with)
            {
                // The words of this clause that are not in the other version, counted from its own beginning
                var (from, to) = (at, at + side[part].Text.Length);
                IReadOnlyList<Span> own = [.. (isOld ? diff.Removed : diff.Added).Where(s => s.Start < to && s.End > from).Select(s => new Span(Math.Max(s.Start, from) - from, Math.Min(s.End, to) - from))];
                at = to + 1;

                // A joined clause that lost or gained words of its own is part of the change, and is not set aside as "the same words"
                var kind = diff.Hunks.Count == 0 ? PairKind.Joined : part == k ? PairKind.Changed : own.Count > 0 ? PairKind.Part : PairKind.Joined;
                pairs[pairOf[part]] = (part == k, isOld) switch
                {
                    (true, true) => beside with { Kind = kind, Diff = diff with { Removed = own }, OldText = both, Whole = diff },
                    (true, false) => beside with { Kind = kind, Diff = diff with { Added = own }, NewText = both, Whole = diff },
                    (false, true) => pairs[pairOf[part]] with { Kind = kind, Diff = new WordDiff(own, [], []), Owner = pairOf[k] },
                    _ => pairs[pairOf[part]] with { Kind = kind, Diff = new WordDiff([], own, []), Owner = pairOf[k] },
                };
            }
        }
    }

    private static Dictionary<string, List<int>> Places(string[] plain)
    {
        var places = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        for (var i = 0; i < plain.Length; i++)
        {
            (places.TryGetValue(plain[i], out var list) ? list : places[plain[i]] = []).Add(i);
        }

        return places;
    }

    /// <summary>For each clause without a partner, how many clauses before it stayed where they were: two clauses with the same count stand between the same neighbours. -1 for a clause that has a partner.</summary>
    private static (int[] Old, int[] New) Gaps(int[] toNew, int[] toOld)
    {
        var stayed = InOrder(toNew);
        var (gapOld, gapNew) = (new int[toNew.Length], new int[toOld.Length]);

        for (var (i, count) = (0, 0); i < toNew.Length; i++)
        {
            gapOld[i] = toNew[i] >= 0 ? -1 : count;
            count += toNew[i] >= 0 && stayed[i] ? 1 : 0;
        }

        for (var (j, count) = (0, 0); j < toOld.Length; j++)
        {
            gapNew[j] = toOld[j] >= 0 ? -1 : count;
            count += toOld[j] >= 0 && stayed[toOld[j]] ? 1 : 0;
        }

        return (gapOld, gapNew);
    }

    /// <summary>The words of a text without their capitals, each with how often it stands there.</summary>
    public static Dictionary<string, int> Bag(string text)
    {
        var bag = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (Match word in Word.Matches(text))
        {
            var key = word.Value.ToLowerInvariant();
            bag[key] = bag.GetValueOrDefault(key) + 1;
        }

        return bag;
    }

    /// <summary>How much of their words two clauses share, from 0 to 1.</summary>
    public static double Likeness(string a, string b) => Likeness(Bag(a), Bag(b));

    private static double Likeness(Dictionary<string, int> a, Dictionary<string, int> b)
    {
        var (sizeA, sizeB) = (a.Values.Sum(), b.Values.Sum());

        if (sizeA == 0 || sizeB == 0)
        {
            return 0;
        }

        var shared = a.Sum(word => Math.Min(word.Value, b.GetValueOrDefault(word.Key)));
        return 2.0 * shared / (sizeA + sizeB);
    }

    /// <summary>Which of the paired clauses belong to the longest run that is in the same order in both versions.</summary>
    private static bool[] InOrder(int[] toNew)
    {
        var olds = Enumerable.Range(0, toNew.Length).Where(i => toNew[i] >= 0).ToArray();
        var (tails, before) = (new List<int>(), new int[olds.Length]);

        for (var k = 0; k < olds.Length; k++)
        {
            var (low, high) = (0, tails.Count);

            while (low < high)
            {
                var middle = (low + high) / 2;

                if (toNew[olds[tails[middle]]] < toNew[olds[k]])
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            before[k] = low > 0 ? tails[low - 1] : -1;

            if (low == tails.Count)
            {
                tails.Add(k);
            }
            else
            {
                tails[low] = k;
            }
        }

        var stayed = new bool[toNew.Length];

        for (var k = tails.Count > 0 ? tails[^1] : -1; k >= 0; k = before[k])
        {
            stayed[olds[k]] = true;
        }

        return stayed;
    }

    /// <summary>Whether a clause differs only in the numbers of clauses it points at, each changed as that clause was renumbered.
    /// A number counts as a pointer only directly after a word that points ("clause 4", "clauses 2.2 and 8.1"), and never before a unit: "3.5%" and "within 5 days" are figures.</summary>
    private static bool PointsAsBefore(string before, WordDiff diff, Dictionary<string, string> numbers)
    {
        if (diff.Hunks.Count == 0 || diff.IsCoarse || diff.Removed.Count != diff.Hunks.Count)
        {
            return false;
        }

        for (var h = 0; h < diff.Hunks.Count; h++)
        {
            var (gone, come) = (diff.Hunks[h].Old.Trim(), diff.Hunks[h].New.Trim());
            var (lead, tail) = (before[..diff.Removed[h].Start], before[diff.Removed[h].End..]);

            // "clause 7.2(a)": the item has to be where it was, under the clause's new number
            var item = Brackets.Match(tail).Value;

            if (!ClauseNumber.IsMatch(gone) || !numbers.TryGetValue(gone + item, out var now) || now.Length == 0 || now != come + item || !Pointing.IsMatch(lead) || Clauses.IsMeasured(tail))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A pointer whose words stayed while the clause it names became another one: "under clause 3.5" after 3.5 was renumbered to 3.6. Null when every pointer still points where it did.</summary>
    /// <param name="numbers">For each numbered clause of the old version, its label now, or nothing when it is gone.</param>
    /// <param name="labelsNow">The labels of the new version's numbered clauses.</param>
    private static Signal? PointsElsewhere(string text, Dictionary<string, string> numbers, HashSet<string> labelsNow)
    {
        foreach (Match found in Pointers.Matches(text))
        {
            foreach (Capture number in found.Groups["n"].Captures)
            {
                // The clause moved to another number, or it is gone and its number now belongs to another clause
                if (numbers.TryGetValue(number.Value, out var now) && now != number.Value && (now.Length > 0 || labelsNow.Contains(number.Value)))
                {
                    return new Signal("pointer", number.Value, now);
                }
            }
        }

        return null;
    }

    /// <summary>The first word that differs only in its capital letter and is a term that the contract defines.</summary>
    private static Signal? TermIn(WordDiff diff, HashSet<string> terms)
    {
        foreach (var hunk in diff.Hunks)
        {
            var (was, now) = (Word.Matches(hunk.Old), Word.Matches(hunk.New));

            for (var w = 0; w < Math.Min(was.Count, now.Count); w++)
            {
                if (was[w].Value != now[w].Value && terms.Contains(was[w].Value.ToLowerInvariant()))
                {
                    return new Signal("term", was[w].Value, now[w].Value);
                }
            }
        }

        return null;
    }

    private static List<Row> Rows(int[] toNew, int[] toOld, bool[] stayed, int[] pairOld, int[] pairNew)
    {
        var rows = new List<Row>();
        var (i, j) = (0, 0);

        while (i < toNew.Length || j < toOld.Length)
        {
            // A clause that is gone, or that moved away from here
            if (i < toNew.Length && (toNew[i] < 0 || !stayed[i]))
            {
                rows.Add(new Row(i, -1, pairOld[i]));
                i++;
            }
            else if (j < toOld.Length && (toOld[j] < 0 || !stayed[toOld[j]]))
            {
                rows.Add(new Row(-1, j, pairNew[j]));
                j++;
            }
            else if (i < toNew.Length && j < toOld.Length)
            {
                rows.Add(new Row(i, j, pairOld[i]));
                i++;
                j++;
            }
            else
            {
                break;
            }
        }

        return rows;
    }
}
