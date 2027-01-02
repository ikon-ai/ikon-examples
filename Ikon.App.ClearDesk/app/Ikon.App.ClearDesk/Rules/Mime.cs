/// <summary>Reads a mailbox export: an .mbox file, .eml files, or pasted messages. Everything in it is untrusted, so every step reads its bytes once and stops at a limit:
/// how long the headers are, how deep and how many the parts, how many bytes are decoded. Nothing in a message is opened, followed or fetched.</summary>
public static class Mime
{
    private static readonly Encoding Western;
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    private static readonly string[] MonthNames = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    private static readonly Dictionary<string, int> Zones = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UT"] = 0, ["GMT"] = 0, ["UTC"] = 0, ["Z"] = 0, ["EST"] = -5, ["EDT"] = -4, ["CST"] = -6, ["CDT"] = -5, ["MST"] = -7, ["MDT"] = -6, ["PST"] = -8, ["PDT"] = -7, ["CET"] = 1, ["CEST"] = 2, ["EET"] = 2, ["EEST"] = 3,
    };

    private static readonly string[] RobotNames = ["noreply", "no-reply", "no_reply", "donotreply", "do-not-reply", "do_not_reply", "mailer-daemon", "postmaster", "bounce", "bounces", "notification", "notifications", "alerts"];

    static Mime()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Western = Encoding.GetEncoding(1252);
    }

    /// <summary>What was found in the parts of one message.</summary>
    private sealed class Found
    {
        public StringBuilder Plain { get; } = new();
        public string? Html { get; set; }
        public List<Attachment> Attachments { get; } = [];
        public int Parts { get; set; }
        public int Decoded { get; set; }
        public bool IsCut { get; set; }
        public string? Broken { get; set; }
    }

    private sealed record Header(string Name, string Value);

    /// <summary>Why a message that the reader could not get through was set aside.</summary>
    public const string Unreadable = "could not be read";

    /// <summary>Reads the files of one upload. A file that begins as an mbox is read as many messages, any other as one. A message that can't be read is set aside and counted, and never stops the rest.
    /// Of more messages than are read, the newest are kept.</summary>
    /// <param name="stop">Ends the reading between two messages.</param>
    /// <param name="now">The moment the mail is added. No message is dated later.</param>
    public static Mailbox Read(IReadOnlyList<byte[]> files, MailLimits? limits = null, CancellationToken stop = default, DateTimeOffset? now = null)
    {
        limits ??= MailLimits.Usual;

        if (files.Sum(f => (long)f.Length) > limits.Bytes)
        {
            throw new MailException($"The mailbox is larger than {limits.Bytes / 1024 / 1024} MB, the most that is read.");
        }

        var messages = new List<Message>();
        var skipped = new Dictionary<string, int>(StringComparer.Ordinal);
        var read = 0;

        foreach (var file in files)
        {
            foreach (var (start, end, isMbox) in Split(file))
            {
                stop.ThrowIfCancellationRequested();
                Message? message;
                string why;

                try
                {
                    message = One(file, start, end, isMbox, limits, now, out why);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // Whatever a stranger put into one message, it costs that message only: it is set aside and counted, the page says how many, and the rest of the mailbox is read
                    (message, why) = (null, Unreadable);
                }

                if (message == null)
                {
                    skipped[why] = skipped.GetValueOrDefault(why) + 1;
                    continue;
                }

                messages.Add(message);
                read++;

                if (messages.Count >= limits.Messages * 2)
                {
                    messages = Newest(messages, limits.Messages);
                }
            }
        }

        if (messages.Count == 0)
        {
            throw new MailException(skipped.Count > 0 ? "No message in it could be read." : "No messages were found. Add an .mbox or .eml export, or paste a mail.");
        }

        messages = Newest(messages, limits.Messages);
        return new Mailbox(messages, skipped, read - messages.Count);
    }

    /// <summary>The newest messages of a list, in the order they had. A message without a date counts as the oldest.</summary>
    public static List<Message> Newest(List<Message> messages, int most)
    {
        if (messages.Count <= most)
        {
            return messages;
        }

        return [.. Enumerable.Range(0, messages.Count).OrderByDescending(i => messages[i].Date ?? DateTimeOffset.MinValue).ThenByDescending(i => i).Take(most).Order().Select(i => messages[i])];
    }

    private static readonly string[] PastedHeaders = ["from", "to", "cc", "bcc", "subject", "date", "sent", "reply-to", "message-id", "in-reply-to", "references"];

    /// <summary>Reads pasted text: messages with a line of dashes between them, each with its From, To, Date and Subject lines on top if it has them. Text without such lines is a message from "unknown".
    /// A message without a date is dated when it is pasted.</summary>
    public static Mailbox Pasted(string text, MailLimits? limits = null, CancellationToken stop = default, DateTimeOffset? now = null)
    {
        limits ??= MailLimits.Usual;

        if (text.Length > limits.PasteChars)
        {
            throw new MailException($"The text is longer than {limits.PasteChars / 1000},000 characters. Add it as a file.");
        }

        var blocks = new List<string>();
        var block = new StringBuilder();

        foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var trimmed = line.Trim();

            // A line of underscores is what a mail program puts above the earlier message under a reply, so it is no cut
            if (trimmed.Length >= 3 && (trimmed.All(c => c == '-') || trimmed.All(c => c == '=')))
            {
                blocks.Add(block.ToString());
                block.Clear();
            }
            else
            {
                block.Append(line).Append('\n');
            }
        }

        blocks.Add(block.ToString());
        List<byte[]> files = [.. blocks.Select(b => b.Trim('\n')).Where(b => b.Trim().Length > 0).Select(b => Encoding.UTF8.GetBytes(Headed(b)))];
        var mail = Read(files, limits, stop, now);
        return now == null ? mail : mail with { Messages = [.. mail.Messages.Select(m => m.Date == null ? m with { Date = now } : m)] };
    }

    // A pasted block as a message: its header lines, an empty line, its words. Lines count as headers only while each is one of the few that mail programs show ("From:", "Sent:", "Subject:"),
    // so words such as "Reminder: invoice 4471 is due" are words. The empty line is put in when the paste has none
    private static string Headed(string block)
    {
        var lines = block.Split('\n');
        var (count, hasFrom) = (0, false);

        while (count < lines.Length && count < 20)
        {
            var line = lines[count];
            var colon = line.IndexOf(':');
            var name = colon > 0 ? line[..colon].Trim().ToLowerInvariant() : "";

            if (PastedHeaders.Contains(name))
            {
                hasFrom |= name == "from";
            }
            else if (!(count > 0 && line.Length > 0 && line[0] is ' ' or '\t'))
            {
                break;
            }

            count++;
        }

        var rest = string.Join('\n', lines.Skip(count)).TrimStart('\n');
        return count == 0 ? $"From: unknown\n\n{block}" : $"{(hasFrom ? "" : "From: unknown\n")}{string.Join('\n', lines.Take(count))}\n\n{rest}";
    }

    /// <summary>Where the messages of a file are. In an mbox each begins with a line "From sender date" after an empty line.</summary>
    private static IEnumerable<(int Start, int End, bool IsMbox)> Split(byte[] file)
    {
        var begin = file is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0;

        while (begin < file.Length && file[begin] is (byte)'\n' or (byte)'\r' or (byte)' ')
        {
            begin++;
        }

        if (!IsFromLine(file, begin))
        {
            yield return (begin, file.Length, false);
            yield break;
        }

        var (start, line, wasEmpty) = (begin, begin, false);

        while (line < file.Length)
        {
            var next = Array.IndexOf(file, (byte)'\n', line);
            next = next < 0 ? file.Length : next + 1;

            if (wasEmpty && line > start && IsFromLine(file, line))
            {
                yield return (start, line, true);
                start = line;
            }

            wasEmpty = next - line <= 2 && (next - line == 0 || file[line] is (byte)'\n' or (byte)'\r');
            line = next;
        }

        yield return (start, file.Length, true);
    }

    // "From jane@example.com Thu Nov  5 09:14:02 2026": the word, then a time and a year on the same line
    private static bool IsFromLine(byte[] file, int at)
    {
        if (at + 5 > file.Length || file[at] != 'F' || file[at + 1] != 'r' || file[at + 2] != 'o' || file[at + 3] != 'm' || file[at + 4] != ' ')
        {
            return false;
        }

        var (colons, digits, run) = (0, false, 0);

        for (var i = at + 5; i < file.Length && i < at + 200 && file[i] != '\n'; i++)
        {
            colons += file[i] == ':' ? 1 : 0;
            run = file[i] is >= (byte)'0' and <= (byte)'9' ? run + 1 : 0;
            digits |= run == 4;
        }

        return colons >= 2 && digits;
    }

    /// <summary>Reads one message.</summary>
    /// <param name="why">Why it was left out, in words that hold nothing of the message.</param>
    private static Message? One(byte[] file, int start, int end, bool isMbox, MailLimits limits, DateTimeOffset? now, out string why)
    {
        why = "";
        DateTimeOffset? stored = null;

        if (isMbox)
        {
            // The "From " line of the mbox is no header. It says when the mail program stored the message
            var next = Array.IndexOf(file, (byte)'\n', start, end - start);
            stored = Stored(Encoding.ASCII.GetString(file, start, Math.Min(next < 0 ? end - start : next - start, 200)));
            start = next < 0 ? end : next + 1;
        }

        if (ReadHeaders(file, start, end, limits, out var bodyStart) is not { } headers)
        {
            why = "headers too long";
            return null;
        }

        string Get(string name) => headers.FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
        bool Has(string name) => headers.Any(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        if (Addresses(Get("From"), limits).FirstOrDefault() is not { } from)
        {
            why = "no sender";
            return null;
        }

        var found = new Found();
        Walk(file, bodyStart, end, Get("Content-Type"), Get("Content-Transfer-Encoding"), Get("Content-Disposition"), 0, found, limits, isMbox);

        if (found.Broken is { } broken)
        {
            why = broken;
            return null;
        }

        var links = new List<Link>();
        var plain = found.Plain.ToString();
        var shown = found.Html is { } html ? Html.ToText(html, links, limits.Links) : "";
        var (text, isMixed) = Chosen(plain, shown, found.Html != null);
        var subject = Words.Line(DecodeWords(Get("Subject")), 200);
        var own = Quoted.Strip(Words.Clean(text.Replace("\r\n", "\n").Replace('\r', '\n')), Threads.IsForward(subject));
        var isCut = found.IsCut || own.Text.Length > limits.TextChars;
        var precedence = Get("Precedence").Trim().ToLowerInvariant();
        var auto = Get("Auto-Submitted").Trim().ToLowerInvariant();
        var local = from.Email.Split('@')[0];
        var refs = Ids(Get("In-Reply-To"), false, limits.Refs).Concat(Ids(Get("References"), true, limits.Refs)).Distinct(StringComparer.Ordinal).Take(limits.Refs).ToList();
        var isNoReply = RobotNames.Any(r => local == r || local.StartsWith(r + "-", StringComparison.Ordinal) || local.StartsWith(r + "+", StringComparison.Ordinal) || local.StartsWith(r + ".", StringComparison.Ordinal));

        // An answer that a program gave by itself, or a notice that a mail could not be delivered. These headers are the ones that such programs are told to set
        var isAutoReply = auto.StartsWith("auto-replied", StringComparison.Ordinal) || Has("X-Autoreply") || Has("X-Autorespond") || precedence == "auto_reply" || Get("Return-Path").Trim() == "<>"
            || Get("Content-Type").TrimStart().StartsWith("multipart/report", StringComparison.OrdinalIgnoreCase) || local is "mailer-daemon" or "postmaster";

        // The newest "Received" line is the one that the person's own mail server wrote, so no sender can set it. Without one, the sender's own date is all there is
        var date = Received(headers) ?? Date(Get("Date")) ?? Date(Get("Sent")) ?? stored;
        var isSent = Get("X-Gmail-Labels").Split(',').Any(l => l.Trim().Equals("Sent", StringComparison.OrdinalIgnoreCase));

        return new Message(
            Id: Ids(Get("Message-ID"), false, 1).FirstOrDefault() ?? "",
            Refs: refs,
            From: from,
            ReplyTo: Addresses(Get("Reply-To"), limits).FirstOrDefault(),
            To: Addresses(Get("To"), limits),
            Cc: Addresses(Get("Cc"), limits),
            Subject: subject,
            Date: date > now ? now : date,
            Text: Words.Cut(own.Text, limits.TextChars),
            Attachments: found.Attachments,
            Links: links,
            IsBulk: Has("List-Id") || Has("List-Unsubscribe") || Has("List-Post") || precedence is "bulk" or "list" or "junk",
            IsRobot: (auto.Length > 0 && auto != "no") || Has("X-Auto-Response-Suppress") || isAutoReply || isNoReply,
            IsCut: isCut,
            IsList: Has("List-Post"),
            IsAutoReply: isAutoReply,
            IsNoReply: isNoReply,
            IsArrived: !isSent && headers.Any(h => h.Name.Equals("Received", StringComparison.OrdinalIgnoreCase) && h.Value.TrimStart().StartsWith("from ", StringComparison.OrdinalIgnoreCase)),
            IsMixed: isMixed,
            IsTrimmed: own.IsTrimmed,
            DeliveredTo: Addresses(Get("Delivered-To") is { Length: > 0 } delivered ? delivered : Get("X-Original-To"), limits).FirstOrDefault()?.Email ?? "");
    }

    // The words of a message with a plain part and a formatted one. Mail programs show the formatted one, and a sender can write something else into the plain one.
    // When the two say the same, the plain one is read. When the plain one says next to nothing ("Your program can't show this mail"), or the two say different things, the one that is shown is read
    private static (string Text, bool IsMixed) Chosen(string plain, string shown, bool hasHtml)
    {
        if (!hasHtml || string.IsNullOrWhiteSpace(shown))
        {
            return (plain, false);
        }

        if (string.IsNullOrWhiteSpace(plain))
        {
            return (shown, false);
        }

        const int compared = 12_000;
        var (a, b) = (Words.Content(plain.Length > compared ? plain[..compared] : plain), Words.Content(shown.Length > compared ? shown[..compared] : shown));
        var shared = a.Count(b.Contains);

        // A few words that are not the mail's: "Your program can't show this message"
        if (a.Count < 8 && b.Count > a.Count && shared * 2 < Math.Max(1, a.Count))
        {
            return (shown, false);
        }

        return a.Count >= 8 && b.Count >= 8 && shared * 2 < Math.Min(a.Count, b.Count) ? (shown, true) : (plain, false);
    }

    // "Received: from mail.example by mx.example with ESMTP; Thu, 5 Nov 2026 09:14:02 +0200": the time stands after the last semicolon
    private static DateTimeOffset? Received(List<Header> headers) =>
        headers.FirstOrDefault(h => h.Name.Equals("Received", StringComparison.OrdinalIgnoreCase))?.Value is { } value && value.LastIndexOf(';') is >= 0 and var semi ? Date(value[(semi + 1)..]) : null;

    // "From jane@example.com Thu Nov  5 09:14:02 2026", with the zone before the year in some programs. Read as the time of day in Greenwich when no zone is given
    private static DateTimeOffset? Stored(string line)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var month = Array.FindIndex(parts, p => p.Length == 3 && Array.IndexOf(MonthNames, p.ToLowerInvariant()) >= 0);

        if (month < 0 || month + 3 >= parts.Length)
        {
            return null;
        }

        var (zone, year) = parts.Length > month + 4 && parts[month + 3][0] is '+' or '-' ? (parts[month + 3], parts[month + 4]) : ("+0000", parts[month + 3]);
        return Date($"{parts[month + 1]} {parts[month]} {year} {parts[month + 2]} {zone}");
    }

    /// <summary>The header lines up to the first empty line, with folded lines joined. Null when they are longer than headers may be.</summary>
    private static List<Header>? ReadHeaders(byte[] file, int start, int end, MailLimits limits, out int bodyStart)
    {
        var headers = new List<Header>();
        var (line, name, value) = (start, (string?)null, new List<byte>());
        var isReferences = false;
        bodyStart = end;

        void Close()
        {
            if (name != null && headers.Count < limits.Headers)
            {
                headers.Add(new Header(name, Raw(value).Trim()));
            }

            name = null;
            value.Clear();
        }

        while (line < end)
        {
            if (line - start > limits.HeaderBytes)
            {
                return null;
            }

            var next = Array.IndexOf(file, (byte)'\n', line, end - line);
            var (stopAt, after) = next < 0 ? (end, end) : (next, next + 1);

            if (stopAt > line && file[stopAt - 1] == '\r')
            {
                stopAt--;
            }

            if (stopAt == line)
            {
                bodyStart = after;
                break;
            }

            if (file[line] is (byte)' ' or (byte)'\t')
            {
                // A folded line goes on. Past the most that is read of one header, the rest is dropped. Of a list of references the newest stand last, so there the beginning is what goes
                if (name != null && isReferences)
                {
                    value.Add((byte)' ');
                    value.AddRange(new ArraySegment<byte>(file, line, Math.Min(stopAt - line, limits.HeaderLine)));

                    if (value.Count > limits.HeaderLine)
                    {
                        value.RemoveRange(0, value.Count - limits.HeaderLine);
                    }
                }
                else if (name != null && value.Count < limits.HeaderLine)
                {
                    value.Add((byte)' ');
                    value.AddRange(new ArraySegment<byte>(file, line, Math.Min(stopAt - line, limits.HeaderLine - value.Count + 1)));
                }
            }
            else
            {
                Close();
                var colon = Array.IndexOf(file, (byte)':', line, stopAt - line);

                if (colon > line && colon - line <= 60)
                {
                    name = Encoding.ASCII.GetString(file, line, colon - line).Trim();

                    isReferences = name.Equals("References", StringComparison.OrdinalIgnoreCase);
                    var from = isReferences ? Math.Max(colon + 1, stopAt - limits.HeaderLine) : colon + 1;
                    value.AddRange(new ArraySegment<byte>(file, from, Math.Min(stopAt - from, limits.HeaderLine)));
                }
            }

            line = after;
        }

        Close();
        return headers;
    }

    // Bytes of a header or of a body without a named way of writing: UTF-8 when they are that, else the old Western European table
    private static string Raw(List<byte> bytes)
    {
        var array = bytes.ToArray();

        try
        {
            return StrictUtf8.GetString(array);
        }
        catch (DecoderFallbackException)
        {
            return Western.GetString(array);
        }
    }

    private static Encoding Charset(string name)
    {
        name = name.Trim().Trim('"');

        if (name.Length is 0 or > 40 || name.Equals("utf-8", StringComparison.OrdinalIgnoreCase) || name.Equals("us-ascii", StringComparison.OrdinalIgnoreCase))
        {
            return Encoding.UTF8;
        }

        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            // A way of writing that this server does not know, or refuses as UTF-7 is refused, is read as Western European: the letters a to z are right in all of them
            return Western;
        }
    }

    /// <summary>Turns "=?utf-8?B?...?=" in a header into its letters.</summary>
    public static string DecodeWords(string value)
    {
        if (!value.Contains("=?", StringComparison.Ordinal))
        {
            return value;
        }

        var decoded = new StringBuilder();
        var (i, wasWord) = (0, false);

        while (i < value.Length)
        {
            var start = value.IndexOf("=?", i, StringComparison.Ordinal);

            if (start < 0)
            {
                decoded.Append(value, i, value.Length - i);
                break;
            }

            var first = value.IndexOf('?', start + 2);
            var second = first < 0 ? -1 : first + 2;
            var close = second < 0 || second >= value.Length || value[second] != '?' ? -1 : value.IndexOf("?=", second + 1, StringComparison.Ordinal);

            if (close < 0 || close - start > 600 || value.AsSpan(start, close - start).IndexOfAny(' ', '\t') >= 0)
            {
                decoded.Append(value, i, start + 2 - i);
                (i, wasWord) = (start + 2, false);
                continue;
            }

            var between = value[i..start];

            // The gap between two such words is not part of the text
            if (!(wasWord && string.IsNullOrWhiteSpace(between)))
            {
                decoded.Append(between);
            }

            var (charset, how, text) = (value[(start + 2)..first].Split('*')[0], char.ToUpperInvariant(value[first + 1]), value[(second + 1)..close]);
            var bytes = Encoding.ASCII.GetBytes(how == 'Q' ? text.Replace('_', ' ') : text);
            var plain = how == 'B' ? Base64(bytes, 0, bytes.Length, bytes.Length, out _) : QuotedPrintable(bytes, 0, bytes.Length, bytes.Length, out _);
            decoded.Append(Charset(charset).GetString(plain));
            (i, wasWord) = (close + 2, true);
        }

        return decoded.ToString();
    }

    /// <summary>The addresses of a header, each with the display name exactly as the sender wrote it.</summary>
    public static IReadOnlyList<Address> Addresses(string value, MailLimits? limits = null)
    {
        limits ??= MailLimits.Usual;
        var found = new List<Address>();
        var (item, isQuoted, depth, isAngle) = (new StringBuilder(), false, 0, false);

        void Close()
        {
            var raw = item.ToString().Trim();
            item.Clear();

            if (raw.Length == 0 || found.Count >= limits.Addresses)
            {
                return;
            }

            var (open, close) = (raw.LastIndexOf('<'), raw.LastIndexOf('>'));
            var (name, email) = open >= 0 && close > open ? (raw[..open], raw[(open + 1)..close]) : raw.Contains('@') ? ("", raw) : (raw, "");
            email = Words.Line(email, 254).ToLowerInvariant().Replace(" ", "");
            name = Words.Line(DecodeWords(name.Trim().Trim('"').Replace("\\\"", "\"")), 80);

            if (email.Length > 0 || name.Length > 0)
            {
                found.Add(new Address(name, email));
            }
        }

        foreach (var c in value)
        {
            if (isQuoted)
            {
                isQuoted = c != '"';
                item.Append(c);
            }
            else if (c == '"')
            {
                isQuoted = true;
                item.Append(c);
            }
            else if (c == '(' && !isAngle)
            {
                depth++;
            }
            else if (c == ')' && depth > 0)
            {
                depth--;
            }
            else if (depth > 0)
            {
                // A comment in brackets is no part of a name or an address
            }
            else if (c is ',' or ';' && !isAngle)
            {
                Close();
            }
            else
            {
                isAngle = c == '<' || (isAngle && c != '>');
                item.Append(c);
            }
        }

        Close();
        return found;
    }

    /// <summary>The message ids of a header, each between its angle brackets.</summary>
    /// <param name="isNewestLast">The header lists them from the oldest, and the newest are wanted first.</param>
    private static List<string> Ids(string value, bool isNewestLast, int most)
    {
        var ids = new List<string>();
        var at = 0;

        while (at < value.Length)
        {
            var open = value.IndexOf('<', at);
            var close = open < 0 ? -1 : value.IndexOf('>', open + 1);

            if (close < 0)
            {
                break;
            }

            var id = value[(open + 1)..close];

            if (id.Length is > 0 and <= 200 && !id.Any(char.IsWhiteSpace))
            {
                ids.Add(Words.Clean(id));
            }

            at = close + 1;
        }

        if (isNewestLast)
        {
            ids.Reverse();
        }

        return ids.Count > most ? ids[..most] : ids;
    }

    /// <summary>A Date header: "Thu, 5 Nov 2026 09:14:02 +0200".</summary>
    public static DateTimeOffset? Date(string value)
    {
        value = value.Length > 100 ? value[..100] : value;
        var bracket = value.IndexOf('(');
        value = bracket >= 0 ? value[..bracket] : value;
        var comma = value.IndexOf(',');
        var parts = (comma is >= 0 and < 12 ? value[(comma + 1)..] : value).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length >= 4 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var day) && parts[1].Length >= 3
            && Array.IndexOf(MonthNames, parts[1][..3].ToLowerInvariant()) is >= 0 and var month && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var year))
        {
            var time = parts[3].Split(':');
            var offset = TimeSpan.Zero;

            if (parts.Length > 4)
            {
                var zone = parts[4];

                if (zone.Length == 5 && zone[0] is '+' or '-' && int.TryParse(zone[1..3], NumberStyles.None, CultureInfo.InvariantCulture, out var hours) && int.TryParse(zone[3..], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) && minutes < 60 && (hours < 14 || (hours == 14 && minutes == 0)))
                {
                    offset = new TimeSpan(hours, minutes, 0) * (zone[0] == '-' ? -1 : 1);
                }
                else if (Zones.TryGetValue(zone, out var named))
                {
                    offset = TimeSpan.FromHours(named);
                }
                else if (zone.Length > 1 && zone[0] is '+' or '-' && zone.Skip(1).All(char.IsAsciiDigit))
                {
                    // A zone in figures that no place has: the time can't be told, so the message is dated by what else says when it came
                    return null;
                }
            }

            year = year < 50 ? year + 2000 : year < 100 ? year + 1900 : year;

            if (time.Length >= 2 && int.TryParse(time[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hour) && int.TryParse(time[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minute)
                && year is >= 1970 and <= 2200 && day >= 1 && day <= DateTime.DaysInMonth(year, month + 1) && hour < 24 && minute < 60)
            {
                var second = time.Length > 2 && int.TryParse(time[2], NumberStyles.None, CultureInfo.InvariantCulture, out var s) && s < 60 ? s : 0;
                return new DateTimeOffset(year, month + 1, day, hour, minute, second, offset);
            }
        }

        // A pasted message may have its date as a program wrote it out
        return DateTimeOffset.TryParse(value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var other) && other.Year is >= 1970 and <= 2200 ? other : null;
    }

    /// <summary>A parameter of a header: "filename" in "attachment; filename=invoice.pdf". A name with letters outside English is written "filename*=utf-8''na%C3%AFve.pdf",
    /// and a long one in pieces, "filename*0=", "filename*1=": both are read as the name they stand for.</summary>
    private static string Parameter(string header, string name)
    {
        var pieces = new SortedDictionary<int, (string Value, bool IsCoded)>();
        var at = 0;

        while (at < header.Length && pieces.Count < 20)
        {
            var found = header.IndexOf(name, at, StringComparison.OrdinalIgnoreCase);

            if (found < 0)
            {
                break;
            }

            var after = found + name.Length;
            var isWhole = found > 0 && (header[found - 1] is ';' or ' ' or '\t') && after < header.Length && header[after] is '=' or '*';
            at = after;

            if (!isWhole)
            {
                continue;
            }

            var equals = header.IndexOf('=', after);

            if (equals < 0)
            {
                break;
            }

            // Between the name and the "=": nothing, "*" for a coded value, "*1" for a piece, "*1*" for a coded piece
            var mark = header[after..equals].Trim();
            var isCoded = mark.EndsWith('*');
            var number = mark.Trim('*');
            var rest = header[(equals + 1)..].TrimStart();
            string value;

            if (rest.StartsWith('"'))
            {
                var close = rest.IndexOf('"', 1);
                value = close < 0 ? rest[1..] : rest[1..close];
            }
            else
            {
                var end = rest.IndexOfAny([';', ' ', '\t']);
                value = end < 0 ? rest : rest[..end];
            }

            at = equals + 1;

            if (mark.Length == 0)
            {
                return value;
            }

            if (number.Length == 0 || (int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var place) && place < 20))
            {
                pieces.TryAdd(number.Length == 0 ? 0 : int.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture), (value, isCoded));
            }
        }

        if (pieces.Count == 0)
        {
            return "";
        }

        // The first coded piece names the way of writing before two apostrophes; the bytes follow as "%C3%AF"
        var charset = "utf-8";
        var bytes = new List<byte>();

        foreach (var (place, (value, isCoded)) in pieces)
        {
            var text = value;

            if (isCoded && place == pieces.Keys.First() && text.Split('\'') is [var named, _, var coded])
            {
                (charset, text) = (named, coded);
            }

            for (var i = 0; i < text.Length; i++)
            {
                if (isCoded && text[i] == '%' && i + 2 < text.Length && int.TryParse(text.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                {
                    bytes.Add((byte)code);
                    i += 2;
                }
                else
                {
                    bytes.AddRange(Encoding.UTF8.GetBytes(text[i].ToString()));
                }
            }
        }

        return Charset(charset).GetString([.. bytes]);
    }

    /// <summary>Goes through a part and the parts inside it. It stops for good at the first limit that the message breaks.</summary>
    private static void Walk(byte[] file, int start, int end, string type, string encoding, string disposition, int depth, Found found, MailLimits limits, bool isMbox)
    {
        if (found.Broken != null)
        {
            return;
        }

        if (++found.Parts > limits.Parts)
        {
            found.Broken = "too many parts";
            return;
        }

        var kind = type.Split(';')[0].Trim().ToLowerInvariant();
        kind = kind.Length == 0 ? "text/plain" : kind;

        if (kind.StartsWith("multipart/", StringComparison.Ordinal) && Parameter(type, "boundary") is { Length: > 0 and <= 200 } boundary)
        {
            if (depth >= limits.Depth)
            {
                found.Broken = "parts nested too deep";
                return;
            }

            foreach (var (from, to) in Parts(file, start, end, boundary, limits.Parts - found.Parts + 1))
            {
                if (ReadHeaders(file, from, to, limits, out var body) is not { } headers)
                {
                    found.Broken = "headers too long";
                    return;
                }

                string Get(string name) => headers.FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
                Walk(file, body, to, Get("Content-Type"), Get("Content-Transfer-Encoding"), Get("Content-Disposition"), depth + 1, found, limits, isMbox);

                if (found.Broken != null)
                {
                    return;
                }
            }

            return;
        }

        var fileName = Parameter(disposition, "filename") is { Length: > 0 } named ? named : Parameter(type, "name");
        var isAttached = disposition.TrimStart().StartsWith("attachment", StringComparison.OrdinalIgnoreCase) || fileName.Length > 0;

        if (isAttached || kind is not ("text/plain" or "text/html"))
        {
            // An attachment is never decoded or opened. Its size is worked out from the length of its part
            if (found.Attachments.Count < limits.Attachments)
            {
                var size = encoding.Trim().Equals("base64", StringComparison.OrdinalIgnoreCase) ? (long)(end - start) * 3 / 4 : end - start;
                found.Attachments.Add(new Attachment(Words.Line(DecodeWords(fileName), 80) is { Length: > 0 } tidy ? tidy : "unnamed", Words.Line(kind, 60), size));
            }

            return;
        }

        var room = limits.TextBytes - found.Decoded;

        if (room <= 0)
        {
            found.IsCut = true;
            return;
        }

        var how = encoding.Trim().ToLowerInvariant();
        var bytes = how == "base64" ? Base64(file, start, end, room, out var isCut) : how == "quoted-printable" ? QuotedPrintable(file, start, end, room, out isCut) : Copy(file, start, end, room, out isCut);
        found.Decoded += bytes.Length;
        found.IsCut |= isCut;
        var charset = Parameter(type, "charset");
        var text = charset.Length > 0 ? Charset(charset).GetString(bytes) : Raw([.. bytes]);

        // An mbox writes ">From " for a line of the message that begins with "From "
        text = isMbox ? text.Replace("\n>From ", "\nFrom ", StringComparison.Ordinal) : text;

        if (kind == "text/html")
        {
            found.Html ??= text;
        }
        else
        {
            found.Plain.Append(found.Plain.Length > 0 ? "\n" : "").Append(text);
        }
    }

    /// <summary>Where the parts between the boundary lines are. One pass over the lines.</summary>
    private static List<(int Start, int End)> Parts(byte[] file, int start, int end, string boundary, int most)
    {
        var mark = Encoding.ASCII.GetBytes("--" + boundary);
        var parts = new List<(int, int)>();
        var (line, open) = (start, -1);

        while (line < end && parts.Count < most)
        {
            var next = Array.IndexOf(file, (byte)'\n', line, end - line);
            var after = next < 0 ? end : next + 1;

            if (after - line >= mark.Length && file.AsSpan(line, mark.Length).SequenceEqual(mark) && IsBoundaryEnd(file, line + mark.Length, after))
            {
                if (open >= 0)
                {
                    parts.Add((open, line));
                }

                var isLast = line + mark.Length + 1 < end && file[line + mark.Length] == '-' && file[line + mark.Length + 1] == '-';
                open = isLast ? -1 : after;

                if (isLast)
                {
                    break;
                }
            }

            line = after;
        }

        if (open >= 0 && parts.Count < most)
        {
            // The last boundary is missing, as in a message that was cut off
            parts.Add((open, end));
        }

        return parts;
    }

    // After the boundary only "--", gaps or the end of the line may stand: "=_Part_12" is not the boundary "=_Part_1"
    private static bool IsBoundaryEnd(byte[] file, int at, int lineEnd)
    {
        if (at + 1 < lineEnd && file[at] == '-' && file[at + 1] == '-')
        {
            at += 2;
        }

        while (at < lineEnd && file[at] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            at++;
        }

        return at >= lineEnd;
    }

    private static byte[] Copy(byte[] file, int start, int end, int room, out bool isCut)
    {
        isCut = end - start > room;
        return file.AsSpan(start, Math.Min(end - start, room)).ToArray();
    }

    private static byte[] Base64(byte[] file, int start, int end, int room, out bool isCut)
    {
        var decoded = new MemoryStream();
        var (bits, count) = (0, 0);
        isCut = false;

        for (var i = start; i < end; i++)
        {
            var c = file[i];
            var six = c is >= (byte)'A' and <= (byte)'Z' ? c - 'A' : c is >= (byte)'a' and <= (byte)'z' ? c - 'a' + 26 : c is >= (byte)'0' and <= (byte)'9' ? c - '0' + 52 : c is (byte)'+' or (byte)'-' ? 62 : c is (byte)'/' or (byte)'_' ? 63 : -1;

            if (six < 0)
            {
                continue;
            }

            bits = (bits << 6) | six;
            count += 6;

            if (count >= 8)
            {
                count -= 8;
                decoded.WriteByte((byte)((bits >> count) & 0xFF));

                if (decoded.Length >= room)
                {
                    isCut = i + 4 < end;
                    break;
                }
            }
        }

        return decoded.ToArray();
    }

    private static byte[] QuotedPrintable(byte[] file, int start, int end, int room, out bool isCut)
    {
        var decoded = new MemoryStream();
        isCut = false;

        static int Hex(byte c) => c is >= (byte)'0' and <= (byte)'9' ? c - '0' : c is >= (byte)'A' and <= (byte)'F' ? c - 'A' + 10 : c is >= (byte)'a' and <= (byte)'f' ? c - 'a' + 10 : -1;

        for (var i = start; i < end; i++)
        {
            if (decoded.Length >= room)
            {
                isCut = true;
                break;
            }

            if (file[i] != '=')
            {
                decoded.WriteByte(file[i]);
            }
            else if (i + 2 < end && Hex(file[i + 1]) >= 0 && Hex(file[i + 2]) >= 0)
            {
                decoded.WriteByte((byte)((Hex(file[i + 1]) << 4) | Hex(file[i + 2])));
                i += 2;
            }
            else if (i + 1 < end && file[i + 1] == '\n')
            {
                // A line that goes on
                i += 1;
            }
            else if (i + 2 < end && file[i + 1] == '\r' && file[i + 2] == '\n')
            {
                i += 2;
            }
            else
            {
                decoded.WriteByte(file[i]);
            }
        }

        return decoded.ToArray();
    }
}

/// <summary>Turns the HTML of a message into its words. Nothing is loaded: no picture, no style, no script. A link becomes its text and the site it leads to.
/// What the markup hides from a reader (a comment, an element that is not displayed) is no part of the words.</summary>
public static class Html
{
    private static readonly HashSet<string> Breaks = new(StringComparer.Ordinal) { "br", "p", "div", "tr", "li", "h1", "h2", "h3", "h4", "h5", "h6", "table", "blockquote", "ul", "ol", "hr", "section", "article", "header", "footer" };
    private static readonly string[] Dropped = ["script", "style", "head", "title", "svg", "noscript", "template"];
    private static readonly string[] Void = ["br", "img", "hr", "input", "meta", "link", "area", "base", "col", "embed", "source", "track", "wbr"];

    // The endings that a name of a site has and a name of a file has not. "budget.xlsx" and "report.pdf" are files, and "acme.com" is a site
    private static readonly HashSet<string> SiteEndings = new(StringComparer.Ordinal)
    {
        "com", "org", "net", "edu", "gov", "int", "io", "co", "uk", "de", "fr", "fi", "se", "no", "dk", "nl", "be", "es", "it", "ch", "at", "eu", "us", "ca", "au", "nz", "jp", "cn", "in", "br", "ru", "ie", "pt", "cz", "gr",
        "hu", "ro", "tr", "mx", "za", "sg", "hk", "kr", "tw", "il", "ae", "info", "biz", "example", "test",
    };

    // Services that a company's mail filter rewrites every link through, and whose addresses do not say where the link leads. A link through one of them proves nothing either way
    private static readonly string[] Opaque = ["mimecast.com", "mimecastprotect.com", "secure-web.cisco.com", "protection.sophos.com", "trendmicro.com", "fireeyecloud.com"];

    /// <param name="links">Gets up to <paramref name="most"/> links, each with the site it really leads to. A link that shows one site and leads to another is kept even when the list is full.</param>
    public static string ToText(string html, List<Link> links, int most)
    {
        var text = new StringBuilder();
        var (i, quoteDepth, anchorAt, anchorHost) = (0, 0, -1, "");

        // The element that is not displayed, and how many elements of its kind are open inside it
        var (hidden, hiddenDepth) = ("", 0);
        var areQuotesBroken = false;

        void Break()
        {
            // What a cell left behind at the end of its row
            while (text.Length > 0 && text[^1] is ' ' or '|')
            {
                text.Length--;
            }

            if (text.Length > 0 && text[^1] != '\n')
            {
                text.Append('\n');
            }
        }

        while (i < html.Length)
        {
            if (html[i] != '<')
            {
                var next = html.IndexOf('<', i);
                next = next < 0 ? html.Length : next;

                if (hidden.Length == 0)
                {
                    Entities(html, i, next, text);
                }

                i = next;
                continue;
            }

            if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
            {
                // A comment runs to its own end mark, whatever stands in it
                var end = html.IndexOf("-->", i + 4, StringComparison.Ordinal);

                if (end < 0)
                {
                    break;
                }

                i = end + 3;
                continue;
            }

            if (i + 1 >= html.Length || !(char.IsAsciiLetter(html[i + 1]) || html[i + 1] is '/' or '!' or '?'))
            {
                // A "<" that begins no tag is a character of the words
                if (hidden.Length == 0)
                {
                    text.Append('<');
                }

                i++;
                continue;
            }

            var close = TagEnd(html, i + 1, ref areQuotesBroken);

            if (close < 0)
            {
                // No tag ends after this, so the rest is words and is read no further as markup
                if (hidden.Length == 0)
                {
                    Entities(html, i + 1, html.Length, text);
                }

                break;
            }

            var inner = html.AsSpan(i + 1, close - i - 1);
            var isEnd = inner.Length > 0 && inner[0] == '/';
            var nameEnd = isEnd ? 1 : 0;

            while (nameEnd < inner.Length && char.IsAsciiLetterOrDigit(inner[nameEnd]))
            {
                nameEnd++;
            }

            var name = inner[(isEnd ? 1 : 0)..nameEnd].ToString().ToLowerInvariant();
            i = close + 1;

            if (hidden.Length > 0)
            {
                hiddenDepth += name != hidden || Void.Contains(name) || (inner.Length > 0 && inner[^1] == '/') ? 0 : isEnd ? -1 : 1;
                hidden = hiddenDepth <= 0 ? "" : hidden;
                continue;
            }

            if (!isEnd && Dropped.Contains(name))
            {
                var end = html.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase);

                if (end < 0)
                {
                    break;
                }

                i = end;
            }
            else if (!isEnd && name.Length > 0 && !Void.Contains(name) && inner[^1] != '/' && IsHidden(inner[nameEnd..]))
            {
                (hidden, hiddenDepth) = (name, 1);
            }
            else if (name == "blockquote")
            {
                quoteDepth = Math.Max(0, quoteDepth + (isEnd ? -1 : 1));
                Break();

                if (quoteDepth > 0)
                {
                    text.Append("> ");
                }
            }
            else if (Breaks.Contains(name))
            {
                Break();

                if (quoteDepth > 0)
                {
                    text.Append("> ");
                }
            }
            else if (name is "td" or "th" && isEnd)
            {
                // Two cells are two values: "12" and "500" in a row are not "12500"
                while (text.Length > 0 && text[^1] == ' ')
                {
                    text.Length--;
                }

                if (text.Length > 0 && text[^1] != '\n')
                {
                    text.Append(" | ");
                }
            }
            else if (name == "a" && !isEnd)
            {
                (anchorAt, anchorHost) = (text.Length, Host(Unwrap(Attribute(inner[nameEnd..], "href") ?? "")));
            }
            else if (name == "a" && anchorAt >= 0)
            {
                var shown = Words.Line(text.ToString(anchorAt, text.Length - anchorAt), 80);

                if (anchorHost.Length > 0)
                {
                    var isDisguised = !Opaque.Any(o => anchorHost == o || anchorHost.EndsWith("." + o, StringComparison.Ordinal)) && Claimed(shown).Any(site => !IsSameSite(site, anchorHost));

                    if (links.Count < most)
                    {
                        links.Add(new Link(shown, anchorHost, isDisguised));
                    }
                    else if (isDisguised && !links.Any(l => l.IsDisguised))
                    {
                        links[^1] = new Link(shown, anchorHost, true);
                    }

                    text.Append(" [link to ").Append(anchorHost).Append(']');
                }

                anchorAt = -1;
            }
        }

        return text.ToString();
    }

    // Where a tag ends: at the first ">" that stands outside a quoted value, so that <a title=">" href="..."> is one tag. Markup whose quotes do not close is read without regard to quotes from there on
    private static int TagEnd(string html, int start, ref bool areQuotesBroken)
    {
        const int longest = 4000;

        if (!areQuotesBroken)
        {
            var (quote, last) = ('\0', '\0');

            for (var j = start; j < html.Length && j < start + longest; j++)
            {
                var c = html[j];

                if (quote != '\0')
                {
                    quote = c == quote ? '\0' : quote;
                }
                else if (c is '"' or '\'' && last == '=')
                {
                    quote = c;
                }
                else if (c == '>')
                {
                    return j;
                }

                last = char.IsWhiteSpace(c) ? last : c;
            }

            areQuotesBroken = true;
        }

        return html.IndexOf('>', start);
    }

    // The attributes of a tag, read one by one with their quotes, so that "data-href" is not "href" and a value may hold any character
    private static string? Attribute(ReadOnlySpan<char> tag, string wanted)
    {
        var at = 0;

        while (at < tag.Length)
        {
            while (at < tag.Length && (char.IsWhiteSpace(tag[at]) || tag[at] == '/'))
            {
                at++;
            }

            var nameStart = at;

            while (at < tag.Length && !char.IsWhiteSpace(tag[at]) && tag[at] is not ('=' or '/'))
            {
                at++;
            }

            var name = tag[nameStart..at];

            while (at < tag.Length && char.IsWhiteSpace(tag[at]))
            {
                at++;
            }

            var value = ReadOnlySpan<char>.Empty;

            if (at < tag.Length && tag[at] == '=')
            {
                at++;

                while (at < tag.Length && char.IsWhiteSpace(tag[at]))
                {
                    at++;
                }

                if (at < tag.Length && tag[at] is '"' or '\'')
                {
                    var end = tag[(at + 1)..].IndexOf(tag[at]);
                    end = end < 0 ? tag.Length : at + 1 + end;
                    value = tag[(at + 1)..end];
                    at = Math.Min(tag.Length, end + 1);
                }
                else
                {
                    var valueStart = at;

                    while (at < tag.Length && !char.IsWhiteSpace(tag[at]))
                    {
                        at++;
                    }

                    value = tag[valueStart..at];
                }
            }
            else if (name.Length == 0)
            {
                at++;
            }

            if (name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            {
                var decoded = new StringBuilder();
                var raw = value.Length > 2000 ? value[..2000].ToString() : value.ToString();
                Entities(raw, 0, raw.Length, decoded, keepGaps: true);
                return decoded.ToString();
            }
        }

        return null;
    }

    // An element that a mail program does not draw: "hidden", or a style that takes it off the page or makes its letters nothing
    private static bool IsHidden(ReadOnlySpan<char> attributes)
    {
        if (Attribute(attributes, "hidden") is { } hidden && !hidden.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (Attribute(attributes, "style") is not { Length: > 0 } style)
        {
            return false;
        }

        var compact = string.Concat(style.Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant();

        if (compact.Contains("display:none", StringComparison.Ordinal) || compact.Contains("visibility:hidden", StringComparison.Ordinal) || compact.Contains("mso-hide:all", StringComparison.Ordinal))
        {
            return true;
        }

        // "font-size:0", "font-size:0px" and "opacity:0", and not "font-size:0.9em"
        foreach (var nothing in (string[])["font-size:0", "opacity:0", "max-height:0", "line-height:0"])
        {
            var at = compact.IndexOf(nothing, StringComparison.Ordinal);

            if (at >= 0 && (at + nothing.Length >= compact.Length || !(char.IsAsciiDigit(compact[at + nothing.Length]) || compact[at + nothing.Length] == '.')))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The sites that the words of a link claim to be. Words count as a site when they have "://", begin with "www.", or end as sites do and files do not.</summary>
    private static IEnumerable<string> Claimed(string shown)
    {
        foreach (var raw in shown.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(12))
        {
            var word = raw.Trim('(', ')', '<', '>', '[', ']', ',', ';', ':', '"', '\'', '.', '!', '?');

            if (word.Contains('@') && !word.Contains("://", StringComparison.Ordinal))
            {
                continue;
            }

            var site = word.Contains("://", StringComparison.Ordinal) ? Host(word)
                : word.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? Host("https://" + word)
                : Host("https://" + word) is { Length: > 0 } host && SiteEndings.Contains(host[(host.LastIndexOf('.') + 1)..]) ? host : "";

            if (site.Length > 0)
            {
                yield return site;
            }
        }
    }

    /// <summary>The part of a site that somebody registered: "app.acme.com" and "www.acme.com" are both "acme.com", and "shop.acme.co.uk" is "acme.co.uk".</summary>
    public static string Site(string host)
    {
        var labels = host.Split('.');
        var take = labels.Length >= 3 && labels[^1].Length == 2 && labels[^2] is "co" or "com" or "org" or "net" or "ac" or "gov" or "edu" ? 3 : 2;
        return labels.Length <= take ? host : string.Join('.', labels[^take..]);
    }

    private static bool IsSameSite(string a, string b) => Site(a) == Site(b);

    /// <summary>Where a link really leads, when a mail filter rewrote it and the rewritten address carries the first one: Outlook's Safe Links, Proofpoint, Barracuda, Google's redirect.</summary>
    public static string Unwrap(string address)
    {
        address = address.Length > 4000 ? address[..4000] : address;

        for (var round = 0; round < 3; round++)
        {
            var host = Host(address);
            string? inner = null;

            if (host.EndsWith(".safelinks.protection.outlook.com", StringComparison.Ordinal))
            {
                inner = Query(address, "url");
            }
            else if (host == "urldefense.proofpoint.com" || host == "urldefense.com" || host.EndsWith(".urldefense.com", StringComparison.Ordinal))
            {
                inner = Proofpoint(address);
            }
            else if (host == "linkprotect.cudasvc.com")
            {
                inner = Query(address, "a");
            }
            else if (host is "www.google.com" or "google.com" && address.Contains("/url?", StringComparison.Ordinal))
            {
                inner = Query(address, "q") ?? Query(address, "url");
            }

            if (inner == null || Host(inner).Length == 0)
            {
                return address;
            }

            address = inner;
        }

        return address;
    }

    private static string? Query(string address, string name)
    {
        var at = address.IndexOf('?');

        foreach (var pair in at < 0 ? [] : address[(at + 1)..].Split('#')[0].Split('&'))
        {
            if (pair.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[(name.Length + 1)..].Replace('+', ' ')).Trim();
            }
        }

        return null;
    }

    // Proofpoint writes the first address either as "u=https-3A__site_path" (a hyphen and two hex digits for a character, an underscore for a slash) or between "/v3/__" and "__;"
    private static string? Proofpoint(string address)
    {
        if (address.IndexOf("/v3/__", StringComparison.Ordinal) is >= 0 and var v3)
        {
            var end = address.IndexOf("__;", v3 + 6, StringComparison.Ordinal);
            return end < 0 ? address[(v3 + 6)..] : address[(v3 + 6)..end];
        }

        if (Query(address, "u") is not { } coded)
        {
            return null;
        }

        var plain = new StringBuilder(coded.Length);

        for (var i = 0; i < coded.Length; i++)
        {
            if (coded[i] == '_')
            {
                plain.Append('/');
            }
            else if (coded[i] == '-' && i + 2 < coded.Length && int.TryParse(coded.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) && code is > 31 and < 127)
            {
                plain.Append((char)code);
                i += 2;
            }
            else
            {
                plain.Append(coded[i]);
            }
        }

        return plain.ToString();
    }

    // The letters and signs of Western European mail that markup writes by name: "M&uuml;ller", "20&deg;C"
    private static readonly Dictionary<string, string> Letters = new(StringComparer.Ordinal)
    {
        ["auml"] = "\u00E4", ["ouml"] = "\u00F6", ["uuml"] = "\u00FC", ["Auml"] = "\u00C4", ["Ouml"] = "\u00D6", ["Uuml"] = "\u00DC", ["szlig"] = "\u00DF", ["aring"] = "\u00E5", ["Aring"] = "\u00C5", ["aelig"] = "\u00E6",
        ["AElig"] = "\u00C6", ["oslash"] = "\u00F8", ["Oslash"] = "\u00D8", ["eacute"] = "\u00E9", ["Eacute"] = "\u00C9", ["egrave"] = "\u00E8", ["ecirc"] = "\u00EA", ["euml"] = "\u00EB", ["aacute"] = "\u00E1", ["agrave"] = "\u00E0",
        ["acirc"] = "\u00E2", ["atilde"] = "\u00E3", ["iacute"] = "\u00ED", ["igrave"] = "\u00EC", ["icirc"] = "\u00EE", ["iuml"] = "\u00EF", ["oacute"] = "\u00F3", ["ograve"] = "\u00F2", ["ocirc"] = "\u00F4", ["otilde"] = "\u00F5",
        ["uacute"] = "\u00FA", ["ugrave"] = "\u00F9", ["ucirc"] = "\u00FB", ["ccedil"] = "\u00E7", ["Ccedil"] = "\u00C7", ["ntilde"] = "\u00F1", ["Ntilde"] = "\u00D1", ["yacute"] = "\u00FD", ["deg"] = "\u00B0", ["middot"] = "\u00B7",
        ["bull"] = "\u2022", ["trade"] = "\u2122", ["reg"] = "\u00AE", ["laquo"] = "\u00AB", ["raquo"] = "\u00BB", ["times"] = "\u00D7", ["frac12"] = "\u00BD", ["sect"] = "\u00A7", ["cent"] = "\u00A2", ["yen"] = "\u00A5",
        ["plusmn"] = "\u00B1", ["micro"] = "\u00B5", ["iexcl"] = "\u00A1", ["iquest"] = "\u00BF", ["sbquo"] = "\u201A", ["bdquo"] = "\u201E", ["prime"] = "\u2032", ["minus"] = "\u2212", ["ensp"] = " ", ["emsp"] = " ", ["thinsp"] = " ",
    };

    // Words between two tags: gaps become one space, and the entities that mail uses become their characters
    private static void Entities(string html, int start, int end, StringBuilder text, bool keepGaps = false)
    {
        for (var i = start; i < end; i++)
        {
            var c = html[i];

            if (c == '&')
            {
                var semi = html.IndexOf(';', i + 1, Math.Min(10, end - i - 1));

                if (semi > 0)
                {
                    var name = html[(i + 1)..semi];
                    var known = name switch
                    {
                        "amp" => "&", "lt" => "<", "gt" => ">", "quot" => "\"", "apos" => "'", "nbsp" => " ", "euro" => "\u20AC", "pound" => "\u00A3", "mdash" => "\u2014", "ndash" => "\u2013", "rsquo" => "\u2019", "lsquo" => "\u2018",
                        "rdquo" => "\u201D", "ldquo" => "\u201C", "hellip" => "\u2026", "copy" => "\u00A9", "colon" => ":", "sol" => "/", "period" => ".", "commat" => "@",
                        _ when Letters.TryGetValue(name, out var letter) => letter,
                        _ => name.Length > 1 && name[0] == '#' && int.TryParse(name[1] is 'x' or 'X' ? name[2..] : name[1..], name[1] is 'x' or 'X' ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var code)
                            && code is > 31 and < 0x10FFFF && code is < 0xD800 or > 0xDFFF ? char.ConvertFromUtf32(code) : null,
                    };

                    if (known != null)
                    {
                        text.Append(known);
                        i = semi;
                        continue;
                    }
                }
            }

            if (char.IsWhiteSpace(c) && !keepGaps)
            {
                if (text.Length > 0 && text[^1] is not (' ' or '\n'))
                {
                    text.Append(' ');
                }
            }
            else
            {
                text.Append(c);
            }
        }
    }

    /// <summary>The site of a web address, in small letters. What stands before an @ in it is a trick and no part of the site.</summary>
    public static string Host(string address)
    {
        address = address.Trim();
        var scheme = address.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? 8 : address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? 7 : -1;

        if (scheme < 0)
        {
            return "";
        }

        var rest = address[scheme..];
        var end = rest.IndexOfAny(['/', '?', '#', '\\']);
        var authority = end < 0 ? rest : rest[..end];
        var at = authority.LastIndexOf('@');
        authority = at >= 0 ? authority[(at + 1)..] : authority;
        var port = authority.LastIndexOf(':');
        authority = port >= 0 ? authority[..port] : authority;
        var host = Words.Line(authority, 100).ToLowerInvariant().TrimEnd('.');
        return host.Contains('.') && host.All(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-') ? host : "";
    }
}
