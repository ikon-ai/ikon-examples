namespace Ikon.App.Platform.Patterns.Examples;

// The inbox is a field on the app class and its channels are wired from Main, so the holder is that
// app class — and it declares the same field twice under two names because the throttle example
// shows the same line with initializers on it.
file sealed class NotificationsExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private sealed record Order(string Id, string CustomerUserId);

    #region example:notification-inbox-profiles
    private sealed record Contact(string? Email, string? Phone, string? TelegramChatId);

    // One row per user in user_contacts (user_id text PRIMARY KEY, email text, phone text, telegram_chat_id text),
    // declared on the app class with [PersonalData("user_contacts", "user_id")] so erasure deletes it.
    // Every instance reads the same row, including the one that runs [Scheduled] methods
    private async Task<Contact?> ContactOfAsync(string userId, CancellationToken ct)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync(ct);
        return await db.QuerySingleOrDefaultAsync<Contact>(new CommandDefinition(
            "SELECT email AS Email, phone AS Phone, telegram_chat_id AS TelegramChatId FROM user_contacts WHERE user_id = @userId",
            new { userId }, cancellationToken: ct));
    }

    // Call it when the person signs in, such as from OnClientJoined, to keep the address current
    private async Task RememberEmailAsync(string userId, string email)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO user_contacts (user_id, email) VALUES (@userId, @email)
            ON CONFLICT (user_id) DO UPDATE SET email = EXCLUDED.email
            """, new { userId, email });
    }
    #endregion

    #region example:notification-inbox-field
    private readonly NotificationInbox _inbox = new(app);
    #endregion

    private async Task WireAsync(string botToken, Order order)
    {
        #region example:notification-inbox-channels
        // In Main(): the platform does not know users' addresses, so each channel takes a resolver,
        // which is awaited on every send and reads the user's row.
        _inbox.Channels.Add(new EmailNotificationChannel(app.Email, async (userId, ct) => (await ContactOfAsync(userId, ct))?.Email));
        _inbox.Channels.Add(new SmsNotificationChannel(app.Telephony, async (userId, ct) => (await ContactOfAsync(userId, ct))?.Phone));
        _inbox.Channels.Add(new TelegramNotificationChannel(botToken, async (userId, ct) => (await ContactOfAsync(userId, ct))?.TelegramChatId));
        // WhatsApp sends from the space's number (`whatsapp` guide). Free text reaches a user only within 24 h
        // of their last message. A template reaches them at any time: this one is whatsapp/order_update.json,
        // and the notification's title and body go into its {{message}} variable.
        _inbox.Channels.Add(new WhatsAppNotificationChannel(app.WhatsApp, async (userId, ct) => (await ContactOfAsync(userId, ct))?.Phone, template: "order_update"));

        // One call. The route says where it goes.
        var outcome = await _inbox.NotifyAsync(order.CustomerUserId,
            new NotificationContent("Order delivered", "Enjoy your meal", Tag: order.Id, LaunchUrl: $"/orders/{order.Id}"),
            kind: "order",
            route: NotificationRoute.Everywhere("email"));          // inbox + every device + email
        #endregion

        Log.Instance.Debug($"{outcome}");
    }
}

file sealed class NotificationThrottleExamples(IApp<SessionIdentity, ClientParameters> app)
{
    #region example:notification-inbox-throttle
    private readonly NotificationInbox _inbox = new(app) { MaxPushPerWindow = 5, PushWindow = TimeSpan.FromMinutes(10) };
    #endregion

    public void Use() => Log.Instance.Debug($"{_inbox}");
}

file sealed class InboxUiExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private readonly NotificationInbox _inbox = new(app);

    public void Render(UIView view)
    {
        #region example:notification-inbox-ui
        view.Badge($"{_inbox.UnreadCount}");              // signed-in user
        foreach (var item in _inbox.Items)                // newest first
        {
            view.Box([Card.Default, "p-3 mb-2"], onClick: async () => { _inbox.MarkRead(item.Id); await app.Navigation.SetPathAsync(item.LaunchUrl ?? "/"); },
                content: row => row.Text([item.Read ? Text.Body : Text.BodyStrong], item.Title));
        }
        #endregion
    }

    private async Task DocNotifyPriorityAsync(string userId)
    {
        #region example:notify-priority
        await _inbox.NotifyAsync(userId, new NotificationContent("Payment failed", "Tap to fix", Priority: NotificationPriority.High), kind: "payment");
        #endregion
    }

    private async Task DocNotifyQuietHoursAsync(string userId)
    {
        #region example:notify-quiet-hours
        _inbox.SetQuietHoursFor(userId, new TimeOnly(21, 0), new TimeOnly(6, 0), "Europe/Helsinki");   // 21:00–06:00 local; without the zone, UTC
        // signed-in form: SetQuietHours(...) / QuietHours; read QuietHoursFor(userId); clear with ClearQuietHoursFor(userId)

        // Quiet hours for email and SMS too, not only push; High priority still goes through.
        var quietEverywhere = NotificationRoute.Default.With("email", "sms") with { QuietHoursApplyToChannels = true };
        await _inbox.NotifyAsync(userId, new NotificationContent("Reminder", "Chapter 3 is due Friday"), route: quietEverywhere);
        #endregion
    }
}

internal sealed partial class AgentGuideExamples
{
    private readonly ClientReactive<bool> _notificationsOn = new(false);

    private void DocNotificationSwitch(UIView view)
    {
        #region example:notification-switch
        // Only a person can allow notifications on their own device, so an agent using the page is refused
        // the switch, and the build requires the section (IKON081)
        view.OnlyHumansCan(what: "allow notifications on their device", content: section =>
            section.Switch(label: "Notifications on this device", value: _notificationsOn.Value, onValueChange: async on =>
            {
                // The first send asks for the permission. Switching off is the app's own choice to stop sending
                _notificationsOn.Value = on && (await app.Notifications.SendToSessionAsync(ReactiveScope.ClientId,
                    new NotificationContent("Notifications on", "You'll hear from us here."))).Permission == NotificationPermission.Granted;
            }));
        #endregion
    }

    private async Task DocNotifyAllDevicesAsync(string userId, DocOrder order)
    {
        #region example:notify-all-devices
        await app.Notifications.SendToUserAsync(userId,
            new NotificationContent("Order delivered", "Enjoy!", Tag: order.Id, LaunchUrl: $"/orders/{order.Id}"),
            NotificationReach.AllDevices);
        #endregion
    }

    private async Task DocNotifyActionsAsync(string userId)
    {
        #region example:notify-actions
        await app.Notifications.SendToUserAsync(userId, new NotificationContent(
            "Ride arriving", "Petri is 2 min away",
            LaunchUrl: "/trip/847",
            Actions: [new NotificationAction("track", "Track", "/trip/847"),
                      new NotificationAction("cancel", "Cancel ride", "/trip/847/cancel")]));
        #endregion
    }

    private async Task DocNotifyManagersAsync(IReadOnlyList<DocOrder> waiting)
    {
        #region example:notify-managers
        int people = await app.Notifications.NotifyManagersAsync(new ManagerNotification(
            $"{waiting.Count} orders wait for a decision",
            "These orders are above the limit the app approves by itself:\n\n"
                + string.Join("\n", waiting.Select(order => $"- Order {order.Id}")),
            Path: "/orders/waiting"));
        #endregion

        Log.Instance.Debug($"{people}");
    }

    private async Task DocNotificationSendingAsync(int sessionId, string userId)
    {
        #region example:notification-sending
        // One connected session — sessionId is an int (e.g. ReactiveScope.ClientId inside a [Function]).
        // SendToSessionAsync returns one result. SendToUserAsync and BroadcastAsync return a list with a row per session.
        NotificationSendResult r = await app.Notifications.SendToSessionAsync(
            sessionId, new NotificationContent("Build finished", "Your app deployed successfully."));
        bool shown = r.Delivered;

        // A user's connected sessions — userId is a string. Falls back to offline push when the user has NO connected session (see below).
        IReadOnlyList<NotificationSendResult> rows = await app.Notifications.SendToUserAsync(userId, new NotificationContent("New message", "Alice replied"));
        bool reached = rows.Any(row => row.Delivered);

        // Everyone currently connected.
        await app.Notifications.BroadcastAsync(new NotificationContent("Maintenance in 5 min"));

        // Read permission state without sending.
        NotificationPermission p = await app.Notifications.GetPermissionAsync(sessionId);
        #endregion

        Log.Instance.Debug($"{shown} {reached} {p}");
    }
}
