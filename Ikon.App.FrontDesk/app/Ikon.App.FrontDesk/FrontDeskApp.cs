return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a hotel of their own, so nobody hears or sees another person's calls
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

// Deleting an account deletes the person's row: their bookings, the desk's notes and what they used
[PersonalData("frontdesk_guest", "user_id")]
[App]
public partial class FrontDeskApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#26304A",
        ["foreground"] = "#FBF3E4",
        ["card"] = "#FBF3E4",
        ["card-foreground"] = "#2B2A33",
        ["muted"] = "#33405F",
        ["muted-foreground"] = "#B9C0D4",
        ["border"] = "#44516F",
        ["primary"] = "#F6B74A",
        ["primary-foreground"] = "#2B2A33",
        ["destructive"] = "#D9573F",
        ["font-sans"] = "Bricolage Grotesque",
        ["font-body"] = "Bricolage Grotesque",
        ["font-heading"] = "Bricolage Grotesque",
        ["text-primary"] = "#FBF3E4",
        ["text-secondary"] = "#FBF3E4",
        ["text-tertiary"] = "#B9C0D4",
        ["text-quaternary"] = "#B9C0D4",
    });

    private Audio Audio { get; } = new(app);

    // What is kept of a guest was here before there was a table. The platform finds it by the name of this file and field, so don't rename either. It moves to the table when the guest comes back
    private readonly PersistentUserReactive<Guest> _guest = new(Guest.New);
    private readonly Hotel _hotel = new(() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Reception.TimeZone)));

    // The night the hotel is shown on
    private readonly Reactive<DateOnly?> _night = new(null);
    private readonly ClientReactive<string?> _window = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed for user {UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        _hotel.Changed += bookings =>
        {
            var before = Me.Bookings;
            Keep(guest => guest with { Bookings = bookings });

            // Shows the caller what was just booked or moved
            if (bookings.FirstOrDefault(b => !before.Contains(b)) is { } changed)
            {
                _night.Value = changed.Extras.Except(before.FirstOrDefault(b => b.Code == changed.Code)?.Extras ?? changed.Extras).FirstOrDefault()?.Date ?? changed.Arrives;
            }
        };

        app.OnClientJoined(async context =>
        {
            // The page doesn't wait for the row. Whoever calls waits for it, and reads it again if this failed
            _ = OpenAsync().ContinueWith(failed => Log.Instance.Warning($"Reading what is kept of user {UserId} failed: {failed.Exception?.GetBaseException().GetType().Name}"), TaskContinuationOptions.OnlyOnFaulted);
        });

        app.OnClientLeft(async client => Leave(client.SessionId));

        ListenToMicrophones();
        UI.Root([Page.Default], content: Render);
    }

    private static VoiceLanguage LanguageOf(string tag) => Languages.FirstOrDefault(l => l.Tag == tag) ?? VoiceLanguage.English;

    private static readonly IReadOnlyList<VoiceLanguage> Languages = [VoiceLanguage.English, VoiceLanguage.Finnish, VoiceLanguage.German];
}
