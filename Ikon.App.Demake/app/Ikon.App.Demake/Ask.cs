namespace Ikon.App.Demake;

/// <summary>
/// The ASK status register. Poll it every frame like the pads: a query moves
/// the chip Idle → Busy → Replying (bytes arrive in <see cref="Chip.Reply"/>
/// over the reply bus) → Done, where the reply persists until the next query.
/// Failed is a query that did not come back — a cart must render something for
/// it. The chip settles for a second after Done or Failed before it accepts
/// another query.
/// </summary>
public enum AskStatus
{
    Idle,
    Busy,
    Replying,
    Done,
    Failed
}

/// <summary>
/// One query as the registers hold it: the persona page, the question, and the
/// options when the query is a Choose. ASK keeps nothing between queries — every
/// one is self-contained by design, and a cart that wants continuity writes the
/// prior state back into the question itself.
/// </summary>
internal sealed record AskCall(string Persona, string Question, string[]? Options);

/// <summary>
/// What came back into reply RAM. For a Choose, Text is the chosen option's own
/// text so a cart can print or speak it directly. Failed raises
/// <see cref="AskStatus.Failed"/> on the status register.
/// </summary>
internal sealed record AskResult(string Text, int Choice, bool Failed);

/// <summary>The structured reply for a free query: the text, nothing else.</summary>
public record AskReply(string Text);

/// <summary>The structured reply for a Choose: the picked option index.</summary>
public record AskPick(int Index);
