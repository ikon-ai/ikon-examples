/// <summary>Where a report stands with its approver, and who may do what about it. An approval is for one fingerprint of the figures: a report that changes afterwards needs a new one.</summary>
public static class Approval
{
    public const string Draft = "draft";
    public const string Sent = "sent";
    public const string Approved = "approved";
    public const string Returned = "returned";
    public const string Changed = "changed";

    public const int LongestNote = 140;

    /// <param name="sent">The fingerprint (<see cref="Report.Digest"/>) of the report as it was sent, or null when it has no link.</param>
    /// <param name="decision">"approved", "returned" or null.</param>
    /// <param name="now">The fingerprint of the report as it is.</param>
    public static string State(string? sent, string? decision, string now) =>
        sent == null ? Draft
        : sent != now ? Changed
        : decision switch { Approved => Approved, Returned => Returned, _ => Sent };

    /// <summary>Whether sending writes anything. A report that is as it was sent keeps its link as it is, except one that was sent back: sending it again asks the approver again.</summary>
    public static bool IsSendNeeded(string? sent, string? decision, string now) => State(sent, decision, now) is Draft or Changed or Returned;

    /// <param name="phases">The phase of each receipt in the report: "reading", "read", "failed" or "not".</param>
    /// <returns>Why the report is not sent, or null. A report goes out whole: a receipt that was not read would be missing from it without a word.</returns>
    public static string? WhyNotSend(IReadOnlyCollection<string> phases) =>
        phases.Contains("reading") ? "Wait until every receipt is read."
        : phases.Contains("failed") || phases.Contains("not") ? "A receipt in this report was not read. Read it again or remove it, then send the report."
        : phases.Count == 0 ? "There is no receipt in this report yet."
        : null;

    /// <summary>One line, without line breaks or runs of spaces.</summary>
    public static string Tidy(string? note) => string.Join(' ', (note ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <param name="ownerId">Who sent the report.</param>
    /// <param name="me">Who decides.</param>
    /// <param name="decision">What was decided before, or empty.</param>
    /// <param name="seen">The fingerprint (<see cref="Stored.Print"/>) of the report the decision was made for: the one the page showed when the button was pressed.</param>
    /// <param name="held">The fingerprint of the report the link has now.</param>
    /// <param name="note">The approver's line, tidied.</param>
    /// <returns>Why the decision is not taken, or null.</returns>
    public static string? WhyNotDecide(string ownerId, string me, string decision, string seen, string held, bool isApproved, string note) =>
        ownerId == me ? "This is your own report. Send the link to your approver."
        : decision.Length > 0 ? "This report has been decided already."
        : seen != held ? "This report was sent again while you had it open. Look at it again, then decide."
        : note.Length > LongestNote ? string.Create(CultureInfo.InvariantCulture, $"Write one line of at most {LongestNote} characters.")
        : !isApproved && note.Length == 0 ? "Say in one line what should change."
        : null;
}
