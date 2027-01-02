/// <summary>Where cases come from: two that are ready, those written before, and a new one that is written while people play.</summary>
public partial class AlibiApp
{
    /// <summary>The cases in private/ready, in the order in which they are played. Each has a file for every language.</summary>
    private static readonly string[] ReadyCases = ["cake", "llamas"];

    private const LLMModel Writer = LLMModel.Gemini38Flash;

    // Takes over when the writer is late or its case is refused twice
    private const LLMModel SecondWriter = LLMModel.Claude55Sonnet;
    private const ImageGeneratorModel Illustrator = ImageGeneratorModel.Flux31Image;

    // Takes over when the illustrator is late, busy or refuses
    private const ImageGeneratorModel SecondIllustrator = ImageGeneratorModel.Seedream55;
    private const int WritingTries = 4;
    private const int MostRemembered = 200;

    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan LongestDrawing = TimeSpan.FromSeconds(45);

    private readonly SemaphoreSlim _opening = new(1);

    // Each room has one case written, so that there are more of them for everybody
    private bool _hasWritten;

    private static JsonSerializerOptions Json { get; } = new() { Converters = { new JsonStringEnumConverter() }, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string FolderOf(string language) => $"cases/{language}";

    [GeneratedRegex("^([a-z]{2})-([a-z0-9]{3,32})$")]
    private static partial Regex CaseId();

    private async Task<Case?> ReadCaseAsync(string id)
    {
        if (CaseId().Match(id) is not { Success: true } parts)
        {
            return null;
        }

        var (language, name) = (parts.Groups[1].Value, parts.Groups[2].Value);
        return ReadyCases.Contains(name) ? await ReadReadyAsync(name, language) : await ReadAsync($"{FolderOf(language)}/{name}.json");
    }

    private async Task<Case> ReadReadyAsync(string name, string language) =>
        await ReadAsync($"ready/{name}/{Languages.Find(language).Code}.json") ?? throw new InvalidOperationException($"The case {name} has no file in {language}");

    private async Task<Case?> ReadAsync(string path) =>
        await app.Files.Private.ExistsAsync(path) ? JsonSerializer.Deserialize<Case>(await app.Files.Private.ReadTextAsync(path), Json) : null;

    /// <summary>A case that nobody here has played: a ready one first, and then one that was written for somebody else.</summary>
    private async Task<Case?> FindCaseAsync(string language)
    {
        var played = _detectives.Value.SelectMany(d => MineOf(d.Id).Played).ToHashSet();

        if (ReadyCases.FirstOrDefault(name => !played.Contains(name)) is { } ready)
        {
            return await ReadReadyAsync(ready, language);
        }

        var kept = (await app.Files.Private.ListAsync(FolderOf(language))).Select(f => Path.GetFileNameWithoutExtension(f.Path)).Where(name => !played.Contains(name)).ToList();
        return kept.Count == 0 ? null : await ReadAsync($"{FolderOf(language)}/{kept[Random.Shared.Next(kept.Count)]}.json");
    }

    private async Task OpenAsync(Case next)
    {
        var picture = next.Picture.Length > 0 ? await app.Files.Public.GetUrlAsync(next.Picture) : "";

        lock (_gate)
        {
            _run.Cancel();
            Audio.Stop(MediaTargets.Everyone, NarratorSlot);

            for (var who = 0; who < _talks.Value.Count; who++)
            {
                Audio.Stop(MediaTargets.Everyone, SlotOf(who));
            }

            _run = new CancellationTokenSource();
            _memories.Clear();
            _answers.Clear();
            _confessions.Clear();
            _talks.Value = [.. next.Suspects.Select(_ => new Talk())];
            _moment.Value = null;
            _hint.Value = null;
            _picture.Value = picture;
            _play.Value = new Play(next);
        }

        foreach (var client in app.Clients)
        {
            _chosen.SetFor(client.SessionId, next.Suspects.Count / 2);
            _lifted.SetFor(client.SessionId, null);
            _held.SetFor(client.SessionId, null);
            _asked.SetFor(client.SessionId, "");
            _isNaming.SetFor(client.SessionId, false);
            _problem.SetFor(client.SessionId, null);
        }
    }

    /// <summary>The next case. It is there already, unless somebody solves one faster than another can be written.</summary>
    private async Task NextAsync()
    {
        if (!_play.Value!.IsOver)
        {
            return;
        }

        var (client, user) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        await _opening.WaitAsync();

        try
        {
            // Somebody else may have pressed at the same moment
            if (_play.Value is not { IsOver: true } play)
            {
                return;
            }

            if (await FindCaseAsync(_language.Value) is { } next)
            {
                await OpenAsync(next);
                return;
            }

            // Nothing new can be had now, so the ready ones come round again
            if (!_isWriting.Value && AllowanceOf(MineOf(user)).WhyNotWrite() is { } reason)
            {
                await OpenAsync(await ReadReadyAsync(ReadyCases[play.Case.Id.EndsWith(ReadyCases[0], StringComparison.Ordinal) ? 1 : 0], _language.Value));
                _problem.SetFor(client, reason);
                return;
            }
        }
        finally
        {
            _opening.Release();
        }

        _isWaiting.Value = true;
        WriteNext(user);
    }

    /// <summary>Changes the language of a case that nobody has begun, and of those after it.</summary>
    private async Task SpeakAsync(string code)
    {
        _language.Value = Languages.Find(code).Code;

        if (_play.Value is { Questions: 0, Board.Count: 0 } play && CaseId().Match(play.Case.Id) is { Success: true } id && ReadyCases.Contains(id.Groups[2].Value))
        {
            await OpenAsync(await ReadReadyAsync(id.Groups[2].Value, _language.Value));
        }
    }

    /// <summary>Runs with the first question, when it is clear that somebody plays.</summary>
    /// <param name="user">Who asked it.</param>
    private void Began(Play play, string user)
    {
        RememberPlayed(play);
        PrepareNextAsync(user).ObserveInBackground();
        PrepareConfessionsAsync(play.Case, _run.Token).ObserveInBackground();
    }

    private void RememberPlayed(Play play)
    {
        var name = CaseId().Match(play.Case.Id).Groups[2].Value;

        lock (_gate)
        {
            // The play as it is now, because somebody may have deleted their data since the caller read it
            foreach (var user in Rules.WhoRemembers(_play.Value ?? play, _detectives.Value.Select(d => d.Id)))
            {
                var mine = MineOf(user);
                _mine.SetFor(user, mine with { Played = [.. mine.Played.Where(p => p != name).TakeLast(MostRemembered), name] });
            }
        }
    }

    /// <summary>"Delete my data": the cases the person has played and what they asked here. Only today's count stays, or deleting would lift the limit.</summary>
    private void DeleteMine()
    {
        var user = ReactiveScope.UserId;
        var name = NameOf(user);

        lock (_gate)
        {
            var mine = MineOf(user);
            _mine.SetFor(user, mine with { Played = [] });

            // The case that is on would otherwise be kept for them again when it ends
            if (_play.Value is { } play)
            {
                _play.Value = Rules.Forget(play, user);
            }

            _talks.Value = [.. _talks.Value.Select(t => t.By == name ? t with { Question = "" } : t)];

            foreach (var who in _memories.Keys)
            {
                _memories[who] = [.. _memories[who].Where(m => m.By != user)];
            }
        }

        _askedAt.TryRemove(user, out _);
        _asked.Value = "";
        _draft.Value = "";
    }

    private async Task PrepareNextAsync(string user)
    {
        if (await FindCaseAsync(_language.Value) == null || !_hasWritten)
        {
            WriteNext(user);
        }
    }

    /// <param name="user">Whose day the new case counts for.</param>
    private void WriteNext(string user)
    {
        lock (_gate)
        {
            if (_isWriting.Value || AllowanceOf(MineOf(user)).WhyNotWrite() != null)
            {
                return;
            }

            Use(user, a => a.WhyNotWrite(), a => a.Write());
            _isWriting.Value = true;
            _hasWritten = true;
        }

        // WriteAsync catches what goes wrong itself
        _ = Task.Run(() => WriteAsync(_language.Value, Random.Shared.Next(3, 6)));
    }

    /// <summary>Writes a case and keeps it for everybody. The plot is made and proved here, and the AI gives it people and words.</summary>
    private async Task WriteAsync(string language, int people)
    {
        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(5), "writing the next case");
            var clock = Stopwatch.StartNew();
            var name = RandomNumberGenerator.GetHexString(16, lowercase: true);
            var plot = Plotter.Make(people, Random.Shared);
            var (draft, times) = await DraftAsync(plot, Languages.Find(language).Name, name);
            var next = draft.Write($"{language}-{name}", language, plot, times, Random.Shared);
            var written = clock.Elapsed.TotalSeconds;
            next = next with { Picture = await DrawRoomAsync(draft.Room, name) };
            await app.Files.Private.WriteTextAsync($"{FolderOf(language)}/{name}.json", JsonSerializer.Serialize(next, Json), "application/json");
            Log.Instance.Info($"Wrote case {next.Id} with {people} suspects in {clock.Elapsed.TotalSeconds:0.0} s, its words in {written:0.0} s");

            if (_isWaiting.Value)
            {
                await OpenAsync(next);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"No new case was written in room {app.SessionIdentity.Room}: {e}");
        }
        finally
        {
            _isWriting.Value = false;
            _isWaiting.Value = false;
        }
    }

    private async Task<(Draft Draft, IReadOnlyList<string> Times)> DraftAsync(Plot plot, string language, string name)
    {
        var first = Random.Shared.Next(1, 9) * 60;
        IReadOnlyList<string> times = [.. Enumerable.Range(0, Plot.Times).Select(t => first + t * 30).Select(m => $"{m / 60}:{m % 60:00}")];
        var task = Script.TaskOf(plot, times, language, await TitlesAsync(), Random.Shared);
        string? refused = null;

        for (var turn = 1; turn <= WritingTries; turn++)
        {
            try
            {
                var draft = await Emerge.Run<Draft>(turn <= 2 ? Writer : SecondWriter, pass =>
                {
                    pass.SystemPrompt = Script.Writer;
                    pass.Command = refused == null ? task : $"{task}\n\nYour last case was refused: {refused} Write the whole case again and mend that.";
                    pass.ReasoningEffort = ReasoningEffort.Low;
                }).AsTask().WaitAsync(LongestWriting);
                refused = draft.WhyNot(plot, times);

                if (refused == null && !await IsFriendlyAsync(draft.InAll()))
                {
                    refused = "It isn't fit for all ages.";
                }

                if (refused == null)
                {
                    return (draft, times);
                }

                Log.Instance.Info($"Draft {turn} of case {name} was refused: {refused}");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Draft {turn} of case {name} was not written: {e.Message}");
            }
        }

        throw new InvalidOperationException($"No draft of case {name} was good enough: {refused}");
    }

    /// <summary>What the last cases were about, so that the next one is about something else.</summary>
    private async Task<IReadOnlyList<string>> TitlesAsync()
    {
        var files = (await app.Files.Private.ListAsync(FolderOf(_language.Value))).ToList();
        var cases = await Task.WhenAll(files.OrderBy(_ => Random.Shared.Next()).Take(12).Select(f => ReadAsync(f.Path)));
        return ["The middle of a wedding cake", "Llamas let out at a fair", .. cases.OfType<Case>().Select(c => c.Happened)];
    }

    /// <returns>The address of the drawing, or nothing when it couldn't be drawn. The page then shows a plain paper wall.</returns>
    private async Task<string> DrawRoomAsync(string room, string name)
    {
        foreach (var illustrator in new[] { Illustrator, SecondIllustrator })
        {
            try
            {
                using var generator = new ImageGenerator(illustrator);
                var drawn = (await generator.GenerateImageAsync(new ImageGeneratorConfig { Prompt = Script.RoomPicture(room), Width = 1536, Height = 864, Timeout = LongestDrawing }))[0];
                var picture = ImageUtils.EncodeJpeg(await drawn.GetDataAsync(), 1536, 84).Bytes;

                if (await IsFriendlyAsync(new ClassificationInput { Data = picture, MimeType = MimeTypes.ImageJpeg }))
                {
                    var path = $"rooms/{name}.jpg";
                    await app.Files.Public.WriteBytesAsync(path, picture, MimeTypes.ImageJpeg);
                    return path;
                }

                Log.Instance.Info($"The drawing of the room by {illustrator} for case {name} isn't fit for all ages");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"The room of case {name} was not drawn by {illustrator}: {e.Message}");
            }
        }

        return "";
    }

    private static Task<bool> IsFriendlyAsync(string text) => IsFriendlyAsync(new ClassificationInput { Text = text });

    /// <summary>Whether something is fit for all ages.</summary>
    /// <exception cref="UserException">The check failed twice. What nobody could check is not used.</exception>
    private static async Task<bool> IsFriendlyAsync(ClassificationInput input)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([input]).WaitAsync(TimeSpan.FromSeconds(5));
                return Rules.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something for all ages failed: {e.Message}");

                if (attempt == 2)
                {
                    throw new UserException("The safety check didn't work. Try again.");
                }
            }
        }
    }
}
