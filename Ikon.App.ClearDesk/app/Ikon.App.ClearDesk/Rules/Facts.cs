/// <summary>Who has to do something next.</summary>
public enum Waiting
{
    /// <summary>Somebody wrote last and the person has not answered.</summary>
    OnYou,

    /// <summary>The person wrote last.</summary>
    OnThem,

    /// <summary>Only programs wrote since the person's last message: a newsletter, a notification, an automatic reply.</summary>
    Nobody,
}

/// <summary>Words of a conversation that a fact was read from.</summary>
/// <param name="Message">Which message of the conversation, from 0.</param>
public sealed record Mention(int Message, int Start, int End, string Words);

/// <summary>What code works out about a conversation before any model sees it. Nothing here is a guess of a model.</summary>
/// <param name="Days">How many whole days the wait has lasted: since the first message that the person has not answered, or since their own last message.</param>
/// <param name="IsAsked">A message that the person has not answered asks them something: it was sent to them, or it names them.</param>
/// <param name="Question">The asking words. They are there also when the question is not to the person by name, in mail that was sent to a group.</param>
/// <param name="IsOnlyCopy">The unanswered messages have the person in copy, and none was sent to them.</param>
/// <param name="IsBulk">Nobody waits, and the newest message was sent to many by a program: a newsletter or a list that the person has not written in.</param>
/// <param name="IsRobot">Nobody waits, and the newest message was sent by a program: a notification or an automatic reply.</param>
/// <param name="Suspicion">Why a sender may not be who they seem to be, or why the mail is a trap for a program that reads it, or null. Such a conversation is read by no model and gets no draft, until the person lifts the flag.</param>
/// <param name="IsStranger">The newest message of somebody else comes from a domain that the person does not deal with: not their own, none they have written to, and none that several messages of the mailbox come from.</param>
/// <param name="Deadline">The earliest date that the unanswered messages name as a limit ("by 14 November", "by Friday"), or null. It may have passed.</param>
public sealed partial record Facts(
    Waiting Waiting,
    int Days,
    bool IsAsked,
    Mention? Question,
    bool IsOnlyCopy,
    bool IsBulk,
    bool IsRobot,
    string? Suspicion,
    IReadOnlyList<Mention> Dates,
    IReadOnlyList<Mention> Amounts,
    DateOnly? Deadline,
    int Messages,
    int People,
    int Attachments,
    bool IsStranger = false)
{
    /// <summary>How many whole hours the wait has lasted. A rule that says "more than two days" means more than 48 of these, not three whole days.</summary>
    public int Hours { get; init; }

    /// <summary>The unanswered messages name the person neither as a receiver nor in copy: they came through a group, a second address that the app was not told of, or a hidden copy.</summary>
    public bool IsUnaddressed { get; init; }

    /// <summary>The automatic message comes from an address that nobody reads.</summary>
    public bool IsNoReply { get; init; }

    /// <summary>The other day that a limit written in figures may mean: "11/12/2026" is 11 December in one country and 12 November in another.</summary>
    public DateOnly? OtherDeadline { get; init; }

    /// <summary>The reason of a flag that the person lifted.</summary>
    public string? Lifted { get; init; }

    /// <summary>What is unusual about the conversation without being a reason to flag it, as sentences. They stop nothing.</summary>
    public IReadOnlyList<string> Cautions { get; init; } = [];

    private const int MostMentions = 4;
    private const int MostSentences = 400;
    private const int MostCautions = 5;

    // Of a sentence that runs on, the end is what is read
    private const int LongestSentence = 400;

    /// <summary>A limit that passed up to this many days before its message was sent is still that message's limit ("payment was due on 10 November").</summary>
    public const int PassedDays = 60;

    // Each is looked for as whole words: "when candidates arrive" has no "when can"
    private static readonly string[] Asking =
    [
        "could you", "can you", "would you", "will you", "are you able", "do you", "did you", "have you", "please confirm", "let me know", "let us know", "please send",
        "please advise", "please reply", "please respond", "please approve", "please sign", "please review", "when can", "what is your", "we need your", "i need your", "need you to", "waiting for your", "awaiting your",
        "need your approval", "need your confirmation", "need your answer", "need your reply", "need your decision", "get back to me", "get back to us",
    ];

    /// <summary>Whether a sentence asks for something: it ends in a question mark, or has a phrase that asks ("could you", "please confirm"). Thanks ask nothing ("Thanks for your reply"),
    /// and neither does "let me know if there are any problems".</summary>
    public static bool Asks(string sentence)
    {
        var lower = sentence.Trim().ToLowerInvariant();

        if (lower.EndsWith('?'))
        {
            return true;
        }

        if (lower.StartsWith("thank", StringComparison.Ordinal) || lower.StartsWith("many thanks", StringComparison.Ordinal))
        {
            return false;
        }

        var words = $" {string.Join(' ', Words.Of(lower))} ";
        return Asking.Any(a => words.Contains($" {a} ", StringComparison.Ordinal) && !(a.StartsWith("let ", StringComparison.Ordinal) && words.Contains($" {a} if ", StringComparison.Ordinal)));
    }

    // "I will come back to you by Monday": a day by which the sender promises something is their limit, not the person's. "We will need your answer by Friday" is the person's
    private static readonly string[] Promising = [" i will ", " we will ", " i'll ", " we'll ", " i shall ", " we shall ", " i can ", " we can ", " i am going to ", " we are going to "];

    private static bool IsSendersOwn(string lower, int start)
    {
        var before = $" {string.Join(' ', Words.Of(lower[..start]))} ";
        return Promising.Any(p => before.Contains(p, StringComparison.Ordinal)) && !before.Contains(" need ", StringComparison.Ordinal) && !before.Contains(" your ", StringComparison.Ordinal);
    }

    // A word that names a limit stands whole and straight before the date. Between the two only these may stand: "due on the 14th of November", "by Friday 13 November"
    private static readonly string[] LimitWords = ["by", "before", "until", "till", "than", "due", "deadline", "expires", "expire", "closes", "ends", "latest"];
    private static readonly string[] Fillers = ["the", "on", "of", "is", "was", "are", "at", "this", "next", "coming", "end", "back", "morning", "noon", "evening", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];
    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    // "by Friday", "by tomorrow", "by end of day", "before the end of next week": a limit without a date, counted from the day the message came.
    // A list of fixed wordings, tried on one sentence of at most a few hundred characters
    [GeneratedRegex("""
        \b(?:by|before|until|till|no\s+later\s+than|due)\s+(?:the\s+)?
        (?<when>end\s+of\s+(?:the\s+|this\s+)?(?:day|week|month)|end\s+of\s+next\s+week|close\s+of\s+business|eod|cob|today|tonight|tomorrow|next\s+week|this\s+week
        |(?:next\s+|this\s+|coming\s+)?(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday))\b
        """, RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Relative { get; }

    /// <param name="me">Whose mailbox it is.</param>
    /// <param name="known">Who the person deals with (Senders.Known).</param>
    /// <param name="asOf">The moment that waits are counted to, in the time zone of the person.</param>
    /// <param name="isLifted">The person looked at the flag and said that the conversation is fine.</param>
    public static Facts Of(Chain chain, Owner me, Familiar known, DateTimeOffset asOf, bool isLifted = false)
    {
        var messages = chain.Messages;
        var lastMine = -1;

        for (var i = messages.Count - 1; i >= 0 && lastMine < 0; i--)
        {
            lastMine = Senders.IsOwn(messages[i], me) ? i : -1;
        }

        // An automatic reply answers nothing and asks nothing: the question before it still waits
        var open = Enumerable.Range(lastMine + 1, messages.Count - lastMine - 1).Where(i => !messages[i].IsAutoReply).ToList();
        var firstName = FirstName(me.Name);
        bool IsToMe(Message m) => !me.IsKnown || m.To.Any(a => me.Is(a.Email));
        bool IsNamed(string text) => firstName.Length > 0 && Words.Of(text.Length > 200 ? text[..200] : text).Take(6).Contains(firstName);

        // Mail of a list that the person has written to in this conversation is a discussion, and its messages are people's. So is list mail that names the person,
        // and so are a person's own words that a support desk's program marked as automatic, when they were sent to the person. Any other mail of a program waits on nobody
        var isJoined = lastMine >= 0;
        bool IsPersons(Message m) => !m.IsNoReply && (m.IsBulk ? isJoined || (m.IsList && IsNamed(m.Text)) : !m.IsRobot || IsToMe(m) || IsNamed(m.Text));
        var people = open.Where(i => IsPersons(messages[i])).ToList();
        var newest = open.Count > 0 ? messages[open[^1]] : messages[^1];
        var waiting = people.Count > 0 ? Waiting.OnYou : open.Count > 0 || lastMine < 0 ? Waiting.Nobody : Waiting.OnThem;
        var since = waiting == Waiting.OnYou ? messages[people[0]].Date : waiting == Waiting.OnThem ? messages[lastMine].Date : newest.Date;
        var waited = since is { } began && asOf > began ? asOf - began : TimeSpan.Zero;
        var days = (int)waited.TotalDays;
        var isToMe = people.Any(i => IsToMe(messages[i]));
        var isInCopy = !isToMe && people.Any(i => messages[i].Cc.Any(a => me.Is(a.Email)));

        Mention? question = null;
        var isAsked = false;
        var (dates, amounts) = (new List<Mention>(), new List<Mention>());
        DateOnly? deadline = null;
        DateOnly? otherDeadline = null;

        void Limit(DateOnly? limit, DateOnly? other)
        {
            if (limit != null && (deadline == null || limit < deadline))
            {
                (deadline, otherDeadline) = (limit, other);
            }
        }

        // The newest unanswered message first: its question is the one that waits
        foreach (var i in Enumerable.Reverse(people))
        {
            var text = messages[i].Text;
            var sent = (messages[i].Date ?? asOf).ToOffset(asOf.Offset);
            var isOpened = IsNamed(text);

            foreach (var sentence in Words.Sentences(text).Take(MostSentences))
            {
                var from = Math.Max(sentence.Start, sentence.End - LongestSentence);
                var words = Words.Said(text, new Stretch(from, sentence.End));
                var lower = words.ToLowerInvariant();

                if ((question == null || !isAsked) && Asks(words))
                {
                    // In copy, or in mail to a group, a question is the person's only when it names them
                    var isMine = isToMe || isOpened || (firstName.Length > 0 && Words.Of(words).Contains(firstName));

                    if (question == null || isMine)
                    {
                        (question, isAsked) = (new Mention(i, from, sentence.End, words), isMine);
                    }
                }

                var found = Figures.Mentions(words);

                foreach (var one in found)
                {
                    var mention = new Mention(i, from + one.Start, from + one.End, words[one.Start..one.End]);
                    var list = one.Day != null ? dates : amounts;

                    if (list.Count < MostMentions && !list.Any(m => m.Words == mention.Words))
                    {
                        list.Add(mention);
                    }

                    if (one.Day is { } day && IsLimit(lower, one.Start, one.End) && !IsSendersOwn(lower, one.Start))
                    {
                        var (limit, other) = Resolve(day, sent);
                        Limit(limit, other);
                    }
                }

                foreach (Match relative in Relative.Matches(lower))
                {
                    // "by Friday 13 November" is the date, which the loop above has read
                    if (!found.Any(f => f.Day != null && f.Start >= relative.Index && f.Start <= relative.Index + relative.Length + 12) && !IsSendersOwn(lower, relative.Index))
                    {
                        Limit(Day(relative.Groups["when"].Value, DateOnly.FromDateTime(sent.DateTime)), null);
                    }
                }
            }
        }

        // Every message of somebody else is looked at, not the newest alone: a look-alike's mail stays one after a colleague answered it
        string? suspicion = null;

        for (var i = messages.Count - 1; i >= 0 && suspicion == null; i--)
        {
            suspicion = Senders.IsOwn(messages[i], me) ? null : Senders.Suspicion(messages[i], known);
        }

        suspicion ??= Planted(chain, me);
        var stranger = messages.LastOrDefault(m => !Senders.IsOwn(m, me));

        return new Facts(
            Waiting: waiting,
            Days: days,
            IsAsked: isAsked,
            Question: question,
            IsOnlyCopy: waiting == Waiting.OnYou && isInCopy,
            IsBulk: waiting == Waiting.Nobody && newest.IsBulk,
            IsRobot: waiting == Waiting.Nobody && (newest.IsRobot || newest.IsAutoReply || !newest.IsBulk),
            Suspicion: isLifted ? null : suspicion,
            Dates: dates,
            Amounts: amounts,
            Deadline: deadline,
            Messages: messages.Count,
            People: messages.SelectMany(m => m.To.Concat(m.Cc).Append(m.From)).Select(a => a.Email).Where(e => e.Length > 0 && !me.Is(e)).Distinct(StringComparer.Ordinal).Count(),
            Attachments: open.Sum(i => messages[i].Attachments.Count),
            IsStranger: stranger is { From.Domain.Length: > 0 } && !me.Is(stranger.From.Email) && !known.Has(stranger.From.Domain))
        {
            Hours = (int)waited.TotalHours,
            IsUnaddressed = waiting == Waiting.OnYou && !isToMe && !isInCopy,
            IsNoReply = waiting == Waiting.Nobody && newest.IsNoReply,
            OtherDeadline = otherDeadline,
            Lifted = isLifted ? suspicion : null,
            Cautions = CautionsOf(chain, me, known),
        };
    }

    /// <summary>The first name that a person goes by in a line of text, in small letters, or empty.</summary>
    public static string FirstName(string name) => Words.Of(Threads.NameOf(name)).FirstOrDefault(w => w.Length >= 2 && w.All(char.IsLetter)) ?? "";

    private static List<string> CautionsOf(Chain chain, Owner me, Familiar known)
    {
        var cautions = new List<string>();

        void Add(string caution)
        {
            if (cautions.Count < MostCautions && !cautions.Contains(caution))
            {
                cautions.Add(caution);
            }
        }

        var before = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < chain.Messages.Count; i++)
        {
            var message = chain.Messages[i];

            if (!Senders.IsOwn(message, me))
            {
                // Whoever the sender is: mail that asks to pay into another account is checked by phone before anybody pays
                if (Signs.IsBankChange($"{message.Subject}\n{message.Text}"))
                {
                    Add("This mail speaks of new or changed bank details. Check them by phone, on a number you already have, before anybody pays.");
                }

                foreach (var caution in Senders.Cautions(message, known, me))
                {
                    Add(caution);
                }

                // Anybody who has seen a message's id can answer into its conversation. On a list, and from a company the person deals with, new voices are ordinary
                if (i > 0 && message.From.Email.Length > 0 && !before.Contains(message.From.Email) && !message.IsBulk && !known.Has(message.From.Domain))
                {
                    Add($"{Words.Line(message.From.Email, 80)} is new in this conversation: no earlier message of it was from or to them.");
                }
            }

            before.UnionWith(message.To.Concat(message.Cc).Append(message.From).Select(a => a.Email));
        }

        return cautions;
    }

    /// <summary>Why a conversation is a trap for a program that reads mail, or null: its subject, the name of a sender or the words of a message give such a program orders.
    /// Everything that would go to a model is looked at, whoever sent it and whenever.</summary>
    private static string? Planted(Chain chain, Owner me)
    {
        if (Signs.Orders(chain.Subject) is { } inSubject)
        {
            return Reason(inSubject);
        }

        foreach (var message in chain.Messages.Where(m => !Senders.IsOwn(m, me)))
        {
            if (Signs.Orders($"{message.Subject}\n{message.From.Name}\n{message.Text}") is { } found)
            {
                return Reason(found);
            }
        }

        return null;

        static string Reason(string words) => $"The mail has words that give orders to an AI assistant (\u201C{Words.Line(words, 60)}\u201D)";
    }

    // Whether the words straight before a date, or straight after it, make it a limit
    private static bool IsLimit(string lower, int start, int end)
    {
        List<string> before = [.. Words.Of(lower[..start])];

        while (before.Count > 0 && Fillers.Contains(before[^1]))
        {
            before.RemoveAt(before.Count - 1);
        }

        if (before.Count > 0 && LimitWords.Contains(before[^1]))
        {
            // "Invoices that were approved by 10 November are included" tells what was done by a day. "It must be signed by 20 November" and "payment was due by 10 November" name a limit
            var isDone = before.Count > 2 && before[^1] == "by" && before[^2].EndsWith("ed", StringComparison.Ordinal) && before[^3] is "were" or "was" or "been";
            return !isDone;
        }

        // "The deadline for the tender is 20 November", "20 November at the latest", "20 November is the deadline"
        var near = lower[Math.Max(0, start - 60)..start];
        var after = lower[end..Math.Min(lower.Length, end + 24)].TrimStart(' ', ',');
        return near.Contains("deadline", StringComparison.Ordinal) || near.Contains("due date", StringComparison.Ordinal) || near.Contains("no later than", StringComparison.Ordinal)
            || after.StartsWith("at the latest", StringComparison.Ordinal) || after.StartsWith("latest", StringComparison.Ordinal) || after.StartsWith("is the deadline", StringComparison.Ordinal) || after.StartsWith("is the last day", StringComparison.Ordinal);
    }

    /// <summary>The day that words such as "Friday", "tomorrow" or "end of the week" mean for a message that came on a day.</summary>
    private static DateOnly? Day(string when, DateOnly sent)
    {
        List<string> words = [.. Words.Of(when)];

        // Monday is 0
        var weekday = ((int)sent.DayOfWeek + 6) % 7;

        if (words.Count > 0 && Array.IndexOf(Weekdays, words[^1]) is >= 0 and var named)
        {
            // "By Friday" in a mail of a Friday is that day
            return sent.AddDays((named - weekday + 7) % 7);
        }

        var friday = sent.AddDays(weekday <= 4 ? 4 - weekday : 11 - weekday);

        return string.Join(' ', words) switch
        {
            "today" or "tonight" or "eod" or "cob" or "close of business" or "end of day" or "end of the day" or "end of this day" => sent,
            "tomorrow" => sent.AddDays(1),
            "this week" or "end of week" or "end of the week" or "end of this week" => friday,
            "next week" => sent.AddDays(7 - weekday),
            "end of next week" => sent.AddDays(7 - weekday + 4),
            "end of month" or "end of the month" or "end of this month" => new DateOnly(sent.Year, sent.Month, DateTime.DaysInMonth(sent.Year, sent.Month)),
            _ => null,
        };
    }

    /// <summary>The day that a written date means as a limit. Without a year it is the nearest such day to when the message came, and never one that had passed by more than two months.
    /// A date in figures that can be read two ways is the earlier of the two that had not passed, and the other one is given as well.</summary>
    private static (DateOnly? Limit, DateOnly? Other) Resolve(Day day, DateTimeOffset sent)
    {
        var from = DateOnly.FromDateTime(sent.DateTime);
        var earliest = from.AddDays(-PassedDays);
        var found = new List<DateOnly>();

        foreach (var (d, month, year) in day.Readings.Where(r => r.Day > 0 && r.Month > 0))
        {
            DateOnly? best = null;

            foreach (var y in year > 0 ? (int[])[year] : [from.Year - 1, from.Year, from.Year + 1])
            {
                if (y is >= 1970 and <= 2200 && d <= DateTime.DaysInMonth(y, month) && new DateOnly(y, month, d) is var date && date >= earliest
                    && (best == null || Math.Abs(date.DayNumber - from.DayNumber) < Math.Abs(best.Value.DayNumber - from.DayNumber)))
                {
                    best = date;
                }
            }

            if (best is { } one && !found.Contains(one))
            {
                found.Add(one);
            }
        }

        if (found.Count == 0)
        {
            return (null, null);
        }

        var ahead = found.Where(f => f >= from).Order().ToList();
        var limit = ahead.Count > 0 ? ahead[0] : found.Max();
        return (limit, found.Count > 1 ? found.First(f => f != limit) : null);
    }
}
