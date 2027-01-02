/// <summary>A sender or a receiver, exactly as the header has it.</summary>
/// <param name="Name">The display name, which the sender chose freely. Empty when the header has none.</param>
/// <param name="Email">The address between the angle brackets, in small letters.</param>
public sealed record Address(string Name, string Email)
{
    [JsonIgnore]
    public string Domain => Email.LastIndexOf('@') is >= 0 and var at ? Email[(at + 1)..] : "";

    /// <summary>What to call them in a line of text: the display name, or the part of the address before the @.</summary>
    [JsonIgnore]
    public string Label => Name.Length > 0 ? Name : Email.Split('@')[0];
}

/// <summary>Whose mailbox it is: the person's name and every address that is theirs. Mail to any of the addresses is mail to them, and mail from any of them is their own.</summary>
/// <param name="Emails">The main address first. Empty while nobody has said whose mail it is: then every message is taken as sent to the person, and none as written by them.</param>
public sealed record Owner(string Name, IReadOnlyList<string> Emails)
{
    public static Owner Unknown { get; } = new("", []);

    [JsonIgnore]
    public string Email => Emails.Count > 0 ? Emails[0] : "";

    [JsonIgnore]
    public bool IsKnown => Emails.Count > 0;

    public bool Is(string email) => Emails.Any(mine => Senders.IsSame(email, mine));

    public static implicit operator Owner(Address address) => new(address.Name, address.Email.Length > 0 ? [address.Email] : []);
}

/// <summary>A file that came with a message. It is never opened: its name and kind are read from the headers of its part, and its size is worked out from the length of the part.</summary>
public sealed record Attachment(string Name, string Kind, long Bytes);

/// <summary>A link in a message. It is never followed: the app shows where it leads as text.</summary>
/// <param name="Shown">What the message shows the reader.</param>
/// <param name="Host">The site that it really leads to.</param>
/// <param name="IsDisguised">The shown text names another site than the one it leads to.</param>
public sealed record Link(string Shown, string Host, bool IsDisguised);

/// <summary>One message of a mailbox, as far as the app keeps it.</summary>
/// <param name="Id">Its Message-ID, or empty.</param>
/// <param name="Refs">The ids of the messages it answers: In-Reply-To first, then References from the newest.</param>
/// <param name="Date">When it arrived: the time that the receiving server wrote, else the sender's Date header. Never later than the moment it was added.</param>
/// <param name="Text">The words that the sender wrote in this message: quoted earlier messages and the signature are taken out by code. Mail that the sender forwards stands under a line "Forwarded:".</param>
/// <param name="IsBulk">Its headers say that a program sent it to many: a list, a newsletter, bulk mail.</param>
/// <param name="IsRobot">Its headers or its sender's address say that a program sent it: an automatic reply, a notification, "no-reply".</param>
/// <param name="IsCut">Its text was longer than a message's text may be, and the rest was left out.</param>
/// <param name="IsList">It came through a list that people write to and read (it has a List-Post header).</param>
/// <param name="IsAutoReply">Its headers say that it is an automatic answer or a delivery notice: an out-of-office reply, a bounce. It answers nothing.</param>
/// <param name="IsNoReply">The sender's address is one that a program sends from and nobody reads: "no-reply", "notifications".</param>
/// <param name="IsArrived">It came in through another mail server and has no mark of the folder of sent mail. A message that names the owner as its sender and arrived like this is not counted as the owner's own.</param>
/// <param name="IsMixed">It has a plain part and a formatted part that say different things. The formatted one, which mail programs show, was read.</param>
/// <param name="IsTrimmed">Earlier mail that was quoted under it was left out.</param>
/// <param name="DeliveredTo">The address that the receiving server delivered it to, or empty.</param>
public sealed record Message(
    string Id,
    IReadOnlyList<string> Refs,
    Address From,
    Address? ReplyTo,
    IReadOnlyList<Address> To,
    IReadOnlyList<Address> Cc,
    string Subject,
    DateTimeOffset? Date,
    string Text,
    IReadOnlyList<Attachment> Attachments,
    IReadOnlyList<Link> Links,
    bool IsBulk,
    bool IsRobot,
    bool IsCut,
    bool IsList = false,
    bool IsAutoReply = false,
    bool IsNoReply = false,
    bool IsArrived = false,
    bool IsMixed = false,
    bool IsTrimmed = false,
    string DeliveredTo = "");

/// <summary>A mailbox as it was read.</summary>
/// <param name="Skipped">Messages that were left out because they could not be read or broke a limit, each kind of reason once with its count.</param>
/// <param name="LeftOut">How many messages the mailbox had beyond the most that are read. The newest are the ones that are kept.</param>
public sealed record Mailbox(IReadOnlyList<Message> Messages, IReadOnlyDictionary<string, int> Skipped, int LeftOut)
{
    public bool IsCut => LeftOut > 0;
}

/// <summary>How much of a mailbox is read. A message whose headers are too long, or whose parts are too many or nested too deep, is left out and counted. A mailbox with too many bytes is refused. Past any other limit, the rest is not read or not kept.</summary>
public sealed record MailLimits(
    long Bytes = 20 * 1024 * 1024,
    int Messages = 500,
    int Threads = 150,
    int HeaderBytes = 64 * 1024,
    int HeaderLine = 4000,
    int Headers = 400,
    int Depth = 6,
    int Parts = 40,
    int TextBytes = 1024 * 1024,
    int TextChars = 12_000,
    int Addresses = 40,
    int Refs = 60,
    int Attachments = 20,
    int Links = 40,
    int PasteChars = 200_000)
{
    public static MailLimits Usual { get; } = new();
}

/// <summary>A mailbox that the app refuses, with a reason that its owner can read. The reason never holds a word of the mail.</summary>
public sealed class MailException(string message) : Exception(message);
