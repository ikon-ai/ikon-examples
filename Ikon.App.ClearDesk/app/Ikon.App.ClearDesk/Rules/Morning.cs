/// <summary>One conversation of the morning brief.</summary>
/// <param name="Who">The sender's display name or the first part of their address, as the header has it.</param>
/// <param name="Why">The one sentence of why it needs an answer, which was checked against the conversation before it was kept.</param>
public sealed record Due(string Who, string Why, int Days);

/// <summary>The morning brief: what needs an answer today, put together by code from the lanes. No model writes it, so every count in it is counted and every reason in it was checked already.</summary>
public static class Morning
{
    /// <summary>The brief has at most this many words, which a voice reads in under a minute.</summary>
    public const int MostWords = 130;

    /// <param name="name">The person's name, or empty.</param>
    /// <param name="today">The conversations in "Answer today", the longest wait first.</param>
    /// <param name="week">How many are in "This week".</param>
    /// <param name="waiting">How many wait on others.</param>
    /// <param name="day">The day that the waits are counted to, as words ("Thursday 12 November"), or empty. A brief that is read on another day than it counts to says which day it speaks of.</param>
    /// <param name="unread">How many conversations no model has read yet. They are in no lane and in none of the counts.</param>
    /// <param name="flagged">How many conversations code flagged.</param>
    public static string Of(string name, IReadOnlyList<Due> today, int week, int waiting, string day = "", int unread = 0, int flagged = 0)
    {
        var first = Threads.NameOf(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() is { Length: >= 2 } given && given.All(char.IsLetter) ? $", {given}" : "";
        var hello = $"Good morning{first}.{(day.Length > 0 ? $" It is {day}." : "")}";
        var opening = today.Count == 0 ? $"{hello} Nothing needs an answer today." : $"{hello} {Count(today.Count, "conversation needs", "conversations need")} an answer today.";
        var closing = string.Join(' ', ((string[])[
            week > 0 ? $"{Count(week, "more can", "more can")} wait until later this week." : "",
            waiting > 0 ? $"{Count(waiting, "is", "are")} waiting on others." : "",
            flagged > 0 ? $"{Count(flagged, "is", "are")} flagged: look before you reply." : "",
            unread > 0 ? $"{Count(unread, "is", "are")} still being read." : "",
        ]).Where(p => p.Length > 0));
        var said = new List<string> { opening };
        var room = MostWords - Size(opening) - Size(closing) - 6;
        var told = 0;

        foreach (var due in today.OrderByDescending(d => d.Days))
        {
            var line = $"{Words.Line(due.Who, 40)}: {due.Why.TrimEnd('.', ' ')}{(due.Days > 1 && !due.Why.Contains("waited", StringComparison.Ordinal) ? string.Create(CultureInfo.InvariantCulture, $", waiting {due.Days} days") : "")}.";

            if (Size(line) > room)
            {
                break;
            }

            said.Add(line);
            room -= Size(line);
            told++;
        }

        if (told < today.Count)
        {
            said.Add($"And {Count(today.Count - told, "more", "more")}.");
        }

        if (closing.Length > 0)
        {
            said.Add(closing);
        }

        return string.Join(' ', said);
    }

    public static int Size(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private static string Count(int count, string one, string many) => string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? one : many)}");
}

/// <summary>A draft as an .eml file that a mail program opens as an unsent message. The app sends nothing: the person sends the message from their own mail program.</summary>
public static class Eml
{
    /// <param name="to">Who the reply goes to: the address in the From header of the message that is answered. Never a Reply-To, which a stranger can point anywhere.</param>
    /// <param name="answered">The Message-ID of the message that is answered, or empty.</param>
    public static string Of(Owner me, Address to, string subject, string body, string answered, IReadOnlyList<string> earlier, DateTimeOffset now)
    {
        var eml = new StringBuilder();
        eml.Append("From: ").Append(Box(new Address(me.Name, me.Email))).Append("\r\n");
        eml.Append("To: ").Append(Box(to)).Append("\r\n");
        eml.Append("Subject: ").Append(Encoded(Threads.Topic(subject, out _).Length == 0 ? "Re:" : $"Re: {Threads.Title(subject)}")).Append("\r\n");
        eml.Append("Date: ").Append(now.ToString("ddd, d MMM yyyy HH:mm:ss", CultureInfo.InvariantCulture)).Append(' ').Append(now.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", "", StringComparison.Ordinal)).Append("\r\n");

        if (IsId(answered))
        {
            eml.Append("In-Reply-To: <").Append(answered).Append(">\r\n");

            // One id to a line, each line after the first begun with a gap, as a long header is written
            eml.Append("References: ").Append(string.Join("\r\n ", earlier.Where(IsId).Reverse().TakeLast(10).Append(answered).Distinct(StringComparer.Ordinal).Select(id => $"<{id}>"))).Append("\r\n");
        }

        // Mail programs open a message with this header as a draft to edit, not as one that was received
        eml.Append("X-Unsent: 1\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n");
        eml.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(body.Replace("\r\n", "\n").Replace("\n", "\r\n")), Base64FormattingOptions.InsertLineBreaks)).Append("\r\n");
        return eml.ToString();
    }

    private static bool IsId(string id) => id.Length is > 0 and <= 200 && id.All(c => c is > ' ' and < (char)127 and not ('<' or '>'));

    /// <summary>Whether an address can be written into the file as its receiver. One that can't is left out, and the page tells the person to add the receiver themselves.</summary>
    public static bool CanAddress(Address address) => Plain(address.Email).Length > 0;

    // An address is written into the header only when it has the plain shape of one: the characters that a plain address may have ("o'brien", "a&b", "x/y"), one @, and a domain of letters, figures, dots and hyphens.
    // None of them can end a line, begin a header or add a second receiver
    private static string Plain(string email)
    {
        var at = email.IndexOf('@');

        if (email.Length > 254 || at <= 0 || at != email.LastIndexOf('@') || at == email.Length - 1)
        {
            return "";
        }

        var (local, domain) = (email[..at], email[(at + 1)..]);
        var isPlain = local.All(c => char.IsAsciiLetterOrDigit(c) || "!#$%&'*+-/=?^_`{|}~.".Contains(c)) && local[0] != '.' && local[^1] != '.' && domain.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-');
        return isPlain ? email : "";
    }

    private static string Box(Address address)
    {
        var email = Plain(address.Email);
        return email.Length == 0 ? "undisclosed-recipients:;" : address.Name.Length == 0 ? email : $"{Encoded(address.Name)} <{email}>";
    }

    // Every header value is written as one encoded word, so no character of it can end the line or begin another header
    private static string Encoded(string value) => $"=?utf-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(Words.Line(value, 120)))}?=";
}
