return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a shelf of their own
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Figure">The figure a shared link opens.</param>
public record ClientParameters(string? Figure = null);

// Deleting an account deletes its figures, its links and its counts. EraseUserDataAsync runs then too, for what these lines can't do
[PersonalData("golem_figure", "user_id")]
[PersonalData("golem_link", "user_id")]
[PersonalData("golem_use", "user_id")]
[App]
public partial class GolemApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F4ECDC",
        ["foreground"] = "#2B2320",
        ["card"] = "#FFFBF2",
        ["muted"] = "#EADFCB",
        ["muted-foreground"] = "#6B5C50",
        ["border"] = "#D9C9B0",
        ["primary"] = "#2B2320",
        ["primary-foreground"] = "#FFFBF2",
        ["destructive"] = "#B23A24",
        ["font-sans"] = "Figtree",
        ["font-body"] = "Figtree",
        ["font-heading"] = "Figtree",
        ["text-primary"] = "#2B2320",
        ["text-secondary"] = "#2B2320",
        ["text-tertiary"] = "#6B5C50",
        ["text-quaternary"] = "#6B5C50",
    });

    private Audio Audio { get; } = new(app);

    private readonly VisemeAnalyzer _lips = new();

    // Where shelves were kept before they had a table. A shelf that is still here moves to the table when its person comes
    [ServerOnly]
    private readonly PersistentUserReactive<IReadOnlyList<Figure>> _shelf = new([]);

    // The figure on the table of one window. Without an id it is raw clay, or a figure that is being made
    [ServerOnly]
    private readonly ClientReactive<Figure> _figure = new(Figure.Raw);
    private readonly ClientReactive<Act> _act = new(new Act());
    private readonly ClientReactive<string> _said = new("");
    private readonly ClientReactive<bool> _making = new(false);
    private readonly ClientReactive<bool> _thinking = new(false);
    private readonly ClientReactive<bool> _listening = new(false);
    private readonly ClientReactive<string?> _problem = new(null);

    // A message to the person that is not about an error, such as that the day's limit is used up
    private readonly ClientReactive<string?> _note = new(null);

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _note.Value = refused.Message;
                return;
            }

            // Only the kind of failure: the text of one from an AI service could hold what the person typed
            Log.Instance.Error($"A press failed for user {UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        await new Store(app).CreateTablesAsync();

        app.OnClientJoined(async (context, parameters) =>
        {
            await ArriveAsync();

            if (parameters.Figure != null)
            {
                await VisitAsync(context.ClientSessionId, parameters.Figure);
            }
        });

        UI.Root([Page.Default], content: Render);
    }

    private void Play(int client, Mood mood, Gesture gesture) => _act.SetFor(client, new Act(mood, gesture, _act.ValueFor(client).Beat + 1));

    private void Open(Figure figure)
    {
        Hush();
        _figure.Value = figure;
        _visiting.Value = null;
        _said.Value = "";
        _problem.Value = null;
        _note.Value = null;
        Play(ReactiveScope.ClientId, figure.Id.Length > 0 ? Mood.Happy : Mood.Calm, figure.Id.Length > 0 ? Gesture.Wave : Gesture.None);
    }

    private void Hush() => Audio.Stop(MediaTargets.To([ReactiveScope.ClientId]), "speech");

    private void Speak(int client, Figure figure, string words)
    {
        _said.SetFor(client, words);

        var line = Audio.Speak(MediaTargets.To([client]), words, new SpeechOptions
        {
            Model = SpeechGeneratorModel.Gemini38FlashLiteTts,
            Voice = figure.Voice.ToString(),
            Instructions = figure.VoiceHow,
        }, new PlayOptions { Analyzers = [_lips] });

        _ = Task.Run(async () =>
        {
            if (await line.Completion == AudioPlaybackOutcome.Failed)
            {
                // The words are on the screen, so the talk goes on without the voice
                Log.Instance.Warning($"Figure {figure.Id} of user {UserId} could not speak: {line.Error?.GetType().Name}");
            }
        });
    }

    /// <summary>The browser's picture of the figure on its table, for the shelf. Nobody else gets it, and the check before a link draws its own.</summary>
    private async Task OnPictureAsync(PictureData data)
    {
        if (Sharing.Picture(data.Picture) != null && data.Who.Length > 0 && _figure.Value.Id == data.Who)
        {
            await KeepAsync(ReactiveScope.ClientId, data.Who, figure => figure with { Picture = data.Picture, IsPictureOld = false });
        }
    }
}
