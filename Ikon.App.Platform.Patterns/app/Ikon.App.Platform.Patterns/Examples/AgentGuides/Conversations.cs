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
