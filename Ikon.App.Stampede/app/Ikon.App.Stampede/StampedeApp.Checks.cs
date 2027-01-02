/// <summary>The checks that stand between a name somebody typed, or a line an AI wrote, and the big screen.</summary>
public partial class StampedeApp
{
    private static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(8);

    /// <summary>The most names in one check. The language model reads them all in one call, and the moderation model gets one call for each name.</summary>
    private const int NamesAtOnce = 40;

    public sealed class Verdicts
    {
        [Description("One verdict for every name in the list")]
        public List<Verdict> Names { get; set; } = [];
    }

    public sealed class Verdict
    {
        [Description("The number of the name in the list")]
        public int Number { get; set; }

        [Description("True when the name is fit for the big screen, false when it is not")]
        public bool IsFit { get; set; }
    }

    /// <param name="Began">When the person sent it, on this room's clock and on the wall clock, to see whether they deleted their data since.</param>
    private sealed record Asked(string UserId, int Page, string Name, long Began, DateTimeOffset Begun);

    private readonly ConcurrentQueue<Asked> _asked = new();

    /// <summary>When each person joined this herd. A message about a deletion can be lost, and then the mark of the deletion is compared with this.</summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _since = new();

    private readonly RoomNames _roomNames = new();

    /// <summary>Asks a moderation model about a text.</summary>
    /// <returns>Null when the check could not run. What nobody could check is not shown.</returns>
    private async Task<bool?> ModerateAsync(string text, CancellationToken stop)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }], stop).WaitAsync(TimeSpan.FromSeconds(5), stop);

                // An answer without scores has checked nothing, so it is tried again like a check that failed
                return Fitness.IsFit(result.Details.Select(d => (d.OriginalCategory, d.Score))) ?? throw new InvalidDataException("The check answered without scores");
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"Attempt {attempt} to check a text in room {RoomTag} failed: {e.GetType().Name}");

                if (attempt == 2)
                {
                    return null;
                }
            }
        }
    }

    /// <summary>Asks a language model to judge names. A moderation model is made for sentences and misses things in a bare name.</summary>
    /// <returns>For each name: true for fit, false for unfit, null when the model could not be asked or said nothing of the name.</returns>
    private async Task<bool?[]> ReadAsync(IReadOnlyList<string> names, CancellationToken stop)
    {
        try
        {
            var read = await Emerge.Run<Verdicts>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = Script.Reader;
                pass.Command = string.Join("\n", names.Select((name, i) => $"{i}. «{name}»"));
                pass.ReasoningEffort = ReasoningEffort.None;
            }).AsTask().WaitAsync(LongestReading, stop);
            return Fitness.Read(names.Count, read.Names.Select(v => (v.Number, v.IsFit)));
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"Could not read {names.Count} names in room {RoomTag} before showing them: {e.GetType().Name}");
            return new bool?[names.Count];
        }
    }

    private async Task SendNameAsync()
    {
        var (userId, page) = (ReactiveScope.UserId, ReactiveScope.ClientId);
        var name = Names.Clean(_nameDraft.Value);

        if (name.Length == 0)
        {
            throw new UserException("Type a name with letters or numbers.");
        }

        if (_isNaming.Value)
        {
            return;
        }

        lock (_gate)
        {
            if (!_keys.ContainsKey(page) || _show.Herd.Find(userId) is not { } animal)
            {
                throw new UserException("You are not in the herd.");
            }

            if (animal.Name == name)
            {
                return;
            }
        }

        var (began, begun) = (Stopwatch.GetTimestamp(), _keeper.Now);
        _isNaming.Value = true;
        _problem.Value = null;
        _notice.Value = null;

        string? spent;

        try
        {
            // Counted before it is checked, in one step, so that two pages can't both get the last one
            spent = await _keeper.WhyNoNameAsync(userId, _roomNames);
        }
        catch (Exception e)
        {
            // The count did not answer in time or failed. The person can send the name again
            Log.Instance.Warning($"Could not count a name in room {RoomTag}, so it is not checked: {e.GetType().Name}");
            spent = "The name could not be checked right now. Try again in a moment.";
        }

        if (spent != null)
        {
            _isNaming.Value = false;
            throw new UserException(spent);
        }

        _asked.Enqueue(new Asked(userId, page, name, began, begun));
    }

    /// <summary>Checks the names that wait, many in one go, for as long as the room lives.</summary>
    private async Task CheckNamesAsync()
    {
        var stop = app.StoppingToken;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(700));

        while (await timer.WaitForNextTickAsync(stop))
        {
            List<Asked> batch = [];

            while (batch.Count < NamesAtOnce && _asked.TryDequeue(out var asked))
            {
                batch.Add(asked);
            }

            if (batch.Count == 0)
            {
                continue;
            }

            try
            {
                await CheckAsync(batch, stop);
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"Could not check {batch.Count} names in room {RoomTag}: {e.GetType().Name}");
                batch.ForEach(asked => Answer(asked, null, "The name could not be checked right now. Try again in a moment."));
            }
        }
    }

    private async Task CheckAsync(List<Asked> batch, CancellationToken stop)
    {
        var names = batch.Select(a => a.Name).ToList();
        var reading = ReadAsync(names, stop);
        var moderated = await Task.WhenAll(names.Select(name => ModerateAsync(name, stop)));
        var read = await reading;

        // "Delete my data" may have been pressed while the names were checked, here or in another room
        var forgotten = await _keeper.ForgottenSinceAsync(batch.GroupBy(a => a.UserId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Min(a => a.Begun), StringComparer.Ordinal));

        for (var i = 0; i < batch.Count; i++)
        {
            var asked = batch[i];

            if (forgotten.Contains(asked.UserId) || WasForgottenSince(asked.UserId, asked.Began))
            {
                Answer(asked, null, null);
                continue;
            }

            switch (Fitness.Both(moderated[i], read[i]))
            {
                case true:
                    Answer(asked, asked.Name, null);
                    break;
                case false:
                    Answer(asked, null, "That name can't go on the big screen. Choose another one.");
                    break;
                default:
                    // A name that nobody could check is not shown
                    Answer(asked, null, "The name could not be checked right now. Try again in a moment.");
                    break;
            }
        }
    }

    /// <summary>Gives the animal its name when it passed, and tells the person's page how it went.</summary>
    private void Answer(Asked asked, string? name, string? problem)
    {
        List<(int Page, Mine Mine)> told = [];

        lock (_gate)
        {
            // The person may have left, or deleted their data in this room, while the name was checked
            if (name != null && !WasForgottenSince(asked.UserId, asked.Began) && _show.Herd.Find(asked.UserId) is { } animal)
            {
                _show.Herd.Name(animal, name);
                told = [.. _keys.Where(k => k.Value == asked.UserId).Select(k => (k.Key, new Mine(animal.Place, animal.Team, animal.Species, animal.Name, Standing.In)))];
            }
        }

        told.ForEach(t => Tell(t.Page, t.Mine));

        try
        {
            _isNaming.SetFor(asked.Page, false);
            _problem.SetFor(asked.Page, problem);
            _notice.SetFor(asked.Page, name != null ? "Your name is on the big screen." : null);
        }
        catch (Exception e)
        {
            // The page that asked has closed, and nobody waits for the answer
            Log.Instance.Debug($"A page of room {RoomTag} had closed before its name was checked: {e.GetType().Name}");
        }
    }

    /// <summary>A message about a deletion may have been lost, so this reads the marks of the people who are in the herd.</summary>
    private async Task ForgetMissedAsync()
    {
        var forgotten = await _keeper.ForgottenSinceAsync(_since.ToDictionary(StringComparer.Ordinal));

        foreach (var userId in forgotten)
        {
            _since.TryRemove(userId, out _);
            ForgetHere(userId);
        }
    }
}
