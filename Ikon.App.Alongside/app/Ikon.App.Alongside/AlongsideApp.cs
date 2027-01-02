return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a machine and an agent of their own, so nobody hears or sees another person's calls
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

// Deleting an account deletes the person's row: their notes and what they used
[PersonalData("alongside_person", "user_id")]
[App]
public partial class AlongsideApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F0C9B0",
        ["foreground"] = "#2B1C16",
        ["card"] = "#FFF7EE",
        ["card-foreground"] = "#2B1C16",
        ["muted"] = "#F6E3D3",
        ["muted-foreground"] = "#79594A",
        ["border"] = "#E5CBB9",
        ["primary"] = "#C43A20",
        ["primary-foreground"] = "#FFF7EE",
        ["font-sans"] = "Familjen Grotesk",
        ["font-body"] = "Familjen Grotesk",
        ["font-heading"] = "Familjen Grotesk",
        ["text-primary"] = "#2B1C16",
        ["text-secondary"] = "#4A342A",
        ["text-tertiary"] = "#79594A",
        ["text-quaternary"] = "#79594A",
    });

    private Audio Audio { get; } = new(app);

    // The notes were kept here before there was a table. The platform finds them by the name of this file and field, so don't rename either. Notes that are still here move to the table when their person comes back
    private readonly PersistentUserReactive<IReadOnlyList<CaseNote>> _past = new([]);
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

        app.OnClientJoined(async context =>
        {
            _language = context.Locale?.Split('-')[0] switch { "fi" => "Finnish", "de" => "German", _ => "English" };

            // The page doesn't wait for the row. Whoever asks for an answer waits for it, and reads it again if this failed
            _ = OpenAsync().ContinueWith(failed => Log.Instance.Warning($"Reading what is kept of user {UserId} failed: {failed.Exception?.GetBaseException().GetType().Name}"), TaskContinuationOptions.OnlyOnFaulted);
        });

        app.OnClientLeft(async client => Leave(client.SessionId));

        ListenToMicrophones();
        UI.Root([Page.Default], content: Render);
    }
}
