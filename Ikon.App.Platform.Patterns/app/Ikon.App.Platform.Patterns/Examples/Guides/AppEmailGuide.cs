namespace Ikon.App.Platform.Patterns.Examples;

// The email guide, as code that compiles. The holder is the one file the guide reads as: its
// shared names are the holder's fields.

file sealed class EmailGuideExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private readonly NotificationInbox _inbox = new(app);
    private ClientProfiles Profiles { get; } = new(app);

    public async Task EveryoneWithARoleAsync()
    {
        #region example:email-role
        // Profiles is a field of the app class: private ClientProfiles Profiles { get; } = new(app);
        // GetAllProfilesAsync throws when the app has more profiles than maxResults
        var profiles = await Profiles.GetAllProfilesAsync(maxResults: 10_000);

        foreach (var referee in profiles.Where(profile => profile.HasRole("referee")))
        {
            await _inbox.NotifyAsync(
                referee.UserId,
                new NotificationContent("Match moved", "Sunday's match starts at 15:00", LaunchUrl: "/matches"),
                route: NotificationRoute.Default.With("email"));
        }
        #endregion
    }

    public async Task SendAsync(byte[] pdfBytes)
    {
        #region example:email-send
        await app.Email.SendAsync(new EmailSendRequest(
            To: "customer@example.com",
            Subject: "Your report is ready",
            HtmlBody: "<p>Find the report attached.</p>",
            TextBody: "Find the report attached.",           // optional plain-text fallback
            ReplyTo: "reports@yourfirm.com",                 // optional; replies go here, not to the From address
            Attachments: [new EmailAttachment("report.pdf", "application/pdf", pdfBytes)],
            Metadata: new Dictionary<string, string> { ["kind"] = "report" }));
        #endregion
    }

    public async Task NewsletterAsync(IReadOnlyList<string> subscribers)
    {
        #region example:email-broadcast
        var result = await app.Email.SendBroadcastAsync(new EmailBroadcastRequest(
            To: subscribers,
            Subject: "October news",
            HtmlBody: "<p>Our autumn menu is out.</p><p><a href=\"{{unsubscribe_url}}\">Stop these emails</a></p>",
            TextBody: "Our autumn menu is out.\n\nStop these emails: {{unsubscribe_url}}"));

        // The result lists every recipient with an outcome. Mail goes to the Queued ones, and none to the Unsubscribed ones
        var queued = result.Recipients.Count(r => r.Outcome == EmailBroadcastOutcome.Queued);
        var unsubscribed = result.Recipients.Where(r => r.Outcome == EmailBroadcastOutcome.Unsubscribed).Select(r => r.To).ToList();
        #endregion

        Log.Instance.Debug($"{queued} {unsubscribed.Count}");
    }

    public async Task FallbackAsync(EmailSendRequest request)
    {
        #region example:email-sender-fallback
        try
        {
            await app.Email.SendAsync(request);
        }
        catch (EmailSenderNotAvailableException)
        {
            // Deliver anyway, from the platform's own address.
            await app.Email.SendAsync(request with { SenderLocalPart = null, SenderDisplayName = null, SenderDomain = null });
        }
        #endregion
    }

    public async Task InboxAsync()
    {
        #region example:email-inbox
        // One page at a time
        var page = await app.Email.GetInboxPageAsync(new InboxQuery { Limit = 50 });

        // Or enumerate across pages; breaking out stops fetching
        await foreach (var summary in app.Email.EnumerateInboxAsync(new InboxQuery()))
        {
            var detail = await app.Email.GetMessageAsync(summary.Id);

            foreach (var attachment in detail.Attachments)
            {
                await using var download = await app.Email.DownloadAttachmentAsync(detail.Id, attachment.Id);
                using var buffer = new MemoryStream();
                await download.Content.CopyToAsync(buffer);

                // The filename is the sender's, so the stored path uses the attachment id
                await app.Files.Private.WriteBytesAsync($"inbox/{detail.Id}/{attachment.Id}", buffer.ToArray(), download.MimeType);
            }

            await app.Email.DeleteAsync(summary.Id);
        }
        #endregion

        Log.Instance.Debug($"{page}");
    }
}
