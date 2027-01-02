/// <summary>The messages of one conversation, oldest first.</summary>
/// <param name="Subject">The subject of its first message, without "Re:" and the like.</param>
public sealed record Chain(string Subject, IReadOnlyList<Message> Messages);

/// <summary>What a sender wrote in a message.</summary>
/// <param name="IsTrimmed">Earlier mail that was quoted under the words was left out.</param>
public sealed record Own(string Text, bool IsTrimmed);

/// <summary>Takes out of a message what its sender did not write in it: earlier messages quoted under it, and the signature. Mail that the sender forwards is kept, under a line that says so.</summary>
public static class Quoted
{
    /// <summary>The line that stands above forwarded mail in a message's text.</summary>
    public const string ForwardedMark = "Forwarded:";

    private static readonly string[] Wrote = ["wrote:", "writes:", "schrieb:", "a \u00E9crit :", "a \u00E9crit:", "kirjoitti:", "skrev:", "escribi\u00F3:"];
    private static readonly string[] Originals = ["-----Original Message-----", "-----Urspr\u00FCngliche Nachricht-----", "----- Original Message -----", "-------- Original Message --------"];
    private static readonly string[] Forwards = ["forwarded message", "begin forwarded message", "weitergeleitete nachricht"];

    // No line of a message is tested as a mark when it is longer than this
    private const int LongestMark = 300;

    // Of forwarded mail this much is kept
    private const int LongestForward = 6000;

    private static bool EndsWrote(string line) => line.Length < LongestMark && Wrote.Any(w => line.EndsWith(w, StringComparison.OrdinalIgnoreCase));

    private static bool IsQuote(string line) => line.TrimStart().StartsWith('>');

    private static bool IsForwardMark(string trimmed) => trimmed.Length < LongestMark && Forwards.Any(f => trimmed.Trim('-', ' ', ':', '*', '_').StartsWith(f, StringComparison.OrdinalIgnoreCase));

    /// <summary>The words that are the sender's own. One pass over the lines.</summary>
    /// <param name="isForward">The subject says that the message forwards another one. Then the mail under the sender's words is what the message is about, and it is kept.</param>
    public static Own Strip(string text, bool isForward = false)
    {
        var lines = text.Split('\n');

        var own = new StringBuilder();
        var (blank, isTrimmed, cut) = (0, false, -1);

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            var trimmed = line.TrimStart();

            if (IsQuote(line))
            {
                isTrimmed = true;
                continue;
            }

            if (trimmed.StartsWith("Sent from my ", StringComparison.Ordinal) || trimmed.StartsWith("Get Outlook for ", StringComparison.Ordinal))
            {
                continue;
            }

            if (IsSignature(lines, i))
            {
                break;
            }

            // Two dashes that begin no signature are a line that somebody drew
            if (line == "--")
            {
                continue;
            }

            // What follows an "original message" mark, a "forwarded message" mark or the header block of a mail program is an earlier message
            if (Originals.Any(o => trimmed.StartsWith(o, StringComparison.OrdinalIgnoreCase)) || IsForwardMark(trimmed) || IsHeaderBlock(lines, i) || (IsRule(trimmed) && Next(lines, i) is var next && next >= 0 && IsHeaderBlock(lines, next)))
            {
                cut = i;
                break;
            }

            // "On 9 Nov, Jonas wrote:" by its shape, and any short "... wrote:" that a quoted line follows
            var isAttribution = EndsWrote(trimmed) && (trimmed.StartsWith("On ", StringComparison.Ordinal) || trimmed.Contains('@') || trimmed.Any(char.IsDigit) || trimmed.StartsWith("Am ", StringComparison.Ordinal) || trimmed.StartsWith("Le ", StringComparison.Ordinal)
                || (trimmed.Length < 120 && i + 1 < lines.Length && IsQuote(lines[i + 1])))
                || IsNamedAttribution(lines, i, trimmed);
            var isWrapped = !isAttribution && trimmed.StartsWith("On ", StringComparison.Ordinal) && trimmed.Length < LongestMark && i + 1 < lines.Length && EndsWrote(lines[i + 1].Trim());

            // The line that says whose words follow is nobody's own words. The quoted lines after it are left out one by one, and replies written between them are kept
            if (isAttribution || isWrapped)
            {
                i += isWrapped ? 1 : 0;
                continue;
            }

            if (trimmed.Length == 0)
            {
                blank++;
                continue;
            }

            if (own.Length > 0)
            {
                own.Append(blank > 0 ? "\n\n" : "\n");
            }

            blank = 0;
            own.Append(line);
        }

        if (cut >= 0)
        {
            var isMarked = IsForwardMark(lines[cut].Trim());
            var under = Under(lines, cut);

            if ((isForward || isMarked) && under.Length > 0)
            {
                // "Can you handle this?" above a customer's complaint: the complaint is what the message is about
                own.Append(own.Length > 0 ? "\n\n" : "").Append(ForwardedMark).Append('\n').Append(under);
            }
            else
            {
                isTrimmed |= under.Length > 0;
            }
        }

        return new Own(own.ToString(), isTrimmed);
    }

    // The mail under a mark, without the mark itself and without the marks of quoting
    private static string Under(string[] lines, int cut)
    {
        var first = lines[cut].Trim();
        var from = Originals.Any(o => first.StartsWith(o, StringComparison.OrdinalIgnoreCase)) || IsForwardMark(first) || IsRule(first) ? cut + 1 : cut;
        var under = new StringBuilder();
        var blank = 0;

        for (var i = from; i < lines.Length && under.Length < LongestForward; i++)
        {
            var line = lines[i].TrimEnd();
            line = line.TrimStart().StartsWith('>') ? line.TrimStart().TrimStart('>').TrimStart() : line;

            if (line.Trim().Length == 0)
            {
                blank++;
                continue;
            }

            under.Append(under.Length == 0 ? "" : blank > 0 ? "\n\n" : "\n").Append(line);
            blank = 0;
        }

        return Words.Cut(under.ToString(), LongestForward);
    }

    // A line of underscores or dashes, as a mail program draws it above the earlier message
    private static bool IsRule(string trimmed) => trimmed.Length is >= 8 and < LongestMark && (trimmed.All(c => c == '_') || trimmed.All(c => c == '-'));

    private static int Next(string[] lines, int at)
    {
        for (var i = at + 1; i < lines.Length && i <= at + 3; i++)
        {
            if (lines[i].Trim().Length > 0)
            {
                return i;
            }
        }

        return -1;
    }

    // "--" begins a signature when only a few lines follow it and none of them asks anything. A line of two dashes in the middle of a mail is a line of two dashes
    private static bool IsSignature(string[] lines, int at)
    {
        if (lines[at].TrimEnd() != "--")
        {
            return false;
        }

        var after = 0;

        for (var i = at + 1; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length == 0)
            {
                continue;
            }

            if (++after > 10 || lines[i].Contains('?'))
            {
                return false;
            }
        }

        return true;
    }

    // "Paul Eggert wrote on Fri, Dec 15, 2023 at 11:21:06AM -0800:", "Am 16/01/2024 um 11:50 schrieb LitHack:", "Sven <sven@x.example> [2023-11-26 17:09:23 +0100]:"
    // A line that ends in a colon, has a date or an address in it, and stands right before quoted lines
    private static bool IsNamedAttribution(string[] lines, int at, string trimmed)
    {
        if (trimmed.Length is < 8 or > 200 || trimmed[^1] != ':' || !(trimmed.Contains('@') || trimmed.Count(char.IsDigit) >= 4))
        {
            return false;
        }

        for (var i = at + 1; i < lines.Length && i <= at + 2; i++)
        {
            if (lines[i].Trim().Length > 0)
            {
                return IsQuote(lines[i]);
            }
        }

        return false;
    }

    // "From: ... / Sent: ... / To: ... / Subject: ..." under a reply, as some mail programs write the earlier message. The block has an address or a full date with a time in it:
    // "From: Hamburg / To: Oslo / Date: 14 November" in a transport order is the sender's own words
    private static bool IsHeaderBlock(string[] lines, int at)
    {
        var first = lines[at].TrimStart().TrimStart('*', '_');

        if (!(first.StartsWith("From:", StringComparison.OrdinalIgnoreCase) || first.StartsWith("Von:", StringComparison.OrdinalIgnoreCase)) || first.Length > LongestMark)
        {
            return false;
        }

        var (marks, isMail) = (0, first.Contains('@'));

        for (var i = at + 1; i < lines.Length && i <= at + 5; i++)
        {
            var line = lines[i].TrimStart().TrimStart('*', '_');

            if (line.Length > LongestMark)
            {
                continue;
            }

            var isWhen = line.StartsWith("Sent:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Date:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Gesendet:", StringComparison.OrdinalIgnoreCase);
            var isMark = isWhen || line.StartsWith("To:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Betreff:", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("An:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Cc:", StringComparison.OrdinalIgnoreCase);
            marks += isMark ? 1 : 0;
            isMail |= isMark && line.Contains('@');
            isMail |= isWhen && HasYearAndTime(line);
        }

        return marks >= 2 && isMail;
    }

    // "9 November 2026 09:14": four digits in a row, and two digits after a colon
    private static bool HasYearAndTime(string line)
    {
        var (run, hasYear, hasTime) = (0, false, false);

        for (var i = 0; i < line.Length; i++)
        {
            run = char.IsAsciiDigit(line[i]) ? run + 1 : 0;
            hasYear |= run == 4;
            hasTime |= line[i] == ':' && i > 0 && char.IsAsciiDigit(line[i - 1]) && i + 2 < line.Length && char.IsAsciiDigit(line[i + 1]) && char.IsAsciiDigit(line[i + 2]);
        }

        return hasYear && hasTime;
    }
}

/// <summary>Puts the messages of a mailbox back into conversations, from their headers.</summary>
public static class Threads
{
    private static readonly string[] ReplyMarks = ["re", "fw", "fwd", "aw", "sv", "vs", "wg", "tr", "antw", "r", "rv"];
    private static readonly string[] ForwardMarks = ["fw", "fwd", "wg", "tr"];

    /// <summary>A reply that no header places joins a conversation with the same subject only when that conversation had mail this recently.</summary>
    public static readonly TimeSpan LongestGap = TimeSpan.FromDays(14);

    /// <summary>A subject without the marks of a reply or a forward and without a list's tag: "Re: [ops] RE: Pallets" is "pallets".</summary>
    /// <param name="isReply">Whether a mark of a reply or a forward stood before it.</param>
    public static string Topic(string subject, out bool isReply)
    {
        var at = 0;
        isReply = false;

        while (at < subject.Length)
        {
            while (at < subject.Length && subject[at] == ' ')
            {
                at++;
            }

            if (at < subject.Length && subject[at] == '[' && subject.IndexOf(']', at) is > 0 and var close && close - at <= 40)
            {
                at = close + 1;
                continue;
            }

            var colon = subject.IndexOf(':', at);

            if (colon < 0 || colon - at > 8)
            {
                break;
            }

            // "Re:", "RE[2]:", "Fwd:"
            var mark = subject[at..colon].TrimEnd();
            var bracket = mark.IndexOf('[');
            mark = (bracket > 0 ? mark[..bracket] : mark).ToLowerInvariant();

            if (!ReplyMarks.Contains(mark))
            {
                break;
            }

            isReply = true;
            at = colon + 1;
        }

        return string.Join(' ', subject[at..].Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
    }

    public static string Topic(string subject) => Topic(subject, out _);

    /// <summary>The subject as a conversation shows it.</summary>
    public static string Title(string subject)
    {
        var topic = Topic(subject);

        // The same letters as the subject has them, not in small letters
        var at = topic.Length == 0 ? -1 : string.Join(' ', subject.Split(' ', StringSplitOptions.RemoveEmptyEntries)).LastIndexOf(topic, StringComparison.OrdinalIgnoreCase);
        return at < 0 ? "No subject" : string.Join(' ', subject.Split(' ', StringSplitOptions.RemoveEmptyEntries))[at..];
    }

    /// <summary>Whether the subject says that the message forwards another one: "Fwd:", "FW:", "WG:".</summary>
    public static bool IsForward(string subject)
    {
        var at = 0;

        while (at < subject.Length)
        {
            while (at < subject.Length && subject[at] == ' ')
            {
                at++;
            }

            var colon = subject.IndexOf(':', at);

            if (colon < 0 || colon - at > 8)
            {
                return false;
            }

            var mark = subject[at..colon].TrimEnd().ToLowerInvariant();

            if (ForwardMarks.Contains(mark))
            {
                return true;
            }

            if (!ReplyMarks.Contains(mark))
            {
                return false;
            }

            at = colon + 1;
        }

        return false;
    }

    /// <summary>Whether two messages are one and the same mail: the same sender, the same time and the same words.</summary>
    public static bool IsCopy(Message a, Message b) => a.From.Email == b.From.Email && a.Date == b.Date && a.Text == b.Text;

    // Text without a Message-ID, such as a pasted mail, is there already when the same sender's same words are: pasting it twice makes no second conversation
    private static bool IsSameWords(Message a, Message b) => a.Id.Length == 0 && b.Id.Length == 0 && a.From.Email == b.From.Email && a.Subject == b.Subject && a.Text == b.Text;

    /// <summary>Rebuilds the conversations. A message joins one message that it answers: the newest one that its In-Reply-To and References headers name and that is there.
    /// Two that answer the same missing message are one conversation. A reply that no header places joins the conversation with its subject, when the two share a person other than the mailbox's owner
    /// and the conversation had mail in the two weeks before. A message without any header is a conversation of its own. A copy of a message that is there already is left out.</summary>
    /// <param name="me">Whose mailbox it is. The owner is in every mail, so sharing them joins nothing.</param>
    /// <returns>The conversations, the one with the newest message first.</returns>
    public static IReadOnlyList<Chain> Rebuild(IReadOnlyList<Message> all, Owner? me = null)
    {
        me ??= Owner.Unknown;
        var messages = new List<Message>();
        var byId = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var message in all)
        {
            if (message.Id.Length > 0)
            {
                // Another mail under an id that is taken is kept: only the same mail twice is a copy. Replies find the first of the two
                if (byId.TryGetValue(message.Id, out var first))
                {
                    if (IsCopy(messages[first], message))
                    {
                        continue;
                    }
                }
                else
                {
                    byId[message.Id] = messages.Count;
                }
            }
            else if (messages.Any(m => IsSameWords(m, message)))
            {
                continue;
            }

            messages.Add(message);
        }

        var parent = Enumerable.Range(0, messages.Count).ToArray();

        int Root(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }

            return i;
        }

        void Join(int a, int b)
        {
            var (ra, rb) = (Root(a), Root(b));

            if (ra != rb)
            {
                parent[Math.Max(ra, rb)] = Math.Min(ra, rb);
            }
        }

        // By the headers. A message joins one conversation only, whatever its headers list: a mail that names the ids of five conversations does not make one of them.
        // A message that is missing is known by the first message that answered it directly
        var missing = new Dictionary<string, int>(StringComparer.Ordinal);
        var isPlaced = new bool[messages.Count];

        for (var i = 0; i < messages.Count; i++)
        {
            foreach (var answered in messages[i].Refs)
            {
                if ((byId.TryGetValue(answered, out var there) && there != i) || (missing.TryGetValue(answered, out there) && there != i))
                {
                    Join(i, there);
                    isPlaced[i] = true;
                    break;
                }
            }

            if (messages[i].Refs.Count > 0 && !byId.ContainsKey(messages[i].Refs[0]))
            {
                missing.TryAdd(messages[i].Refs[0], i);
            }
        }

        // By the subject: only a reply that the headers placed nowhere
        var order = Enumerable.Range(0, messages.Count).OrderBy(i => messages[i].Date ?? DateTimeOffset.MaxValue).ThenBy(i => i).ToList();
        var byTopic = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        foreach (var i in order)
        {
            var message = messages[i];
            var topic = Topic(message.Subject, out var isReply);

            if (topic.Length == 0)
            {
                continue;
            }

            var seen = byTopic.TryGetValue(topic, out var earlier) ? earlier : byTopic[topic] = [];

            if (isReply && !isPlaced[i])
            {
                var people = Others(message, me);

                // Only the newest few with this subject are looked at, so a mailbox of hundreds of mails with one subject is no more work than any other
                foreach (var other in Enumerable.Reverse(seen).Take(20))
                {
                    var gap = message.Date - messages[other].Date;

                    // Without knowing whose mailbox it is, the owner can't be left out, so two shared addresses are asked for
                    // Whether a later message has joined this one already depends on the order of the file, so that is not asked: only whether the two are one conversation yet
                    if (Root(other) != Root(i) && gap >= TimeSpan.Zero && gap <= LongestGap && Others(messages[other], me).Count(people.Contains) >= (me.IsKnown ? 1 : 2))
                    {
                        Join(i, other);
                        break;
                    }
                }
            }

            seen.Add(i);
        }

        return [.. order.GroupBy(Root)
            .Select(g => g.ToList())
            .Select(g => new Chain(Title(messages[g[0]].Subject), [.. g.Select(i => messages[i])]))
            .OrderByDescending(c => c.Messages.Max(m => m.Date ?? DateTimeOffset.MinValue))];
    }

    // Everybody in a message but the owner
    private static HashSet<string> Others(Message message, Owner me) =>
        message.To.Concat(message.Cc).Append(message.From).Select(a => a.Email).Where(e => e.Length > 0 && !me.Is(e)).ToHashSet(StringComparer.Ordinal);

    /// <summary>The messages of a desk after mail was added: what was there, and of the new mail what was not there yet. Of more than a desk holds, the newest are kept, so new mail is never what goes.</summary>
    /// <returns>The messages, how many of the new ones were there already, and how many of the oldest were left out.</returns>
    public static (List<Message> Messages, int Already, int LeftOut) Merge(IReadOnlyList<Message> onDesk, IReadOnlyList<Message> added, int most)
    {
        var merged = new List<Message>(onDesk);
        var byId = new Dictionary<string, List<Message>>(StringComparer.Ordinal);

        foreach (var message in onDesk.Where(m => m.Id.Length > 0))
        {
            (byId.TryGetValue(message.Id, out var same) ? same : byId[message.Id] = []).Add(message);
        }

        var already = 0;

        foreach (var message in added)
        {
            // A newer export of the same mailbox brings every old message again. The same id from the same sender is the same mail, whatever a later reading made of its words
            var isThere = message.Id.Length > 0
                ? byId.TryGetValue(message.Id, out var same) && same.Any(m => m.From.Email == message.From.Email)
                : merged.Any(m => IsSameWords(m, message));

            if (isThere)
            {
                already++;
                continue;
            }

            merged.Add(message);

            if (message.Id.Length > 0)
            {
                (byId.TryGetValue(message.Id, out var others) ? others : byId[message.Id] = []).Add(message);
            }
        }

        var kept = Mime.Newest(merged, most);
        return (kept, already, merged.Count - kept.Count);
    }

    /// <summary>Whose mailbox this may be, the likeliest first: the addresses that most messages were sent to or from. An address that the receiving server delivered to counts double.
    /// The name is the one the address signs its own mail with, else the one it is most often called, with "Solvang, Ingrid" turned round.</summary>
    public static IReadOnlyList<Address> Owners(IReadOnlyList<Message> messages, int most = 5) => [.. Counted(messages).Take(most).Select(c => c.Address)];

    /// <summary>Whether the headers leave no doubt whose mailbox it is: one address is in more than half of at least three messages, and in more of them than any other. One mail, or a pasted one, never says it.</summary>
    public static bool IsOwnerClear(IReadOnlyList<Message> messages)
    {
        var counted = Counted(messages);
        return messages.Count >= 3 && counted.Count > 0 && counted[0].In * 2 > messages.Count && (counted.Count == 1 || counted[0].Score > counted[1].Score);
    }

    private static List<(Address Address, int Score, int In)> Counted(IReadOnlyList<Message> messages)
    {
        var counts = new Dictionary<string, (int In, int Delivered, int Got)>(StringComparer.Ordinal);
        var names = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);

        void Name(string email, string name, int weight)
        {
            if (name.Length > 0)
            {
                var of = names.TryGetValue(email, out var known) ? known : names[email] = new Dictionary<string, int>(StringComparer.Ordinal);
                of[name] = of.GetValueOrDefault(name) + weight;
            }
        }

        foreach (var message in messages)
        {
            var got = message.To.Concat(message.Cc).Where(a => a.Email.Contains('@')).Select(a => a.Email).Append(message.DeliveredTo).Where(e => e.Length > 0).ToHashSet(StringComparer.Ordinal);

            foreach (var email in got.Append(message.From.Email).Where(e => e.Contains('@')).Distinct(StringComparer.Ordinal))
            {
                var (count, delivered, received) = counts.GetValueOrDefault(email);
                counts[email] = (count + 1, delivered + (email == message.DeliveredTo ? 1 : 0), received + (got.Contains(email) ? 1 : 0));
            }

            // What somebody calls themselves counts for more than what a stranger calls them
            Name(message.From.Email, message.From.Name, 1000);

            foreach (var address in message.To.Concat(message.Cc))
            {
                Name(address.Email, address.Name, 1);
            }
        }

        return [.. counts
            .OrderByDescending(c => c.Value.In + c.Value.Delivered).ThenByDescending(c => c.Value.Got).ThenBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => (new Address(names.TryGetValue(c.Key, out var of) ? NameOf(of.OrderByDescending(n => n.Value).ThenBy(n => n.Key, StringComparer.Ordinal).First().Key) : "", c.Key), c.Value.In + c.Value.Delivered, c.Value.In))];
    }

    /// <summary>A person's name as it is said: "Solvang, Ingrid" is "Ingrid Solvang".</summary>
    public static string NameOf(string name)
    {
        var parts = name.Split(',');
        return parts.Length == 2 && parts[0].Trim() is { Length: > 0 } last && parts[1].Trim() is { Length: > 0 } first && $"{first} {last}".All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '.') ? $"{first} {last}" : name.Trim();
    }
}
