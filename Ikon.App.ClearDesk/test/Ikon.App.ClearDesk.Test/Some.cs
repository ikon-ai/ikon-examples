/// <summary>Mail for the tests: one person's mailbox, and the people who write to her.</summary>
public static class Some
{
    public static readonly Address Me = new("Ingrid Solvang", "ingrid.solvang@tessaly.example");
    public static readonly Address Jonas = new("Jonas Kessler", "jonas.kessler@kessler-reefer.example");
    public static readonly Address Priya = new("Priya Nair", "priya.nair@marlow-finch.example");

    /// <summary>The morning that the sample mailbox is sorted on.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 12, 8, 30, 0, TimeSpan.FromHours(1));

    public static readonly Familiar Known = new HashSet<string>(["tessaly.example", "kessler-reefer.example", "marlow-finch.example"]);

    private static int _next;

    /// <param name="daysAgo">How many days before <see cref="Now"/> it was sent.</param>
    public static Message Mail(Address from, string text, double daysAgo = 1, string subject = "Invoice 2026-1187", Address[]? to = null, Address[]? cc = null, bool isBulk = false, bool isRobot = false, string? id = null, string[]? refs = null,
        Link[]? links = null, Address? replyTo = null, bool isAutoReply = false, bool isList = false, bool isNoReply = false, bool isArrived = false) =>
        new(id ?? $"m{Interlocked.Increment(ref _next)}@test.example", refs ?? [], from, replyTo, to ?? [Senders.IsSame(from.Email, Me.Email) ? Jonas : Me], cc ?? [], subject, Now.AddDays(-daysAgo), text, [], links ?? [], isBulk, isRobot || isAutoReply || isNoReply, false,
            IsList: isList, IsAutoReply: isAutoReply, IsNoReply: isNoReply, IsArrived: isArrived);

    public static Chain Chain(params Message[] messages) => new(Threads.Title(messages[0].Subject), messages);

    public static Facts Facts(params Message[] messages) => global::Facts.Of(Chain(messages), Me, Known, Now);

    public static Reply Reply(Lane lane, params string[] sentences) => new(lane, "They ask for an answer.", sentences);

    /// <summary>The sample mailbox, read by the app's own code.</summary>
    public static Mailbox Sample() => Mime.Read([File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", "tessaly.mbox"))]);

    /// <summary>One message as a file, with the headers given and the body after an empty line.</summary>
    public static byte[] Eml(string headers, string body) => Encoding.UTF8.GetBytes($"From: Jonas Kessler <jonas.kessler@kessler-reefer.example>\nTo: ingrid.solvang@tessaly.example\nSubject: Test\nDate: Mon, 9 Nov 2026 09:14:00 +0100\n{headers}\n\n{body}".Replace("\n\n\n", "\n\n"));
}
