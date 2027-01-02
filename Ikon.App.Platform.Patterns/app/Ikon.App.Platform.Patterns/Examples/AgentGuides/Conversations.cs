using Ikon.Agentic.Live;
using Ikon.App;
using Ikon.App.Cells;
using Ikon.Connect.App;
using Ikon.Conversations;

// No namespace, like the app it stands for: inside Ikon.App.*, `Cells` and `Conversations` would name namespaces.

file sealed class ConversationsExamples
{
    private async Task ConnectAsync(string userId, string userName)
    {
        #region example:conversations-connect
        // "app" is the built-in database; "acme" is the app's own id for the organisation
        var identity = new ConversationsIdentity("app", "acme");
        // Once, as the app starts (in Main), before any cell opens
        await ConversationStore.EnsureSchemaAsync("app");

        if (Conversations.TryConnect(identity) is { } conversations
            && Conversations.TryConnectChannel(identity, ConversationsCell.GeneralChannelId) is { } general)
        {
            var me = await conversations.JoinFromProfileAsync(userId, userName);
            await general.PostMessageAsync(me.Id, "Hello");
        }
        #endregion
    }

    private async Task<string> AddGuestAsync(ConversationAgents agents, string secretKey)
    {
        #region example:conversations-guest
        // A member whose thinking is done outside the app, such as a person's own Claude Code
        var identity = new ConversationsIdentity("app", "acme");
        var brain = Brain.Guest(ConversationGuests.Tools(identity, "claude"), "Claude", key: secretKey);
        await agents.AddAsync(ConversationGuests.Member("claude", "Claude", brain));
        // The person adds this address to their agent as an MCP server
        return brain.McpUrl;
        #endregion
    }
}

file sealed class ConversationChannelViewExamples
{
    private readonly IReadOnlyList<ConversationMember> _members =
    [
        new("ann", ConversationMemberKind.Human, "Ann", "#0ea5e9"),
        new("helper", ConversationMemberKind.Agent, "Helper", "#8b5cf6"),
    ];

    private readonly IReadOnlyList<ConversationEvent> _events =
    [
        Said("m1", "ann", "@helper which pool opens first?"),
        new(0, "s1", "acme", ConversationEventKind.ReplyState, "general", "helper", "m1", """{"state":"Answered","agent":"helper"}""", DateTime.UnixEpoch),
        Said("m2", "helper", "The **north pool**, at 07:00."),
        Said("m3", "ann", "@helper and on Sunday?"),
        new(0, "s2", "acme", ConversationEventKind.ReplyState, "general", "helper", "m3", """{"state":"Asked","agent":"helper"}""", DateTime.UnixEpoch),
    ];

    private static ConversationEvent Said(string id, string memberId, string text) =>
        new(0, id, "acme", ConversationEventKind.Message, "general", memberId, null, $$"""{"text":"{{text}}"}""", DateTime.UnixEpoch);

    public void Render(UIView view) => RenderChannel(view, _events, _members);

    #region example:conversations-draw-channel
    // RenderChannel(view, channel.Events.Value, conversations.Members.Value)
    private static void RenderChannel(UIView view, IReadOnlyList<ConversationEvent> events, IReadOnlyList<ConversationMember> members)
    {
        view.ChatLog(["h-[480px] gap-4"], autoScrollKey: events.LastOrDefault()?.Id, content: log =>
        {
            // Edits, reactions and reply states are events too, so draw only the messages people may still read
            foreach (var message in events.Where(e => e.Kind == ConversationEventKind.Message
                && !e.IsDeleted(events) && !e.IsHidden(events) && !e.IsRedacted()))
            {
                var author = members.FirstOrDefault(member => member.Id == message.ActorId);

                log.Column(["gap-1"], key: message.Id, content: item =>
                {
                    var isAI = author is { IsAI: true };
                    var name = $"{author?.Name ?? "Member"}{(isAI ? " (AI)" : "")}";
                    item.Text([Text.Caption], $"{name}, {item.ViewerTime(message.Ts)}");

                    // An AI member writes Markdown; a person's text is shown as they typed it
                    if (isAI)
                    {
                        item.Markdown(message.EffectiveText(events));
                    }
                    else
                    {
                        item.Text([Text.Body], message.EffectiveText(events));
                    }

                    // Null when no AI member has read the message
                    var state = message.ReplyStateOf(events) switch
                    {
                        nameof(ReplyState.Asked) or nameof(ReplyState.Steered) => "Waiting for an answer",
                        nameof(ReplyState.Unanswered) => "Not answered. Ask again.",
                        nameof(ReplyState.Stopped) => "Stopped",
                        _ => null,
                    };

                    if (state is not null)
                    {
                        item.Text([Text.Caption], state);
                    }
                });
            }
        });
    }
    #endregion
}

#region example:conversations-subscriber
// The app's one subscriber: ConversationsCell hands it every event of the organisation, in order
[RegisterAll]
[Cell]
public sealed class ChatEvents : IConversationEventSubscriber
{
    private readonly ConversationAgents _agents;
    private readonly Task _added;

    public ChatEvents(ICell<ConversationsIdentity> cell)
    {
        _agents = new ConversationAgents(cell.Identity,
            new ConversationAgentsOptions(Classifier: new TurnClassifier(new Decider(DecisionModel.Eevo14))));
        _added = _agents.AddAsync(new ConversationAgent("helper", "Helper",
            new Persona("helper", "You help the team.", [], new Reasoning()), Mention: "@helper"));
    }

    public async Task OnConversationEventAsync(ConversationEvent ev)
    {
        // Send a push notification or mirror the event here, then let the agents hear it
        await _added;
        await _agents.OnEventAsync(ev);
    }
}
#endregion
