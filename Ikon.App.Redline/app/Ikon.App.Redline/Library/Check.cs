/// <summary>Why a sentence that a model wrote about a change is not shown.</summary>
public enum Why
{
    /// <summary>Not one or two plain sentences: too short, too long, a link, markup.</summary>
    Shape,

    /// <summary>A number, an amount or a length of time that is in neither version of the clause.</summary>
    Number,

    /// <summary>A month or a weekday that is in neither version of the clause.</summary>
    Date,

    /// <summary>A name of a party or a defined term that is in neither version of the clause.</summary>
    Name,

    /// <summary>Words in quote marks that are in neither version of the clause.</summary>
    Quote,

    /// <summary>It says the change went the other way: "from 30 to 90" or "90, up from 30" when it was from 90 to 30, "raised" when the number fell, "removed" when words were only added.
    /// Also when code can't tell which way it says the change went.</summary>
    Direction,

    /// <summary>It tells the reader what to do.</summary>
    Advice,

    /// <summary>It passed the check, and a link leaves it out: it states a number, a date or a name that is not among the changed words.</summary>
    Unchanged,
}

/// <summary>What a sentence about one change is checked against: the words of that clause in both versions, and nothing else of the contract.</summary>
/// <param name="Old">The clause as it was, or nothing when it is new.</param>
/// <param name="New">The clause as it is, or nothing when it is gone.</param>
/// <param name="Diff">The words that went and came, or null when the whole clause went or came.</param>
/// <param name="Beside">What stands at the clause and may be named too: its heading and its numbers.</param>
/// <param name="Names">The parties of this contract, as <see cref="Figures.Key"/> gives them: the roles it writes with a capital letter and the names it gives in brackets. A sentence may name one only when the clause does.</param>
/// <param name="Signals">What code saw in the change: a "not" that went, a "shall" that became "may". A sentence may not say the opposite.</param>
public sealed record Ground(string Old, string New, WordDiff? Diff, string Beside, IReadOnlySet<string> Names, IReadOnlyList<Signal>? Signals = null)
{
    public string Gone => Diff?.OldWords ?? (New.Length == 0 ? Old : "");

    public string Come => Diff?.NewWords ?? (Old.Length == 0 ? New : "");

    /// <summary>The parties of a contract: the ordinary roles ("Supplier", "Buyer") that it writes with a capital letter where no sentence begins, and the names it gives in brackets ('(the "Buyer")').</summary>
    public static HashSet<string> NamesOf(IEnumerable<string> texts)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var text in texts)
        {
            names.UnionWith(Figures.Names(text).Where(n => !n.IsFirst && Parties.IsRole(n.Word)).Select(n => Figures.Key(n.Word)));
            names.UnionWith(Parties.NamedIn(text).Select(Figures.Key));
        }

        return names;
    }
}

/// <summary>Decides whether a sentence that a model wrote about a change may be shown. The model explains; it never states a fact that the two versions of the clause do not hold.
/// What the code can't decide it refuses. It knows English only.</summary>
public static partial class Check
{
    public const int Shortest = 12;
    public const int Longest = 320;

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const int PatternTime = Clauses.PatternTime;

    [GeneratedRegex(@"://|www\.|[<>\[\]{}*_#|`]|\n", RegexOptions.None, PatternTime)]
    private static partial Regex Markup { get; }

    [GeneratedRegex(@"[.!?][""'”’)]?\s+(?=[\p{Lu}""“'(])", RegexOptions.None, PatternTime)]
    private static partial Regex SentenceEnd { get; }

    [GeneratedRegex(@"\byou\s+(should|ought|had better|may want|might want|would do well)\b|\b(we|i)\s+(recommend|suggest|advise)\b|\b(consult|seek|get|take)\s+(an?\s+|legal\s+|independent\s+|professional\s+)*(lawyer|attorney|solicitor|counsel|advice)\b|\bit is (advisable|recommended)\b|\bit would be (wise|sensible|prudent|better|best)\b|\b(do not|don't) sign\b|\b(advisable|unwise|better to|best to|worth (asking|negotiating|raising|checking|pushing|insisting|a))\b", Loose, PatternTime)]
    private static partial Regex Advising { get; }

    // A sentence that begins with an order to the reader: "Ask the Supplier to restore the old notice period."
    [GeneratedRegex(@"(?:^|[.!?]\s+)(?:ask|negotiate|insist|reject|refuse|accept|consider|make sure|ensure|check|push|request|demand|seek|try|avoid|beware|be careful|do not|don't)\b", Loose, PatternTime)]
    private static partial Regex Ordering { get; }

    [GeneratedRegex(@"\bshould\b", Loose, PatternTime)]
    private static partial Regex Should { get; }

    [GeneratedRegex(@"[""“]([^""“”]{1,200})[""”]|(?<![\p{L}\p{N}])['‘]([^'‘’]{2,200})['’](?![\p{L}\p{N}])", RegexOptions.None, PatternTime)]
    private static partial Regex Quoted { get; }

    // "clause 7.2", "Schedule 1": the number of a clause is no figure of the contract. It may be named when it is this clause's own or stands in its words
    [GeneratedRegex(@"\b(?:sub-?)?(?:sections?|clauses?|articles?|paragraphs?|schedules?|annex(?:es)?|appendix|exhibits?)\s+(?<n>\d{1,3}(?:\.\d{1,3})*(?:\([a-z0-9]{1,5}\))*)", Loose, PatternTime)]
    private static partial Regex ClauseNamed { get; }

    // "from 90 days to 30", "from EUR 1,000,000 to EUR 500,000"
    [GeneratedRegex(@"\bfrom\s+(?<x>(?:[^.;!?]|(?<=\d)\.(?=\d)){1,60}?)\s+(?:down\s+|up\s+)?to\s+(?<y>(?:[^.;!?,]|(?<=\d)[.,](?=\d)){1,60})", Loose, PatternTime)]
    private static partial Regex FromTo { get; }

    // "30 days instead of 90", "45 days, up from 30", "14 days, where it had 30": what it is stands before these words, and what it was after them
    [GeneratedRegex(@"(?<now>(?:[^.;!?]|(?<=\d)\.(?=\d)){1,90}?)[,\s]\s*(?<how>instead of|rather than|up from|down from|where (?:it|they|this|that) (?:was|were|had|used to be)|compared (?:with|to))\s+(?<was>(?:[^.;!?,]|(?<=\d)[.,](?=\d)){1,60})", Loose, PatternTime)]
    private static partial Regex NowWas { get; }

    // "used to be 90 days", "was previously 90 days": what follows is what it was
    [GeneratedRegex(@"\b(?:used to (?:be|have|get|give|pay|run|last|take)|(?:was|were|had) (?:previously|formerly|earlier|before)|previously|formerly|no longer)\s+(?<was>(?:[^.;!?,]|(?<=\d)[.,](?=\d)){1,50})", Loose, PatternTime)]
    private static partial Regex Was { get; }

    // "is now 30 days", "now has 45 days": what follows is what it is
    [GeneratedRegex(@"\bnow\s+(?<now>(?:[^.;!?,]|(?<=\d)[.,](?=\d)){1,50})", Loose, PatternTime)]
    private static partial Regex Now { get; }

    [GeneratedRegex(@"\b(drops?|dropped|falls?|fell|fallen|decreas\w+|reduc\w+|shorten\w*|shorter|lower\w*|cuts?|halv\w+|shrinks?|shrunk|narrow\w*)\b", Loose, PatternTime)]
    private static partial Regex Less { get; }

    [GeneratedRegex(@"\b(rises?|rose|risen|rais\w+|increas\w+|extend\w*|longer|lengthen\w*|higher|grows?|grew|grown|doubl\w+|tripl\w+)\b", Loose, PatternTime)]
    private static partial Regex More { get; }

    [GeneratedRegex(@"\b(removes?|removed|removal|deletes?|deleted|deletion|taken out|struck|strikes)\b", Loose, PatternTime)]
    private static partial Regex SaysGone { get; }

    [GeneratedRegex(@"\b(adds?|added|addition|introduces?|introduced|inserts?|inserted)\b", Loose, PatternTime)]
    private static partial Regex SaysCome { get; }

    [GeneratedRegex(@"\bno longer\b", Loose, PatternTime)]
    private static partial Regex NoLonger { get; }

    [GeneratedRegex(@"\b(not|no|never|neither|nor|none|without|unless|except|excluding|cannot)\b|n['’]t\b", Loose, PatternTime)]
    private static partial Regex Negation { get; }

    // After "shall" became "may", the party is no longer bound. A sentence that says it "must" is wrong, unless it speaks of what was
    [GeneratedRegex(@"\b(must|has to|have to|is required to|are required to|is obliged to|are obliged to|is bound to)\b", Loose, PatternTime)]
    private static partial Regex SaysBound { get; }

    [GeneratedRegex(@"\b(no longer|used to|previously|formerly|before|was|were|had|instead of|rather than|not|n['’]t)\b", Loose, PatternTime)]
    private static partial Regex SaysBefore { get; }

    [GeneratedRegex(@"\b(may|can|is free to|are free to) now\b|\bnow (may|can|is free to|are free to)\b|\bno longer (has|have|needs?) to\b|\bno longer must\b", Loose, PatternTime)]
    private static partial Regex SaysFree { get; }

    [GeneratedRegex(@"\bstill\s+(may not|cannot|can't|can not|must not|shall not|is not|are not|does not|do not|not)\b", Loose, PatternTime)]
    private static partial Regex StillNot { get; }

    [GeneratedRegex(@"\bstill\s+(may|can|is allowed|are allowed|is entitled|are entitled|has the right|have the right)\b(?!\s+not)", Loose, PatternTime)]
    private static partial Regex StillMay { get; }

    /// <summary>Why a sentence about a change is not shown, or null when it may be.</summary>
    public static Why? Sentence(string sentence, Ground ground)
    {
        sentence = sentence.Trim();

        if (sentence.Length is < Shortest or > Longest || Markup.IsMatch(sentence) || SentenceEnd.Matches(sentence).Count > 1 || !sentence.Any(char.IsLetter))
        {
            return Why.Shape;
        }

        var both = $"{ground.Old} {ground.New}";

        // "The Buyer should ask for 90 days again." A clause may itself say "should", and a sentence about it may then say so too
        if (Advising.IsMatch(sentence) || Ordering.IsMatch(sentence) || (Should.IsMatch(sentence) && !Should.IsMatch(both)))
        {
            return Why.Advice;
        }

        var words = Words.Pieces(both).Select(p => p.Key.ToLowerInvariant()).ToList();

        // Words in quote marks are words of the contract, so they have to stand there as whole words: “all” is not in "shall". One capital letter in quotes ("A") is a name and is checked as one
        foreach (Match quote in Quoted.Matches(sentence))
        {
            var quoted = Words.Pieces(quote.Groups[1].Success ? quote.Groups[1].Value : quote.Groups[2].Value).Select(p => p.Key.ToLowerInvariant()).ToList();

            // The mark that a sentence ends with inside its quote marks is the sentence's own
            while (quoted.Count > 1 && quoted[^1] is "." or "," or ";" or ":")
            {
                quoted.RemoveAt(quoted.Count - 1);
            }

            if (quoted.Count > 0 && !Enumerable.Range(0, Math.Max(0, words.Count - quoted.Count + 1)).Any(at => words.Skip(at).Take(quoted.Count).SequenceEqual(quoted)))
            {
                return Why.Quote;
            }
        }

        // The number of a clause bears out no figure: "7 times the price" is not true because the clause is clause 7
        var known = $"{both} {ground.Beside}";
        var numbered = ClauseNamed.Matches(sentence);

        if (numbered.Any(n => !Regex.IsMatch(known, $@"(?<![\d.]){Regex.Escape(n.Groups["n"].Value)}(?![\d(]|\.\d)", RegexOptions.None, TimeSpan.FromMilliseconds(PatternTime))))
        {
            return Why.Number;
        }

        var facts = ClauseNamed.Replace(sentence, m => m.Value[..(m.Groups["n"].Index - m.Index)].TrimEnd());

        // Names may also come from the heading. Numbers and dates have to stand in the words of the clause itself
        if (Figures.Unproven(facts, both, Figures.Keys(ground.Beside)) is { } unproven)
        {
            return unproven;
        }

        // A party is named in small letters too: "the supplier may now end it" about a clause that names only the Buyer. "you" and "we" are ordinary words as well
        var said = Figures.Keys(known);

        if (Figures.WordsOf(sentence).Select(w => Figures.Key(w.Word)).Any(key => key is not ("you" or "we") && ground.Names.Contains(key) && !said.Contains(key)))
        {
            return Why.Name;
        }

        return Contradicts(sentence, ground.Signals ?? []) || WrongWay(sentence, ground) ? Why.Direction : null;
    }

    /// <summary>Whether the sentence says the opposite of what code saw in the changed words.</summary>
    private static bool Contradicts(string sentence, IReadOnlyList<Signal> signals)
    {
        foreach (var signal in signals)
        {
            var isWrong = signal.Kind switch
            {
                "notOut" => StillNot.IsMatch(sentence),
                "notIn" => StillMay.IsMatch(sentence),
                "duty" when Signals.IsDuty(signal.Old) => SaysBound.IsMatch(sentence) && !SaysBefore.IsMatch(sentence),
                "duty" => SaysFree.IsMatch(sentence),
                _ => false,
            };

            if (isWrong)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The numbers that changed, hunk by hunk: what each was and what it is.</summary>
    /// <remarks>A number counts whole when any part of it changed: of "two hundred and fifty" that became "three hundred and fifty" only one word changed, and 250 became 350.</remarks>
    private static List<(HashSet<decimal> Was, HashSet<decimal> Now)> Steps(Ground ground)
    {
        var steps = new List<(HashSet<decimal>, HashSet<decimal>)>();

        if (ground.Diff is not { } diff)
        {
            return steps;
        }

        var (was, now) = (Figures.Of(ground.Old, isClause: true).Placed, Figures.Of(ground.New, isClause: true).Placed);
        var (r, a) = (0, 0);

        foreach (var hunk in diff.Hunks)
        {
            var (gone, come) = (hunk.Old.Length > 0 && r < diff.Removed.Count ? diff.Removed[r++] : default, hunk.New.Length > 0 && a < diff.Added.Count ? diff.Added[a++] : default);
            HashSet<decimal> before = [.. was.Where(p => p.Start < gone.End && p.End > gone.Start).SelectMany(p => p.Values)], after = [.. now.Where(p => p.Start < come.End && p.End > come.Start).SelectMany(p => p.Values)];

            if (before.Count + after.Count > 0)
            {
                steps.Add((before, after));
            }
        }

        return steps;
    }

    /// <summary>Whether the sentence puts the change the wrong way round, or says which way it went in a manner that code can't hold against the changed words.</summary>
    private static bool WrongWay(string sentence, Ground ground)
    {
        var (gone, come) = (ground.Gone, ground.Come);
        var (before, after) = (Figures.Values(ground.Old, isClause: true), Figures.Values(ground.New, isClause: true));
        var steps = Steps(ground);
        var isWhole = ground.Diff is null or { IsCoarse: true };
        HashSet<decimal> inGone = isWhole ? Figures.Values(gone, isClause: true) : [.. steps.SelectMany(s => s.Was)], inCome = isWhole ? Figures.Values(come, isClause: true) : [.. steps.SelectMany(s => s.Now)];
        HashSet<decimal> onlyBefore = [.. inGone.Where(n => !inCome.Contains(n))], onlyAfter = [.. inCome.Where(n => !inGone.Contains(n))];

        // What it was has to be in the old words and what it became in the new ones, as one number in place of the other.
        // Where the same two numbers also changed places the other way ("pay in 30, cure in 60" to "pay in 60, cure in 30"), nobody can tell which one the sentence means
        bool IsStep(decimal was, decimal now) =>
            before.Contains(was) && after.Contains(now) && !onlyAfter.Contains(was) && !onlyBefore.Contains(now)
            && (was == now || isWhole || (steps.Any(s => s.Was.Contains(was) && s.Now.Contains(now)) && !steps.Any(s => s.Was.Contains(now) && s.Now.Contains(was))));

        foreach (Match found in FromTo.Matches(sentence))
        {
            var (x, y) = (found.Groups["x"].Value, found.Groups["y"].Value);
            var (was, now) = (Figures.Values(x, isClause: false), Figures.Values(y, isClause: false));

            if (was.Count > 0 && now.Count > 0)
            {
                if (!was.All(w => now.Any(n => IsStep(w, n))) || !now.All(n => was.Any(w => IsStep(w, n))))
                {
                    return true;
                }

                // "drops from 30 to 90"
                var lead = sentence[..found.Index];
                var verb = lead.Length > 40 ? lead[^40..] : lead;

                if (was.Count == 1 && now.Count == 1 && IsAgainst(verb, was.Single(), now.Single()))
                {
                    return true;
                }

                continue;
            }

            // "from may to shall": the words it names went the other way
            var (wordsX, wordsY) = (Content(x), Content(y));
            var (goneWords, comeWords) = (Content(gone), Content(come));

            if (wordsX.Count > 0 && wordsY.Count > 0 && wordsX.All(comeWords.Contains) && !wordsX.Any(goneWords.Contains) && wordsY.All(goneWords.Contains) && !wordsY.Any(comeWords.Contains))
            {
                return true;
            }
        }

        // "90 days instead of 30", "90 days, up from 30 days", "90 days, where it was 30"
        foreach (Match found in NowWas.Matches(sentence))
        {
            var (now, was) = (Figures.Values(found.Groups["now"].Value, isClause: false), Figures.Values(First(found.Groups["was"].Value), isClause: false));

            if (was.Count == 0)
            {
                continue;
            }

            // The number it was has to have changed into one of the numbers that stand before these words. With no number before them, it has at least to be a number that the old words have and the new ones lost
            if (now.Count == 0 ? was.Any(w => !onlyBefore.Contains(w)) : !was.All(w => now.Any(n => IsStep(w, n) && w != n)))
            {
                return true;
            }

            var how = found.Groups["how"].Value.ToLowerInvariant();

            if (how is "up from" or "down from" && was.Count == 1 && !now.Any(n => IsStep(was.Single(), n) && (how == "up from" ? n > was.Single() : n < was.Single())))
            {
                return true;
            }
        }

        // "used to be 30 days" about a number that only the new words have, "is now 90 days" about one that only the old words have
        if (Was.Matches(sentence).SelectMany(m => Figures.Values(First(m.Groups["was"].Value), isClause: false)).Any(n => onlyAfter.Contains(n) || !before.Contains(n))
            || Now.Matches(sentence).SelectMany(m => Figures.Values(First(m.Groups["now"].Value), isClause: false)).Any(n => onlyBefore.Contains(n) || !after.Contains(n)))
        {
            return true;
        }

        // The numbers that changed, each as one in place of one other
        List<(decimal Was, decimal Now)> moves = [.. steps.Where(s => s.Was.Count > 0 && s.Now.Count > 0).Select(s => (s.Was.Min(), s.Now.Min())).Where(m => m.Item1 != m.Item2)];

        if (moves.Count > 0)
        {
            // "raised to 30" when the number fell to 30, "drops to 90" when 90 is what it was
            foreach (Match to in ToNumber.Matches(sentence))
            {
                var named = Figures.Values(to.Groups["y"].Value, isClause: false);

                if (named.Count == 1 && (onlyBefore.Contains(named.Single()) || moves.Where(m => m.Now == named.Single()).Any(m => IsAgainst(to.Groups["verb"].Value, m.Was, m.Now))))
                {
                    return true;
                }
            }

            // "The notice period is now longer", with no number: every number that changed went the other way
            var (falls, rises) = (moves.All(m => m.Now < m.Was), moves.All(m => m.Now > m.Was));
            var bare = FromTo.Replace(NowWas.Replace(sentence, " "), " ");

            if ((falls && More.IsMatch(bare) && !Less.IsMatch(bare)) || (rises && Less.IsMatch(bare) && !More.IsMatch(bare)))
            {
                return true;
            }
        }

        // "removes" about a clause that only gained words, "adds" about one that only lost some. A "not" that went adds a right, and one that came takes a right away, so those are left alone
        var (hasGone, hasCome) = (gone.Any(char.IsLetterOrDigit), come.Any(char.IsLetterOrDigit));
        var isNegation = Content(hasGone ? gone : come).All(w => Negation.IsMatch(w));

        if (!isNegation && ((hasCome && !hasGone && SaysGone.IsMatch(sentence) && !SaysCome.IsMatch(sentence)) || (hasGone && !hasCome && SaysCome.IsMatch(sentence) && !SaysGone.IsMatch(sentence))))
        {
            return true;
        }

        // "can no longer" is true of words that came only when they forbid something
        return hasCome && !hasGone && NoLonger.IsMatch(sentence) && !Negation.IsMatch(come);
    }

    /// <summary>Whether a word such as "drops" or "raised" says the opposite of what the number did.</summary>
    private static bool IsAgainst(string verb, decimal was, decimal now) => (Less.IsMatch(verb) && !More.IsMatch(verb) && was < now) || (More.IsMatch(verb) && !Less.IsMatch(verb) && was > now);

    // What a sentence says it was is the first figure after the words that say so: in "up from 30 days by 1 June" the "1 June" is another matter
    [GeneratedRegex(@"^\D*\d[\d.,]*(?:\s+(?:hundred|thousand|million|billion))?|^(?:\W*\p{L}+){1,3}", Loose, PatternTime)]
    private static partial Regex Head { get; }

    private static string First(string text) => Head.Match(text).Value;

    // "drops to 30 days", "raised to EUR 2 million"
    [GeneratedRegex(@"\b(?<verb>drops?|dropped|falls?|fell|decreas\w+|reduc\w+|shorten\w*|lower\w*|cuts?|rises?|rose|rais\w+|increas\w+|extend\w*|lengthen\w*|grows?|grew)\s+(?:\w+\s+){0,2}?to\s+(?<y>(?:[€$£¥]\s?|[A-Z]{3}\s+)?(?:\d[\d.,]*\d|\d|\p{L}+)(?:\s+(?:hundred|thousand|million|billion))?)", Loose, PatternTime)]
    private static partial Regex ToNumber { get; }

    private static readonly HashSet<string> Small = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "of", "to", "in", "on", "for", "and", "or", "by", "with", "at", "is", "are", "be", "being", "been", "it", "its", "this", "that", "as", "from", "any", "all", "each", "such", "now", "only", "just",
    };

    private static HashSet<string> Content(string text) => [.. Figures.WordsOf(text).Select(w => w.Word.ToLowerInvariant()).Where(w => !Small.Contains(w))];
}
