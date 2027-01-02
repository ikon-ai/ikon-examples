/// <summary>The challenge: everybody makes the same thing in a minute, and an AI guesses what each lump is.</summary>
public partial class AirhandsApp
{
    private const int LongestGuess = 44;

    private async Task ChallengeAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var studio = StudioOf(client);

        if (RoundRules.WhyNotStart(studio.Round) is { } reason)
        {
            throw new UserException(reason);
        }

        if (await WhyNotAsync(userId, Costly.Guess) is { } enough)
        {
            throw new UserException(enough);
        }

        _problem.Value = null;
        if (studio.StartRound(RandomNumberGenerator.GetInt32(int.MaxValue), DateTimeOffset.UtcNow) == null)
        {
            throw new UserException(RoundRules.WhyNotStart(studio.Round) ?? "There is nobody here to take the challenge.");
        }

        Show(studio);
        // The voice may take seconds to come, and the clock is running
        WickAsync(studio, Wick.One(Wick.Go)).ObserveInBackground();
    }

    private async Task GuessAsync(Studio studio, IReadOnlyDictionary<int, Shape> made)
    {
        var guesses = new Dictionary<int, string>();
        var funniest = -1;
        var remark = "";

        try
        {
            WickAsync(studio, Wick.One(Wick.TimeUp)).ObserveInBackground();
            var seats = made.Keys.Order().ToList();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            limit.CancelAfter(TimeSpan.FromSeconds(30));

            var draft = await Emerge.Run<GuessDraft>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = GuessDraft.Guide;
                pass.Command = $"They were asked to make {studio.Round.Subject}.\n\n" + string.Join("\n\n", seats.Select((seat, k) => $"Lump {k + 1}:\n{made[seat].Picture()}"));
                pass.ReasoningEffort = ReasoningEffort.Low;
            }, limit.Token).AsTask();

            var said = seats.Select((_, k) => draft.Guesses?.FirstOrDefault(g => g.Number == k + 1)?.Guess).Select(g => g is { Length: <= LongestGuess } && !g.Any(char.IsDigit) ? g : null).ToList();
            var fine = await FineLinesAsync([.. said, draft.Remark]);

            for (var k = 0; k < seats.Count; k++)
            {
                if (fine[k].Length > 0)
                {
                    guesses[seats[k]] = fine[k];
                }
            }

            funniest = draft.Funniest >= 1 && draft.Funniest <= seats.Count ? seats[draft.Funniest - 1] : -1;
            remark = fine[^1];
        }
        catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
        {
            // The lumps are shown without guesses
            Log.Instance.Warning($"The lumps of a challenge in room {app.SessionIdentity.Room} were not guessed: {e.Message}");
        }

        studio.ShowGuesses(guesses, funniest);
        Show(studio);
        await WickAsync(studio, guesses.Count == 0 ? Wick.One(Wick.NoGuess) : remark.Length > 0 ? remark : "");
    }

    private IReadOnlyList<AirhandsNodes.Exhibit> ResultsOf(Studio studio, Round round) =>
    [
        .. round.Entries
            .Select(e => (Entry: e, Shape: studio.ShapeOf(e.Seat + 1)))
            .Where(x => x.Shape != null)
            .Select(x => new AirhandsNodes.Exhibit($"seat{x.Entry.Seat}", Convert.ToBase64String(x.Shape!.ToBytes(withHeat: false)), FinishRules.ToJson(Finish.Raw with { Color = Words.HexOf(x.Entry.Seat), Second = "#FFFFFF" }),
                x.Entry.Guess.Length > 0 ? x.Entry.Guess : "No guess", Words.NameOf(x.Entry.Seat), x.Entry.Seat, x.Entry.IsFunniest)),
    ];

    private async Task EndRoundAsync()
    {
        var studio = StudioOf(ReactiveScope.ClientId);
        studio.EndRound();
        studio.Say("");
        Show(studio);
    }

    /// <summary>Keeps the lump somebody made in the challenge.</summary>
    private async Task KeepMineAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var studio = StudioOf(client);

        if (studio.Find(client) is not { Seat: >= 0 } person || studio.Round.Stage != RoundStage.Shown || !studio.Round.Has(person.Seat))
        {
            throw new UserException("You have no lump in this challenge.");
        }

        await KeepAsync(studio, client, userId, person.Seat + 1);
    }
}
