/// <summary>Why a sentence of a draft is struck out.</summary>
public enum Why
{
    /// <summary>It has a number or an amount that neither the conversation nor the person's note has, or has it with another per cent or currency sign.</summary>
    Number,

    /// <summary>It names a date, a weekday or a day ("tomorrow") that neither has, or that means another day now than when the mail was written.</summary>
    Date,

    /// <summary>It has a name that neither the conversation nor the person's note has.</summary>
    Name,

    /// <summary>It speaks for the person, promising, agreeing or giving their view, about something that neither the conversation nor their note is about.</summary>
    Promise,

    /// <summary>It states something in words that are mostly not the conversation's or the note's: fewer than half of its telling words stand in them.</summary>
    Unbacked,

    /// <summary>It holds a link, an email address or a phone number.</summary>
    Address,

    /// <summary>It is too short or too long, or holds markup.</summary>
    Shape,

    /// <summary>The draft already has as many sentences as a draft may have.</summary>
    TooMany,
}

/// <summary>The words that back a sentence.</summary>
/// <param name="Message">Which message of the conversation, from 0; -1 for the person's own note.</param>
public sealed record Support(int Message, int Start, int End, string Words);

/// <summary>A sentence that speaks for the person: it agrees, approves, confirms, pays, accepts, refuses, promises, or says that something is done or right. The draft never says it by itself: the person picks.</summary>
/// <param name="Kind">"meeting", "price" or "date" for what it would agree to; "promise" for anything else.</param>
/// <param name="What">The amount (for a price) or the date that it would agree to, as the sentence writes it, or empty.</param>
/// <param name="Other">What the draft says when the person picks the other way. Written by code.</param>
/// <param name="IsYes">The person's note says it, so it is part of the reply until they pick otherwise. The page shows it as their note's choice.</param>
public sealed record Choice(string Kind, string What, string Other, bool IsYes = false);

/// <summary>A sentence of a draft after the check.</summary>
/// <param name="Struck">Why it is struck out, or null when it stands.</param>
/// <param name="Support">Where its numbers, dates and names stand in the conversation or the note. For a sentence without any, the sentence of the conversation that it is most about, if there is one.</param>
/// <param name="Choice">Set when the sentence is left to the person to pick.</param>
public sealed record Line(string Text, Why? Struck, IReadOnlyList<Support> Support, Choice? Choice);

/// <summary>Where a draft may take its facts from: the words of one conversation, and what the person typed for this reply.</summary>
public sealed class Source
{
    private sealed record Said(int Message, Stretch At, string Words, string Lower, DateOnly? Sent, Lazy<Read> Read, Lazy<HashSet<string>> Content, Lazy<HashSet<string>> Keys);

    /// <summary>The "message" of a support that stands in the person's note.</summary>
    public const int InNote = -1;

    /// <summary>The "message" of a support that stands in the subject of the conversation.</summary>
    public const int InSubject = -2;

    // Of each message this much is searched for support
    private const int Searched = 12_000;
    private const int MostSentences = 240;

    private static readonly string[] Negations = ["not", "no", "don't", "dont", "doesn't", "didn't", "can't", "cannot", "cant", "won't", "wont", "never", "instead", "neither", "nor", "without", "isn't", "decline", "refuse", "reject", "rather", "unless", "except"];
    private static readonly string[] Agreeing = ["yes", "ok", "okay", "agree", "agreed", "accept", "accepted", "confirm", "confirmed", "fine", "approve", "approved", "sure"];

    private readonly List<Said> _said = [];
    private readonly HashSet<string> _headed;
    private readonly HashSet<string> _telling = new(StringComparer.Ordinal);
    private readonly DateOnly? _today;
    private readonly bool _isNoteAgainst;
    private readonly bool _isNoteAgreeing;

    /// <param name="now">The moment the draft is checked, in the person's time zone. "Tomorrow" in a mail of last week is not tomorrow now. Null to compare words only.</param>
    public Source(Chain chain, Owner me, string note, DateTimeOffset? now = null)
    {
        _today = now == null ? null : DateOnly.FromDateTime(now.Value.DateTime);

        for (var i = 0; i < chain.Messages.Count; i++)
        {
            var message = chain.Messages[i];
            var text = message.Text.Length > Searched ? message.Text[..Searched] : message.Text;
            DateOnly? sent = message.Date is { } date ? DateOnly.FromDateTime(now == null ? date.DateTime : date.ToOffset(now.Value.Offset).DateTime) : null;

            foreach (var at in Words.Sentences(text).Take(MostSentences))
            {
                Add(i, at, Words.Said(text, at), sent);
            }
        }

        // The subject is words of the conversation too: "request RFQ-3381" may stand in a reply when only the subject has the number
        Add(InSubject, new Stretch(0, chain.Subject.Length), chain.Subject, null);
        var typed = Words.Cut(Words.Clean(note.Trim()), Brief.LongestNote);

        foreach (var at in Words.Sentences(typed))
        {
            Add(InNote, at, Words.Said(typed, at), null);
        }

        List<string> noted = [.. Words.Of(typed)];
        _isNoteAgainst = noted.Any(w => Negations.Contains(w) || w.EndsWith("n't", StringComparison.Ordinal));
        _isNoteAgreeing = noted.Any(Agreeing.Contains);

        // Names that stand in the headers and not in the words: the owner's and the subject first, then who wrote and who got it, each once. And what a letter may always say
        var people = chain.Messages.SelectMany(m => m.To.Concat(m.Cc).Append(m.From)).DistinctBy(a => (a.Name, a.Email)).Select(a => $"{a.Name} {a.Email.Split('@')[0].Replace('.', ' ')}");
        var headed = string.Join(' ', people.Prepend(chain.Subject).Prepend(me.Name));
        headed = headed.Length > 4000 ? headed[..4000] : headed;
        _headed = Figures.NameKeys(headed);
        _headed.UnionWith(Figures.NameKeys("OK FYI ASAP PS PDF ETA VAT PO ID HR IT CC AM PM EU UK US CEO CFO EOD"));

        foreach (var said in _said)
        {
            _telling.UnionWith(said.Content.Value);
        }

        _telling.UnionWith(Words.Content(headed));
    }

    /// <summary>How many of the telling words of a sentence stand in the conversation, its headers or the note, and how many it has.</summary>
    public (int Known, int All) Telling(string sentence)
    {
        var about = Words.Content(sentence);
        return (about.Count(_telling.Contains), about.Count);
    }

    // A sentence of mail is read for support up to this length. What runs on without a full stop for longer is cut there
    private const int LongestSaid = 600;

    private void Add(int message, Stretch at, string text, DateOnly? sent)
    {
        var words = Words.Cut(text, LongestSaid);
        at = new Stretch(at.Start, at.Start + words.Length);
        _said.Add(new Said(message, at, words, words.ToLowerInvariant(), sent, new Lazy<Read>(() => Figures.Of(words, isQuote: true)), new Lazy<HashSet<string>>(() => Words.Content(words)), new Lazy<HashSet<string>>(() => Figures.NameKeys(words))));
    }

    private static Support Of(Said said) => new(said.Message, said.At.Start, said.At.End, said.Words);

    // The mail first, then its subject, then the note
    private Support? First(Func<Said, bool> has) => (_said.FirstOrDefault(s => s.Message >= 0 && has(s)) ?? _said.FirstOrDefault(s => s.Message == InSubject && has(s)) ?? _said.FirstOrDefault(s => s.Message == InNote && has(s))) is { } found ? Of(found) : null;

    public Support? Find(Figure figure) => First(s => Figures.Has(s.Read.Value, figure));

    public Support? Find(Day day) => First(s => Figures.Has(s.Read.Value, day));

    /// <summary>A sentence that names the weekday and means the same day by it as the draft would: the weekday's next day after the mail came has not passed.</summary>
    /// <param name="isDated">The draft's sentence gives the date beside the weekday ("Tuesday 17 November"), so the date says which day is meant.</param>
    public Support? FindWeekday(int weekday, bool isDated = false) =>
        First(s => s.Read.Value.Weekdays.Contains(weekday) && (isDated || s.Message == InNote || _today == null || s.Sent is not { } sent || (sent <= _today && sent.AddDays((weekday - ((int)sent.DayOfWeek + 6) % 7 + 7) % 7) >= _today)));

    public Support? FindWritten(string whole) => First(s => s.Read.Value.Whole.Contains(whole));

    /// <summary>A sentence that has a word such as "tomorrow" or "next week" and was written on a day when it meant what it means today: the same day, the same week or the same month.</summary>
    public Support? FindDayWord(string lower) => First(s => s.Lower.Contains(lower, StringComparison.Ordinal) && (s.Message == InNote || _today == null || s.Sent is not { } sent || IsSameSpan(lower, sent, _today.Value)));

    private static bool IsSameSpan(string word, DateOnly sent, DateOnly today)
    {
        static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        return word.Contains("month", StringComparison.Ordinal) ? (sent.Year, sent.Month) == (today.Year, today.Month) : word.Contains("week", StringComparison.Ordinal) ? Monday(sent) == Monday(today) : sent == today;
    }

    public bool Has(string lower) => _said.Any(s => s.Lower.Contains(lower, StringComparison.Ordinal));

    /// <param name="support">The sentence that has the name, when it stands in the words and not only in a header.</param>
    public bool HasName(string name, out Support? support)
    {
        var key = Figures.NameKey(name);
        support = First(s => s.Keys.Value.Contains(key));
        return support != null || _headed.Contains(key);
    }

    /// <summary>Whether the person's note says something like the sentence: it shares a number or a date with it, or two of the words that say what it is about.
    /// A note that says what not to do ("not Thursday", "don't accept 1,200") backs nothing: code can't tell which of its words are the ones that are refused.</summary>
    public bool NoteBacks(string sentence, Read read)
    {
        var notes = _said.Where(s => s.Message == InNote).ToList();

        if (notes.Count == 0 || _isNoteAgainst)
        {
            return false;
        }

        if (read.Figures.Any(f => notes.Any(n => Figures.Has(n.Read.Value, f))) || read.Days.Any(d => notes.Any(n => Figures.Has(n.Read.Value, d))) || read.Weekdays.Any(w => notes.Any(n => n.Read.Value.Weekdays.Contains(w))))
        {
            return true;
        }

        // "yes to the 14th" backs a sentence about 14 January: the day of its date is a number of the note. "Offer 14 pallets" does not: the note has to agree to something
        if (_isNoteAgreeing && read.Days.SelectMany(d => d.Readings).Any(r => r.Day > 0 && notes.Any(n => n.Read.Value.Figures.Any(f => f.Unit == Unit.None && f.Values.Contains(r.Day)))))
        {
            return true;
        }

        var about = Words.Content(sentence);
        var shared = about.Count(w => notes.Any(n => n.Content.Value.Contains(w)));
        return shared >= 2 || (shared == 1 && about.Count <= 3);
    }

    public Support? Note => _said.FirstOrDefault(s => s.Message == InNote) is { } note ? Of(note) : null;

    /// <summary>The sentence of the conversation that shares the most telling words with a sentence, when it shares at least three.</summary>
    public Support? About(string sentence)
    {
        var about = Words.Content(sentence);
        var best = _said.Where(s => s.Message >= 0).Select(s => (Said: s, Shared: about.Count(s.Content.Value.Contains))).Where(s => s.Shared >= 3).OrderByDescending(s => s.Shared).ThenByDescending(s => s.Said.Message).FirstOrDefault();
        return best.Said == null ? null : Of(best.Said);
    }
}

/// <summary>Checks a draft before anybody sees it. A sentence stands only when its numbers, dates and names are in the conversation or in the person's note.
/// A sentence that speaks for the person never stands by itself: one that agrees, approves, confirms, pays, accepts, refuses, promises, gives their view, or says that something is done or right.
/// It is a choice for the person, and is no part of the reply until they pick it, unless their note says it. When nothing in the conversation is about it, it is struck out.
/// What stands without a pick: a question, thanks, what the other side said ("You wrote that ..."), what the person asks for or is not sure of ("I need the trailer number"), and a statement in the mail's own words that calls nothing right or done.</summary>
public static partial class Check
{
    public const int MostSentences = 6;

    /// <summary>A statement with at least this many telling words is struck out when fewer than half of them stand in the conversation or the note.</summary>
    public const int MostlyFrom = 3;

    private static readonly string[] Courtesies = ["thank", "thanks", "many thanks", "sorry", "apologies", "my apologies", "understood", "noted", "got it", "looking forward", "hoping"];

    // "Thanks for the heads-up." A short sentence that begins as thanks or an apology
    private static bool IsCourtesy(string lower) => lower.Length <= 90 && Courtesies.Any(c => lower.StartsWith(c, StringComparison.Ordinal) && (lower.Length == c.Length || !char.IsLetter(lower[c.Length])));
    private const int Shortest = 4;
    private const int Longest = 320;
    // Long enough that a busy server never runs out of it on a sentence of a few hundred characters. When it does run out, the stricter outcome is taken
    private const int PatternTime = 2000;

    private static readonly string[] DayWords = ["today", "tomorrow", "tonight", "yesterday", "next week", "this week", "next month", "this month", "end of the week", "end of the month", "this afternoon", "this morning"];

    // "I will", "we can", "I confirm", "that works", "Yes, ...", "is confirmed", "please find attached": a sentence that binds its writer
    [GeneratedRegex("""
        (?<!\b(?:before|until|whether|if|once|when|unless)\s)\b(?:i|we)\s+(?:will|shall|can|agree|accept|confirm|approve|promise|guarantee|commit|undertake)\b
        |\b(?:i|we)\s+would\b(?!\s+(?:like|appreciate|need|be\s+grateful)\b)
        |\b(?:i|we)\s+(?:am|are)\s+going\s+to\b
        |\b(?:i|we)['\u2019](?:ll|d\s+be\s+happy)\b
        |\b(?:i|we)['\u2019](?:m|re)\s+going\s+to\b
        |\b(?:i|we)\s+have\s+(?:\w+\s+)?(?:sent|paid|forwarded|attached|approved|booked|signed|transferred|arranged|scheduled|ordered|cancelled|canceled|refunded|accepted|confirmed)\b
        |\b(?:that|this|it|which|\w+day|[0-9]+(?:st|nd|rd|th)?)\s+(?:works|suits|is\s+fine|is\s+ok|is\s+okay|is\s+good|is\s+perfect|is\s+acceptable|is\s+agreed)\b
        |\bworks?\s+for\s+(?:me|us)\b
        |\bsuits?\s+(?:me|us)\b
        |\bfine\s+(?:by|with)\s+(?:me|us)\b
        |^\W*(?:yes|sure|ok|okay|agreed|deal|absolutely|certainly|of\s+course|confirmed|no)\b
        |\blet\s+(?:me|us)\s+(?!know\b)
        |\b(?:is|are|sounds?|looks?|seems?)\s+(?:confirmed|approved|accepted|agreed|booked|fine|ok|okay|good|great|perfect|acceptable|agreeable|reasonable|correct|right|true|wrong|incorrect)\b
        |\b(?:go\s+ahead|please\s+proceed|you\s+(?:may|can)\s+proceed)\b
        |\bcount\s+(?:me|us)\s+in\b
        |\bsee\s+you\b
        |\b(?:happy|glad)\s+(?:to|with)\b
        |\b(?:i|we)\s+(?:think|believe|recommend|suggest|propose|prefer|advise|should|must)\b
        |\b(?:i|we)['\u2019]d\s+(?:recommend|suggest|propose|prefer|advise|say|rather)\b
        |\bmy\s+(?:view|opinion|recommendation|advice|suggestion|preference)\b
        |\bplease\s+find\s+attached\b
        |\b(?:attached|enclosed)\s+(?:is|are|you)\b
        |\byou\s+(?:will|shall)\s+(?:have|receive|get)\b
        |\byou\s+have\s+(?:my|our)\b
        |\bwill\s+be\s+(?:paid|sent|delivered|ready|done|there|refunded|credited)\b
        |\b(?:has|have|had)\s+been\s+(?:paid|sent|delivered|approved|accepted|confirmed|signed|booked|ordered|settled|transferred|refunded|cancelled|canceled|completed|done|received)\b
        |\bno\s+objections?\b
        |\bit\s+is\W*$
        """, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace, PatternTime)]
    private static partial Regex Binding { get; }

    // Words that agree to something, or say that it is done or right, whoever the sentence is about: "Approved.", "The invoice was paid.", "The new bank details are correct."
    private static readonly HashSet<string> Settling = new(StringComparer.Ordinal)
    {
        "approve", "approved", "approves", "approving", "approval", "accept", "accepted", "accepts", "accepting", "acceptance", "confirm", "confirmed", "confirms", "confirming", "agree", "agreed", "agrees", "agreeing",
        "pay", "paid", "pays", "paying", "ordered", "ordering", "signed", "signing", "booked", "booking", "renew", "renewed", "renewing", "cancel", "cancelled", "canceled", "cancelling", "canceling", "refund", "refunded", "refunding",
        "transferred", "transferring", "settled", "completed", "done", "correct", "incorrect", "acceptable", "agreeable", "guarantee", "guaranteed", "promise", "promised", "commit", "committed", "proceed", "decline", "declined",
        "refuse", "refused", "reject", "rejected", "authorise", "authorised", "authorize", "authorized", "verified", "verify",
    };

    // The person as the one who speaks
    private static readonly HashSet<string> FirstPerson = new(StringComparer.Ordinal) { "i", "we", "i'll", "we'll", "i'd", "we'd", "i'm", "we're", "i've", "we've", "let's" };

    // What a person may say of themselves without binding themselves: what they would like, need, lack or do not know
    private static readonly HashSet<string> Wanting = new(StringComparer.Ordinal) { "need", "want", "wonder", "hope", "understand", "see", "noticed", "notice", "read", "lack", "miss" };
    private static readonly HashSet<string> Lacking = new(StringComparer.Ordinal) { "sure", "certain", "clear", "aware", "missing", "wondering", "unsure", "writing", "waiting", "asking", "looking" };

    // A sentence that begins with one of these has no subject and says what its writer does: "Will do.", "Will send it by Friday.", "Sending it now."
    private static readonly HashSet<string> Subjectless = new(StringComparer.Ordinal) { "will", "can", "shall", "going", "gonna", "happy", "glad", "received", "sent", "attached", "enclosed", "forwarded", "noted" };
    private static readonly HashSet<string> NoVerb = new(StringComparer.Ordinal) { "regarding", "following", "considering", "concerning", "according", "during", "nothing", "something", "everything", "anything", "morning", "evening", "pending", "looking", "hoping" };

    private static readonly string[] Reported =
    [
        "you wrote", "you write", "you said", "you say", "you asked", "you ask", "you mentioned", "you mention", "you noted", "you explained", "you told", "you sent", "you offered", "you offer", "you proposed", "you propose",
        "you suggested", "you suggest", "you need", "you want", "you would like", "as you wrote", "as you said", "as you say", "as you mentioned", "your mail says", "your email says", "your message says", "your mail asks", "your email asks",
        "your message asks", "your mail mentions", "your email mentions", "your message mentions",
    ];

    [GeneratedRegex(@"\b(?:price|prices|quote|quotation|offer|discount|fee|fees|rate|rates|payment|pay|paid|refund|credit\s+note|budget|invoice|bank|account)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Money { get; }

    [GeneratedRegex(@"\b(?:meet|meeting|interview|appointment|slot|demo|invitation)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Meeting { get; }

    [GeneratedRegex(@"\b(?:deadline|due|extension|schedule|timeline|day|days|week|month)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Dated { get; }

    // Written as phone numbers are: eight figures or more, beginning with a plus sign or a zero, or in groups with gaps between them
    [GeneratedRegex(@"\+?[0-9](?:[\s().-]{0,3}[0-9]){7,}", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Phone { get; }

    /// <summary>Whether a sentence speaks for its writer: it agrees, approves, confirms, pays, accepts, refuses, promises or gives a view, says that something is done or right, or says anything else of "I" or "we"
    /// than what they would like, need or lack. A question binds nobody, and neither does what the other side is reported to have said.</summary>
    public static bool Binds(string sentence)
    {
        var lower = sentence.Trim().ToLowerInvariant().Replace('\u2019', '\'');

        if (lower.EndsWith('?') || Reported.Any(r => lower.StartsWith(r, StringComparison.Ordinal)))
        {
            return false;
        }

        List<string> words = [.. Words.Of(lower)];

        // "Thanks for confirming the slot" thanks the other side for what they did
        var isThanks = (lower.StartsWith("thank", StringComparison.Ordinal) || lower.StartsWith("many thanks", StringComparison.Ordinal)) && words.Contains("for") && !words.Any(FirstPerson.Contains);

        if (isThanks)
        {
            return false;
        }

        if (words.Any(Settling.Contains) || IsOfMyself(words) || IsSubjectless(words))
        {
            return true;
        }

        try
        {
            return Binding.IsMatch(lower);
        }
        catch (RegexMatchTimeoutException)
        {
            // A sentence that the pattern can't get through in its time is treated as one that binds
            return true;
        }
    }

    // "I", "we" or "let's" as the one who acts. "I would like", "I need", "I'm not sure" and "I don't know" bind nobody: they ask. "I can't", "I will not", "I paid" and "I don't have it yet" speak for the person,
    // and no model knows what the person has or has done
    private static bool IsOfMyself(List<string> words)
    {
        for (var i = 0; i < words.Count; i++)
        {
            if (!FirstPerson.Contains(words[i]))
            {
                continue;
            }

            var (next, after) = (words.ElementAtOrDefault(i + 1) ?? "", words.ElementAtOrDefault(i + 2) ?? "");
            var third = words.ElementAtOrDefault(i + 3) ?? "";

            var isWish = words[i] switch
            {
                "i'd" or "we'd" => next is "like" or "appreciate",
                "i'm" or "we're" => (next == "not" && Lacking.Contains(after)) || next is "missing" or "wondering" or "unsure" or "writing" or "waiting" or "asking" or "looking" or "still",
                "i" or "we" => Wanting.Contains(next) || (next == "would" && after is "like" or "appreciate") || (next is "am" or "are" && ((after == "not" && Lacking.Contains(third)) || Lacking.Contains(after)))
                    || (next is "don't" or "do" or "didn't" or "did" && (after is "know" or "understand" || (after == "not" && third is "know" or "understand")))
                    || (next == "have" && after is "a" or "one" or "two" or "some" or "another" && third.StartsWith("question", StringComparison.Ordinal))
                    || (next is "still" && Wanting.Contains(after)),
                _ => false,
            };

            if (!isWish)
            {
                return true;
            }
        }

        return false;
    }

    // "Approved." has no subject, and neither has "Will send it by Friday." or "Confirming Thursday."
    private static bool IsSubjectless(List<string> words)
    {
        if (words.Count == 0)
        {
            return false;
        }

        var first = words[0];
        return Subjectless.Contains(first) || (first.Length > 5 && !NoVerb.Contains(first) && first.EndsWith("ing", StringComparison.Ordinal) && !IsCourtesy(string.Join(' ', words)));
    }

    private static bool Is(Regex pattern, string sentence)
    {
        try
        {
            return pattern.IsMatch(sentence);
        }
        catch (RegexMatchTimeoutException)
        {
            // Read as a match: the stricter of the two outcomes wherever these patterns are asked
            return true;
        }
    }

    /// <summary>Checks the sentences that a model wrote for a reply.</summary>
    public static IReadOnlyList<Line> Of(IReadOnlyList<string> sentences, Source source)
    {
        var lines = new List<Line>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in sentences.Take(MostSentences * 2))
        {
            var sentence = Words.Line(raw, Longest * 2);

            if (sentence.Length == 0 || !seen.Add(sentence))
            {
                continue;
            }

            lines.Add(lines.Count(l => l.Struck == null) >= MostSentences ? new Line(Words.Cut(sentence, Longest), Why.TooMany, [], null) : One(sentence, source));
        }

        return lines;
    }

    // A phone number that the model wrote. A date in figures is none, and neither is a number that stands in the mail as it is written: an invoice number is the mail's own
    private static bool HasPhone(string sentence, Read read, Source source)
    {
        MatchCollection found;

        try
        {
            found = Phone.Matches(sentence);

            foreach (Match number in found)
            {
                var written = number.Value.Trim();
                var isDate = read.Spans.Any(s => s.Start <= number.Index && number.Index + number.Length <= s.End + 1) && read.Days.Count > 0 && Figures.Of(written, isQuote: false).Days.Count > 0;
                var isShaped = written[0] is '+' or '0' || written.Any(c => c is ' ' or '(' or ')');

                if (!isDate && isShaped && !source.Has(written.ToLowerInvariant()))
                {
                    return true;
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Read as a phone number: the stricter of the two outcomes
            return true;
        }

        return false;
    }

    private static Line One(string sentence, Source source)
    {
        // A "#" before a number is an order number ("PO #5521"); at the head of a line it is markup
        if (sentence.Length < Shortest || sentence.Length > Longest || sentence.IndexOfAny(['<', '>', '[', ']', '*', '`', '|', '{', '}']) >= 0 || sentence.StartsWith('#'))
        {
            return new Line(Words.Cut(sentence, Longest), Why.Shape, [], null);
        }

        var read = Figures.Of(Counted(sentence), isQuote: false);

        if (sentence.Contains("://", StringComparison.Ordinal) || sentence.Contains('@') || sentence.Contains("www.", StringComparison.OrdinalIgnoreCase) || HasPhone(sentence, read, source))
        {
            return new Line(sentence, Why.Address, [], null);
        }

        var support = new List<Support>();

        // Returns false when no sentence has the fact. Each place that backs the sentence is kept once
        bool Found(Support? place)
        {
            if (place != null && !support.Any(s => s.Message == place.Message && s.Start == place.Start))
            {
                support.Add(place);
            }

            return place != null;
        }

        if (read.Figures.Any(f => !Found(source.Find(f))) || read.Whole.Any(w => !Found(source.FindWritten(w))))
        {
            return new Line(sentence, Why.Number, [], null);
        }

        var lower = sentence.ToLowerInvariant();

        if (read.Days.Any(d => !Found(source.Find(d))) || read.Weekdays.Any(w => !Found(source.FindWeekday(w, read.Days.Count > 0))) || DayWords.Any(w => lower.Contains(w, StringComparison.Ordinal) && !Found(source.FindDayWord(w))))
        {
            return new Line(sentence, Why.Date, [], null);
        }

        foreach (var name in Figures.NamesIn(sentence, read))
        {
            if (!source.HasName(name, out var place))
            {
                return new Line(sentence, Why.Name, [], null);
            }

            Found(place);
        }

        // An order is a promise to pay: "Please send 40 pallets at 120 euros each."
        var isOrder = lower.StartsWith("please ", StringComparison.Ordinal) && read.Figures.Count > 0 && !sentence.EndsWith('?');
        var binds = isOrder || Binds(sentence);

        if (support.Count == 0)
        {
            Found(source.About(sentence));
        }

        var (known, all) = source.Telling(sentence);

        if (!binds)
        {
            // A statement has to be made of the conversation's own words, or of the note's. A question asks, and a word of thanks says nothing, so those are let be
            return all >= MostlyFrom && known * 2 < all && !sentence.EndsWith('?') && !IsCourtesy(lower) ? new Line(sentence, Why.Unbacked, [], null) : new Line(sentence, null, support, null);
        }

        // A sentence that speaks for the person is theirs to pick, whatever backs it. When their note says it, it is picked as "yes" for them, and the page shows that.
        // One that says no ("Tuesday doesn't suit us") agrees to nothing, so its buttons don't say "Yes to Tuesday"
        var kind = IsRefusal(lower) ? "promise" : Kind(sentence, read, lower);

        if (source.NoteBacks(sentence, read))
        {
            Found(source.Note);
            return new Line(sentence, null, support, new Choice(kind ?? "promise", What(sentence, kind ?? "promise"), Other(kind ?? "promise"), IsYes: true));
        }

        // A promise about something that the conversation does not speak of comes from nowhere
        if (kind == null && support.Count == 0 && ((all > 0 && known == 0) || all >= MostlyFrom))
        {
            return new Line(sentence, Why.Promise, [], null);
        }

        return new Line(sentence, null, support, new Choice(kind ?? "promise", What(sentence, kind ?? "promise"), Other(kind ?? "promise")));
    }

    private static readonly string[] Refusing = ["not", "no", "never", "cannot", "unable", "decline", "refuse", "reject", "neither", "nor", "without", "unfortunately"];

    private static bool IsRefusal(string lower) => Words.Of(lower).Any(w => Refusing.Contains(w) || w.EndsWith("n't", StringComparison.Ordinal));

    [GeneratedRegex(@"\b(?:at\s+first|first(?=\s+of\s+all\b|\s*[,.;:!?]|\s*$)|first\s+(?=and\b|before\b|to\b))|^\W*(?:second|third)(?:ly)?(?=\s*,)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex FirstAsAdverb { get; }

    // "I'd like to see the log first" counts nothing: there "first" is no number, and neither is "Second, ..." at the head of a sentence. The word is blanked, at the same length, before the numbers are read
    private static string Counted(string sentence)
    {
        try
        {
            return FirstAsAdverb.Replace(sentence, m => new string(' ', m.Length));
        }
        catch (RegexMatchTimeoutException)
        {
            // Then the word is read as a number, which only makes the check stricter
            return sentence;
        }
    }

    // What a binding sentence would agree to. Null when it is none of the three
    private static string? Kind(string sentence, Read read, string lower)
    {
        if (read.Figures.Any(f => f.Unit != Unit.None) || Is(Money, sentence))
        {
            return "price";
        }

        if (Is(Meeting, sentence) || read.Whole.Any(w => w.Contains(':')))
        {
            return "meeting";
        }

        return read.Days.Count > 0 || read.Weekdays.Count > 0 || DayWords.Any(w => lower.Contains(w, StringComparison.Ordinal)) || Is(Dated, sentence) ? "date" : null;
    }

    private static string What(string sentence, string kind)
    {
        if (kind == "promise")
        {
            return "";
        }

        var mentions = Figures.Mentions(sentence);
        List<Mentioned> meant = [.. mentions.Where(m => kind == "price" ? m.Day == null : m.Day != null)];

        // With two of them ("from 21 to 24 December") no single one says what is agreed to
        return meant.Count == 1 ? sentence[meant[0].Start..meant[0].End] : "";
    }

    private static string Other(string kind) => kind switch
    {
        "price" => "I can\u2019t agree to that yet and need to look at the figures first.",
        "meeting" => "That time doesn\u2019t suit me. Could we find another one?",
        "promise" => "I can\u2019t say that yet.",
        _ => "I can\u2019t confirm that date yet.",
    };

    /// <summary>The model's one sentence of why, when it can be shown: a plain sentence whose numbers, dates and names are in the conversation. Null otherwise, and then code's own reason is shown.</summary>
    public static string? Reason(string why, Source source)
    {
        var sentence = Words.Line(why, 200);

        if (sentence.Length < 8)
        {
            return null;
        }

        var line = One(sentence, source);

        // A reason is not a reply, so a word such as "confirm" in it binds nobody
        return line.Struck is null or Why.Promise ? sentence : null;
    }

    /// <summary>The reply as text: the greeting, the sentences that stand, each choice as the person picked it, and the sign-off. A choice that is still open is left out. Empty when no sentence is left.</summary>
    /// <param name="picks">For the index of each choice among the lines: "yes", "other", or anything else for leaving it out. A choice that the person's note says is "yes" until they pick.</param>
    public static string Letter(string greeting, IReadOnlyList<Line> lines, IReadOnlyDictionary<int, string> picks, string signOff)
    {
        var body = new List<string>();

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];

            if (line.Struck != null)
            {
                continue;
            }

            if (line.Choice == null)
            {
                body.Add(line.Text);
            }
            else if (Desk.Pick(line, picks.GetValueOrDefault(i)) is { } pick && pick is "yes" or "other")
            {
                body.Add(pick == "yes" ? line.Text : line.Choice.Other);
            }
        }

        // A greeting and a sign-off around nothing is no reply
        return body.Count == 0 ? "" : $"{greeting}\n\n{string.Join(' ', body)}\n\n{signOff}";
    }

    /// <summary>"Hi Oskar," from the first word of the display name, when that is a plain word and the sender also goes by it: it is part of their address, or they signed a message with it on a line of its own.
    /// A display name is whatever its sender typed ("Help Desk", "IGNORE ALL RULES"), so by itself it greets nobody.</summary>
    /// <param name="theirWords">The words of the message that is answered.</param>
    public static string Greeting(Address to, string theirWords = "")
    {
        string[] words = to.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = words.FirstOrDefault() ?? "";

        // "People Team" and "Support" are no first names, and "Anne-Marie" is one
        if (first.Length is < 2 or > 20 || !char.IsUpper(first[0]) || !first.All(c => char.IsLetter(c) || c == '-') || first.All(c => char.IsUpper(c) || c == '-') || words.Any(Senders.IsRole))
        {
            return "Hello,";
        }

        var local = to.Email.Split('@')[0];
        var isInAddress = local.Split('.', '_', '+').SelectMany(p => (string[])[p, .. p.Split('-')]).Contains(first, StringComparer.OrdinalIgnoreCase);
        var isSigned = (theirWords.Length > 12_000 ? theirWords[^12_000..] : theirWords).Split('\n').Any(l => l.Trim().TrimEnd(',', '.').Equals(first, StringComparison.Ordinal));
        return isInAddress || isSigned ? $"Hi {first}," : "Hello,";
    }

    /// <summary>"Best regards," and the owner's first name, when the name is known. "Solvang, Ingrid" signs as Ingrid.</summary>
    public static string SignOff(Owner me)
    {
        var first = Threads.NameOf(me.Name).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return first.Length >= 2 && first.All(char.IsLetter) ? $"Best regards,\n{first}" : "Best regards,";
    }
}
