/// <summary>One conversation as the desk shows it: where it was put, why, and its draft after the check.</summary>
/// <param name="Why">One sentence of why it is in its lane: the rule's when code decided or overruled, else the model's when it passed the check, else code's own.</param>
/// <param name="IsWhyByAi">The sentence of why is the model's.</param>
/// <param name="Lines">The draft, sentence by sentence. Empty when the lane needs no reply or no model has read the conversation.</param>
public sealed record Settled(Facts Facts, Placed Placed, string Why, bool IsWhyByAi, IReadOnlyList<Line> Lines)
{
    public int Struck => Lines.Count(l => l.Struck != null);
}

/// <summary>From a model's reply to what the person sees. The model's words pass through here and nowhere else.</summary>
public static class Desk
{
    /// <param name="asOf">The moment that waits are counted to, in the person's time zone: its date is "today".</param>
    /// <param name="reply">What the model said, or null when it was not asked or its reply could not be read.</param>
    /// <param name="note">What the person typed for this reply.</param>
    /// <param name="moved">The lane that the person put it in themselves, or null.</param>
    /// <param name="isLifted">The person lifted the flag on it.</param>
    public static Settled Settle(Chain chain, Owner me, Familiar known, DateTimeOffset asOf, Reply? reply, string note = "", Lane? moved = null, bool isLifted = false)
    {
        var facts = Facts.Of(chain, me, known, asOf, isLifted);
        var today = DateOnly.FromDateTime(asOf.DateTime);
        var placed = Sorting.Place(facts, reply is { IsReadable: true } ? reply.Lane : null, today);
        var source = new Source(chain, me, note, asOf);
        var (why, isByAi) = (placed.Rule ?? "", false);

        if (placed.Rule == null)
        {
            (why, isByAi) = reply != null && Check.Reason(reply.Why, source) is { } reason ? (reason, true) : (placed.By == "ai" ? Unsaid(placed.Lane, facts, today) : Sorting.Why(facts, today), false);
        }

        if (moved is { } lane && lane != placed.Lane)
        {
            placed = new Placed(lane, "you", null);
            (why, isByAi) = ("You put it here.", false);
        }

        // A conversation that code flagged gets no draft, wherever it is put: nobody should answer a look-alike before they have looked
        var isAnswered = placed.Lane is Lane.Today or Lane.Week && facts.Suspicion == null && facts.Waiting == Waiting.OnYou;
        return new Settled(facts, placed, why, isByAi, isAnswered && reply != null ? Check.Of(reply.Sentences, source) : []);
    }

    /// <summary>What the desk shows of a conversation whose facts could not be worked out: it waits on the person, in a lane that is looked at, and says so.</summary>
    public static Settled Unsettled(Chain chain) =>
        new(new Facts(Waiting.OnYou, 0, false, null, false, false, false, null, [], [], null, chain.Messages.Count, 0, 0), new Placed(Lane.Week, "code", "Clear Desk could not work out the facts of this conversation. Read it yourself."), "Clear Desk could not work out the facts of this conversation. Read it yourself.", false, []);

    // Why a conversation is where the model put it, when the model's own sentence did not pass the check
    private static string Unsaid(Lane lane, Facts facts, DateOnly today) => lane switch
    {
        Lane.Waiting => "The AI read this conversation as waiting on the other side.",
        Lane.Info => "The AI read this conversation as something to know, with nothing to answer.",
        Lane.None => "The AI read this conversation as needing no reply.",
        _ => Sorting.Why(facts, today),
    };

    /// <summary>The message that a reply answers: the newest one that a person other than the mailbox's owner wrote. In a discussion on a list, that is a message of the list. Null when there is none.
    /// An automatic reply is never answered. Neither is somebody who answered into the conversation from outside it, while a person who was in it still waits:
    /// anybody who has seen a message's id can write into its conversation, and the reply with the customer's figures should not go to them.</summary>
    public static Message? Answered(Chain chain, Owner me)
    {
        var (people, domains) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
        Message? inside = null;
        Message? person = null;
        Message? other = null;

        foreach (var message in chain.Messages)
        {
            if (!Senders.IsOwn(message, me))
            {
                if (!message.IsBulk && !message.IsRobot)
                {
                    person = message;

                    // In the conversation: named in an earlier message, from the company of somebody who was, or the one who began it
                    inside = people.Count == 0 || people.Contains(message.From.Email) || domains.Contains(message.From.Domain) ? message : inside;
                }

                other = message.IsAutoReply || message.IsNoReply ? other : message;
            }

            foreach (var address in message.To.Concat(message.Cc).Append(message.From).Where(a => a.Email.Length > 0 && !me.Is(a.Email)))
            {
                people.Add(address.Email);
                domains.Add(address.Domain);
            }
        }

        return inside ?? person ?? other;
    }

    /// <summary>The pick that holds for a choice of a draft: what the person pressed, else "yes" when their note says it, else none.</summary>
    public static string? Pick(Line line, string? pressed) => line.Choice == null ? null : pressed ?? (line.Choice.IsYes ? "yes" : null);

    /// <summary>A short mark of a sentence, sent with a press on it, so that a press that was meant for an earlier draft's sentence is not taken for this one's.</summary>
    public static string Mark(string sentence) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sentence)))[..8].ToLowerInvariant();
}
