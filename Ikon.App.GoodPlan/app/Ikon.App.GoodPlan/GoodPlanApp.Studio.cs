/// <summary>Writes, draws and speaks the comics. Everything that can be made at the same time is.</summary>
public partial class GoodPlanApp
{
    private const LLMModel Writer = LLMModel.DeepSeekV41Flash;

    // Takes over when the writer is late or its comic is refused
    private const LLMModel SecondWriter = LLMModel.Gpt54Mini;

    // People's own words are in what the illustrators get, so neither may belong to a company that trains on it
    private const ImageGeneratorModel Illustrator = ImageGeneratorModel.Gemini31FlashLiteImage;

    // Takes over when the illustrator is late, busy or refuses. It is another company's, because one company refuses the same picture twice
    private const ImageGeneratorModel SecondIllustrator = ImageGeneratorModel.Seedream50Flash;

    // Another company's than the writers, and asked in turn
    private static readonly LLMModel[] NameReaders = [LLMModel.Gemini35FlashLite, LLMModel.Gpt54Mini];
    private const SpeechGeneratorModel Narrator = SpeechGeneratorModel.Gemini38FlashTts;
    private const string NarratorVoice = "Charon";
    private const int PictureSize = 768;

    // The second illustrator draws nothing smaller. What it draws is made as small as the others afterwards
    private const int SmallestSecondPicture = 960 * 960;

    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan LongestDrawing = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestSpeaking = TimeSpan.FromSeconds(15);

    // The illustrator takes only a few pictures at once from everybody who uses it. The comics that are told first are drawn first
    private readonly SemaphoreSlim _desks = new(5);

    private readonly Workshop _workshop = new();

    public sealed class TroubleDraft
    {
        public bool Fits { get; set; }
        public string Text { get; set; } = "";
        public string Picture { get; set; } = "";
    }

    public sealed class LookDraft
    {
        public bool Fits { get; set; }
        public string Look { get; set; } = "";
    }

    public sealed class NameDraft
    {
        public bool IsFine { get; set; }
    }

    private async Task MakeAsync(Story story, Situation situation, CancellationToken ended)
    {
        using var job = _workshop.Begin(story.Id, ended);
        var stop = job.Stop;

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(4), "making a comic");
            var clock = Stopwatch.StartNew();
            var album = _albumId.Value;
            var folder = Album.FolderOf(album, story.Id);
            var plan = SayPlanAsync();
            var written = await WriteAsync(story, situation, stop);
            var writing = clock.Elapsed.TotalSeconds;
            var (checkedAt, first) = (0.0, 0.0);

            // The pictures and voices are begun during the check, and nothing of the comic is seen or heard before it has passed
            var showing = ShowAsync();

            if (written.Moments.Count == 0)
            {
                await Task.WhenAll(plan, showing);
                await KeepLateAsync();
                return;
            }

            var hero = await app.Files.Public.ReadBytesAsync(story.Hero.Path);
            var scene = situation.Picture.Length == 0 ? null : await ReadPictureAsync(situation);
            await Task.WhenAll(
            [
                plan,
                SayReasonAsync(),
                .. written.Moments.Select(async (moment, i) =>
                {
                    var picture = await DrawPanelAsync($"{folder}/{i}.jpg", Script.PanelPicture(story.Hero, moment, scene != null), scene == null ? [hero] : [hero, scene], stop);
                    await ChangePanelAsync(i, p => p with { Picture = picture, IsDrawn = true });

                    if (i == 0)
                    {
                        first = clock.Elapsed.TotalSeconds;
                    }
                }),
                .. written.Story.Panels.Select(async (panel, i) =>
                {
                    var line = await SpeakAsync(folder, $"{i}", panel.Caption, stop);
                    await ChangePanelAsync(i, p => p with { Caption = line });
                }),
            ]);

            if (!await showing)
            {
                // The voice of the plan goes too, but by now it has been heard
                await _gallery.DropAsync(album, story.Id);
                ChangeStory(s => s with { Plan = s.Plan with { Voice = "" } });
            }

            Log.Instance.Info($"Made comic {story.Id} in {clock.Elapsed.TotalSeconds:0.0} s: written after {writing:0.0} s, checked after {checkedAt:0.0} s, first picture after {first:0.0} s");
            await KeepLateAsync();

            // The album of its round was written without what came after the round was over
            async Task KeepLateAsync()
            {
                stop.ThrowIfCancellationRequested();

                if (Rules.Kept(_game.Value).Any(s => s.Id == story.Id))
                {
                    await KeepAlbumAsync();
                }
            }

            async Task SayPlanAsync()
            {
                var line = await SpeakAsync(folder, "plan", story.Plan, stop);
                ChangeStory(s => s with { Plan = line });
            }

            async Task SayReasonAsync()
            {
                var line = await SpeakAsync(folder, "reason", written.Story.Reason, stop);

                if (await showing)
                {
                    ChangeStory(s => s with { Reason = line });
                }
            }

            // The comic as it is now is changed, because the narrator may have got to the plan meanwhile
            async Task<bool> ShowAsync()
            {
                var isFine = written.Moments.Count == 0 || await IsFineAsync(string.Join('\n', [written.Story.Title, written.Story.Reason.Text, .. written.Story.Panels.Select(p => $"{p.Caption.Text} {p.Noise}")]));
                checkedAt = clock.Elapsed.TotalSeconds;
                var shown = isFine ? written.Story : Verdict.Lost(story);
                ChangeStory(s => shown with { Plan = s.Plan });
                return isFine;
            }

            async Task ChangePanelAsync(int at, Func<Panel, Panel> change)
            {
                if (await showing)
                {
                    ChangeStory(s => s with { Panels = [.. s.Panels.Select((p, i) => i == at ? change(p) : p)] });
                }
            }

            void ChangeStory(Func<Story, Story> change) => Change(stop, g => Rules.Change(g, story.Id, change));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The game it was for is over, or the comic was removed
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Comic {story.Id} was not finished: {e}");
        }
    }

    /// <returns>The comic with its words, and what to draw in each panel. Nothing to draw when no comic could be written.</returns>
    private async Task<(Story Story, IReadOnlyList<string> Moments)> WriteAsync(Story story, Situation situation, CancellationToken stop)
    {
        var task = $"""
            The trouble: {situation.Text}
            The hero's name: {story.Name}. The hero's look: {story.Hero.Look}
            The narrator's language: {Languages.Find(_language.Value).Name}
            The plan: «{story.Plan.Text.Replace('«', '"').Replace('»', '"')}»
            """;
        string? refused = null;

        for (var turn = 0; turn < 2; turn++)
        {
            try
            {
                var draft = await Emerge.Run<Draft>(turn == 0 ? Writer : SecondWriter, pass =>
                {
                    pass.SystemPrompt = Script.Writer;
                    pass.Command = refused == null ? task : $"{task}\n\nYour last comic was refused: {refused}";
                    pass.ReasoningEffort = ReasoningEffort.None;
                }).AsTask().WaitAsync(LongestWriting, stop);
                refused = Verdict.Refuse(draft, story.Plan.Text);

                if (refused == null)
                {
                    return (Verdict.Write(story, draft), [.. draft.Panels.Select(p => p.Picture)]);
                }

                Log.Instance.Info($"A draft of comic {story.Id} was refused: {refused}");
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"Comic {story.Id} was not written on try {turn + 1}: {e.Message}");
            }
        }

        return (Verdict.Lost(story), []);
    }

    /// <returns>The picture's address, or nothing when it couldn't be drawn. The page then shows the hero in its place.</returns>
    private async Task<string> DrawPanelAsync(string path, string prompt, IReadOnlyList<byte[]> like, CancellationToken stop)
    {
        foreach (var illustrator in new[] { Illustrator, SecondIllustrator })
        {
            await _desks.WaitAsync(stop);

            try
            {
                return await DrawAsync(illustrator, prompt, like, PictureSize, PictureSize, path, stop);
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"{path} was not drawn by {illustrator}: {e.Message}");
            }
            finally
            {
                _desks.Release();
            }
        }

        return "";
    }

    /// <summary>Draws a picture, checks that everybody may see it, and keeps it in the app's public files.</summary>
    /// <returns>Its address.</returns>
    private async Task<string> DrawAsync(ImageGeneratorModel illustrator, string prompt, IReadOnlyList<byte[]> like, int width, int height, string path, CancellationToken stop)
    {
        using var generator = new ImageGenerator(illustrator);
        var scale = illustrator == SecondIllustrator ? Math.Max(1, Math.Sqrt((double)SmallestSecondPicture / (width * height))) : 1;
        var drawn = (await generator.GenerateImageAsync(new ImageGeneratorConfig
        {
            Prompt = prompt,
            Width = (int)Math.Ceiling(width * scale),
            Height = (int)Math.Ceiling(height * scale),
            InputImages = [.. like.Select(data => new InputImage { Data = data, MimeType = MimeTypes.ImageJpeg })],
            Timeout = LongestDrawing,
        }, stop))[0];

        // A page loads three of these for each comic, and a PNG is ten times as large
        var picture = ImageUtils.EncodeJpeg(await drawn.GetDataAsync(), Math.Max(width, height), 84).Bytes;
        var keeping = KeepAsync(path, picture, MimeTypes.ImageJpeg);

        var isFriendly = false;

        try
        {
            isFriendly = await IsFriendlyAsync(picture);
        }
        finally
        {
            if (!isFriendly)
            {
                await keeping.ContinueWith(_ => _gallery.DiscardAsync(path), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            }
        }

        return isFriendly ? await keeping : throw new InvalidOperationException("The picture is not for all ages");
    }

    /// <returns>The line with its voice. A line that can't be spoken stays silent.</returns>
    private async Task<Line> SpeakAsync(string folder, string name, Line line, CancellationToken stop)
    {
        try
        {
            return await SpeakAsync($"{folder}/{name}.wav", line.Text, stop);
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"{folder}/{name} was not spoken: {e.Message}");
            return line with { Seconds = SecondsOf(line) };
        }
    }

    private async Task<Line> SpeakAsync(string path, string text, CancellationToken stop)
    {
        using var late = CancellationTokenSource.CreateLinkedTokenSource(stop);
        late.CancelAfter(LongestSpeaking);
        using var generator = new SpeechGenerator(Narrator);
        var samples = new List<float>();
        var (rate, channels) = (generator.SampleRate, generator.ChannelCount);

        await foreach (var chunk in generator.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = text, VoiceId = NarratorVoice, Instructions = Script.Voice }, late.Token))
        {
            (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
            samples.AddRange(chunk.Samples);
        }

        using var wav = new WavFile(rate, channels, WavFile.SampleFormat.Short);
        wav.AddSamples([.. samples]);
        return new Line(text, await KeepAsync(path, wav.AsArray(), "audio/wav"), (double)samples.Count / rate / channels);
    }

    /// <summary>Reads the new situation to everybody. The first one of a visit is only shown, because a page has no sound before a press.</summary>
    private async Task ReadAloudAsync(Game game, CancellationToken stop)
    {
        try
        {
            var line = await SpeakAsync($"{Album.FolderOf(_albumId.Value, "trouble")}/{game.Round}.wav", game.Situation.Text, stop);

            if (_game.Value.Phase == Phase.Plan && _game.Value.Situation.Id == game.Situation.Id)
            {
                Play(Sound.Ding, line.Voice);
            }
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            // Everybody can read it on the page
            Log.Instance.Warning($"Situation {game.Situation.Id} was not read aloud: {e.Message}");
        }
        catch (OperationCanceledException)
        {
            // Another game began
        }
    }

    /// <summary>Takes a situation that somebody wrote, and draws it while the others still look at the points.</summary>
    private async Task AddTroubleAsync(string words)
    {
        var userId = ReactiveScope.UserId;
        var client = ReactiveScope.ClientId;
        words = Rules.Clean(words, Rules.LongestSituation);

        if (Rules.WhyNotWait(_game.Value, words) is { } reason)
        {
            throw new UserException(reason);
        }

        if (_busy.Value != null)
        {
            return;
        }

        Use(a => a.WhyNotTrouble(), a => a with { Troubles = a.Troubles + 1 });
        _busy.Value = "trouble";

        try
        {
            var checking = IsFriendlyAsync(words);
            var draft = await Emerge.Run<TroubleDraft>(Writer, pass =>
            {
                pass.SystemPrompt = Script.Trouble;
                pass.Command = $"The narrator's language: {Languages.Find(_language.Value).Name}\nThe trouble: «{words}»";
                pass.ReasoningEffort = ReasoningEffort.None;
            }).AsTask().WaitAsync(LongestWriting);
            var text = Rules.Clean(draft.Text, Rules.LongestSituation);

            // The rewritten one is what everybody sees and hears
            if (!await checking || !draft.Fits || text.Length == 0 || !await IsFriendlyAsync(text))
            {
                throw new UserException("Make the trouble silly and friendly, and try again.");
            }

            if (Rules.WhyNotWait(_game.Value, text) is { } full)
            {
                throw new UserException(full);
            }

            var situation = new Situation(Situation.IdOf(HashOf(userId), NewId()), text, By: _me.ValueFor(userId)!.Name);
            Change(g => Rules.WhyNotWait(g, text) == null ? g with { Waiting = [.. g.Waiting, situation] } : g);
            _troubleDraft.SetFor(client, "");
            _problem.SetFor(client, null);
            _ = Task.Run(() => DrawTroubleAsync(situation, draft.Picture, userId));
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Warning($"A situation could not be taken in room {app.SessionIdentity.Room}: {e.Message}");
            throw new UserException("Your trouble wasn't added. Try again.");
        }
        finally
        {
            _busy.SetFor(client, null);
        }
    }

    private async Task DrawTroubleAsync(Situation situation, string scene, string userId)
    {
        var begun = DateTimeOffset.UtcNow;

        try
        {
            var picture = await DrawByAnyAsync(Script.TroublePicture(scene), 1152, 864, situation.Path);

            // Not for somebody who has deleted their data meanwhile
            if (_erasedAt.GetValueOrDefault(userId) > begun)
            {
                await _gallery.DiscardAsync(situation.Path);
                return;
            }

            Situation Drawn(Situation s) => s.Id == situation.Id ? s with { Picture = picture } : s;
            Change(g => g with { Situation = Drawn(g.Situation), Waiting = [.. g.Waiting.Select(Drawn)] });
        }
        catch (Exception e)
        {
            // The situation is played without a picture
            Log.Instance.Warning($"Situation {situation.Id} was not drawn: {e.Message}");
        }
    }

    /// <summary>Draws a character from a person's own words, never from a photo.</summary>
    private async Task DescribeHeroAsync(string words)
    {
        var userId = ReactiveScope.UserId;
        var client = ReactiveScope.ClientId;
        words = Rules.Clean(words, Rules.LongestLook);

        if (_busy.Value != null || !words.Any(char.IsLetterOrDigit))
        {
            return;
        }

        Use(a => a.WhyNotHero(), a => a with { Heroes = a.Heroes + 1 });
        _busy.Value = "hero";
        var begun = DateTimeOffset.UtcNow;

        try
        {
            var checking = IsFriendlyAsync(words);
            var draft = await Emerge.Run<LookDraft>(Writer, pass =>
            {
                pass.SystemPrompt = Script.Casting;
                pass.Command = $"«{words}»";
                pass.ReasoningEffort = ReasoningEffort.None;
            }).AsTask().WaitAsync(LongestWriting);

            if (!await checking || !draft.Fits || draft.Look.Trim().Length == 0)
            {
                throw new UserException("That character doesn't fit here. Describe another one.");
            }

            var look = Rules.Clean(draft.Look, 240);
            var path = $"heroes/{HashOf(userId)}/{NewId()}.jpg";
            var url = await DrawByAnyAsync(Script.HeroPicture(look), PictureSize, PictureSize, path);

            // Not for somebody who has deleted their data meanwhile
            if (_erasedAt.GetValueOrDefault(userId) > begun)
            {
                await _gallery.DiscardAsync(path);
                return;
            }

            _me.UpdateFor(userId, me => new Me(me!.Name, look, path, url));
            _lookDraft.SetFor(client, "");
            _problem.SetFor(client, null);
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Warning($"A character for user {userId} was not drawn: {e.Message}");
            throw new UserException("The character wasn't drawn. Try again.");
        }
        finally
        {
            _busy.SetFor(client, null);
        }
    }

    private async Task<string> DrawByAnyAsync(string prompt, int width, int height, string path)
    {
        try
        {
            return await DrawAsync(Illustrator, prompt, [], width, height, path, CancellationToken.None);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"{path} was not drawn by {Illustrator}: {e.Message}");
            return await DrawAsync(SecondIllustrator, prompt, [], width, height, path, CancellationToken.None);
        }
    }

    private async Task<byte[]?> ReadPictureAsync(Situation situation)
    {
        try
        {
            return ImageUtils.EncodeJpeg(await app.Files.Public.ReadBytesAsync(situation.Path), PictureSize, 84).Bytes;
        }
        catch (Exception e)
        {
            // The panels are drawn from their words alone
            Log.Instance.Warning($"The picture of situation {situation.Id} could not be read for the illustrator: {e.Message}");
            return null;
        }
    }

    private async Task<string> KeepAsync(string path, byte[] bytes, string type)
    {
        return await _gallery.KeepFileAsync(path, bytes, type) ? await app.Files.Public.GetUrlAsync(path) : throw new InvalidOperationException("What it belongs to has been removed");
    }

    /// <summary>Whether a model's words are fit for all ages. When nobody could check them, they aren't.</summary>
    private static async Task<bool> IsFineAsync(string text)
    {
        try
        {
            return await IsFriendlyAsync(text);
        }
        catch (UserException)
        {
            // The checks that failed are in the log already
            return false;
        }
    }

    /// <summary>Whether others may see somebody by this name. The check for sentences hardly reacts to a bare name, so a model reads it as well.</summary>
    /// <exception cref="UserException">The check failed.</exception>
    private static async Task<bool> IsGoodNameAsync(string name)
    {
        var moderating = IsFriendlyAsync(name);

        foreach (var reader in NameReaders)
        {
            try
            {
                var draft = await Emerge.Run<NameDraft>(reader, pass =>
                {
                    pass.SystemPrompt = Script.Naming;
                    pass.Command = $"«{name}»";
                    pass.ReasoningEffort = ReasoningEffort.None;
                }).AsTask().WaitAsync(TimeSpan.FromSeconds(6));
                return draft.IsFine && await moderating;
            }
            catch (Exception e) when (e is not UserException)
            {
                Log.Instance.Warning($"{reader} did not check a name: {e.Message}");
            }
        }

        throw new UserException("The name couldn't be checked. Try again.");
    }

    private static Task<bool> IsFriendlyAsync(string text) => IsFriendlyAsync(new ClassificationInput { Text = text });

    private static Task<bool> IsFriendlyAsync(byte[] picture) => IsFriendlyAsync(new ClassificationInput { Data = picture, MimeType = MimeTypes.ImageJpeg });

    /// <summary>Whether something is fit for all ages.</summary>
    /// <exception cref="UserException">The check failed twice. What nobody could check is not shown.</exception>
    private static async Task<bool> IsFriendlyAsync(ClassificationInput input)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([input]).WaitAsync(TimeSpan.FromSeconds(6));
                return Rules.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something for all ages failed: {e.Message}");

                if (attempt == 2)
                {
                    throw new UserException("The words or the picture couldn't be checked. Try again.");
                }
            }
        }
    }
}
