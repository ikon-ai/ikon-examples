/// <summary>From a photo of a drawing to a creature: cut it out of its paper, look at it, check it, rig it, and let it into the meadow.</summary>
public partial class DoodlebeastApp
{
    private const LLMModel Looker = LLMModel.Gemini35FlashLite;
    private const LLMModel Checker = LLMModel.Gemini35FlashLite;

    // Take over when the first one is late, fails or gives something that can't be used. They are another company's
    private const LLMModel SecondLooker = LLMModel.Gpt61Terra;
    private const LLMModel SecondChecker = LLMModel.Gpt61Terra;

    private const long LargestUpload = 25 * 1024 * 1024;

    /// <summary>The longest side a page sends. <see cref="PaperCut"/> works on less.</summary>
    private const int PhotoSize = 1200;

    private static readonly TimeSpan LongestLook = TimeSpan.FromSeconds(22);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(8);

    private const string NotADrawing = "That looks like a photo of something real, and this meadow is only for drawings. Draw something on paper, or right here, and show that.";
    private const string OnlyWriting = "I can read that, but words can't walk. Draw a creature next to them and show me again.";
    private const string NotFit = "That one can't go into a meadow that others visit. Try another drawing.";

    private const string NoMeadow = "This link has no valid meadow. Open a new meadow from the menu.";
    private const string Gone = "That creature is gone.";

    private string? WhyNotMake => !_isLoaded.Value ? "The meadow can't be reached right now. Reload the page."
        : Room == null ? NoMeadow
        : _making.Value is { Problem: null } ? "One creature at a time. Yours is nearly there."
        : _beasts.Value.Count >= Meadow.Most ? $"This meadow is full: {Meadow.Most} creatures live here. Send one home first."
        : null;

    /// <summary>Starts a creature from a picture that a page sent. The page follows <see cref="_making"/>.</summary>
    private void Start(byte[] upload)
    {
        if (WhyNotMake is { } reason)
        {
            throw new UserException(reason);
        }

        var photo = ReadPhoto(upload);
        var (userId, client) = (ReactiveScope.UserId, ReactiveScope.ClientId);

        if (UsedToday.WhyNotMake() is { } tooMany)
        {
            throw new UserException(tooMany);
        }

        _problem.Value = null;
        _panel.Value = Panel.None;
        _making.Value = new Making("Cutting");
        var isCamera = IsCamera;
        Task.Run(() => MakeAsync(photo, userId, client, isCamera)).ObserveInBackground();
    }

    /// <param name="isDrawn">It comes from the sheet to draw on, which keeps the drawing until it is a creature.</param>
    private void Start(string dataUrl, bool isDrawn = false)
    {
        // A page shows the reason in its dialog, and a second refusal for the same reason must show as a new one
        _problem.Value = null;
        var comma = dataUrl.IndexOf(',', StringComparison.Ordinal);

        if (!dataUrl.StartsWith("data:image/", StringComparison.Ordinal) || comma < 0 || dataUrl.Length > LargestUpload)
        {
            throw new UserException("That picture didn't arrive. Try again.");
        }

        byte[] bytes;

        try
        {
            bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
        }
        catch (FormatException)
        {
            throw new UserException("That picture didn't arrive. Try again.");
        }

        Start(bytes);
        _keepsDrawing.Value = isDrawn;
    }

    private static Pixels ReadPhoto(byte[] upload)
    {
        try
        {
            var (rgba, width, height) = ImageUtils.DecodeToRgba(upload);
            return width >= 160 && height >= 160 ? new Pixels(rgba, width, height).Shrink(PhotoSize) : throw new UserException("That picture is very small. Try a larger one.");
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Debug($"A file of {upload.Length} bytes could not be read as a picture: {NameOf(e)}");
            throw new UserException("That file isn't a picture this page can read. Use a JPEG or PNG.");
        }
    }

    private async Task MakeAsync(Pixels photo, string userId, int client, bool isCamera)
    {
        var id = NewId();
        var startedAt = DateTimeOffset.UtcNow;
        var clock = Stopwatch.StartNew();

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(2), "making a creature");

            // Here the photo is only in memory: a photo chosen with Photo was in a temporary file, which was deleted when it had been read. From here on only the drawing itself exists: what was on the paper, cut along its lines
            var (cut, why) = PaperCut.Of(photo);

            if (cut == null)
            {
                throw new UserException(why switch
                {
                    NoCut.NoPaper => "I can't find the paper. Put the drawing on a plain light sheet, in good light, with the whole sheet in view.",
                    NoCut.OnlyWriting => OnlyWriting,
                    _ => "I can't find a drawing on the paper. Draw with strong lines, all of it inside the sheet, and try again.",
                });
            }

            // It counts from here, where the first model is asked. A photo in which no drawing was found has cost nothing
            await UseAsync(userId, client, Costly.Beasts);
            var png = ImageUtils.EncodePng(cut.Beast.Rgba, cut.Beast.Width, cut.Beast.Height);
            var onWhite = cut.Beast.OnWhite();
            var jpeg = ImageUtils.EncodeJpeg(ImageUtils.EncodePng(onWhite.Rgba, onWhite.Width, onWhite.Height), PaperCut.Longest, 88).Bytes;
            var cutAt = clock.Elapsed.TotalSeconds;
            Making(m => m with { Words = "Looking", Cut = $"data:image/png;base64,{Convert.ToBase64String(png)}" });

            var looking = AskAsync<Script.Sight>([Looker, SecondLooker], LongestLook, Script.Looker, Script.LookerQuestion, s => s.Kind == Script.Kind.Drawing && !s.Parts.Any(p => p.Kind == PartKind.Body) ? "A drawing needs one Body part." : null, (jpeg, MimeTypes.ImageJpeg));

            // Nobody else sees a drawing before it is checked, and what nobody could check is not used
            if (!await IsFriendlyAsync(new ClassificationInput { Data = jpeg, MimeType = MimeTypes.ImageJpeg }))
            {
                throw new UserException(NotFit);
            }

            Script.Sight sight;

            try
            {
                sight = await looking;
            }
            catch (InvalidOperationException)
            {
                throw new UserException("Nobody could look at the drawing just now. Try again in a moment.");
            }

            if (sight.Kind != Script.Kind.Drawing)
            {
                throw new UserException(sight.Kind switch
                {
                    Script.Kind.Photograph => NotADrawing,
                    Script.Kind.Writing => OnlyWriting,
                    _ => "I can't tell what that is. Draw a creature with strong lines and try again.",
                });
            }

            // Words that can't be read as a line, as an address can't, are refused and not taken for no words
            if (sight.IsRude || Nature.Written(sight.Words) is not { } written || (written.Length > 0 && !await IsFineAsync(written)))
            {
                throw new UserException(NotFit);
            }

            Making(m => m with { Words = "Waking up" });

            // The cutter leaves writing on the sheet where it can tell. Where it couldn't, the look says where a name was written beside the creature
            if (cut.Without(Script.ToAreas(sight.Beside)) is var tidy && tidy != cut)
            {
                Log.Instance.Info($"Creature {Mark(id)}: writing beside it was left behind, {sight.Beside.Count} places pointed at");
                cut = tidy;
                png = ImageUtils.EncodePng(cut.Beast.Rgba, cut.Beast.Width, cut.Beast.Height);
            }

            var (rig, sheet) = Rig.Of(Script.ToSeen(sight.Parts), cut.Beast, cut.Solid, cut.RimWidth);
            Log.Instance.Debug(FormattableString.Invariant($"Creature {Mark(id)}: parts {string.Join(' ', sight.Parts.Select(p => $"{p.Kind}[{p.Left:0},{p.Top:0},{p.Right:0},{p.Bottom:0}]"))}{string.Concat(sight.Beside.Select(p => $" Beside[{p.Left:0},{p.Top:0},{p.Right:0},{p.Bottom:0}]"))} in {cut.Beast.Width}x{cut.Beast.Height}"));
            var seed = Beast.SeedOf(id);
            var nature = Nature.Of(sight.Name, sight.Voice, sight.Traits, sight.Because, Script.ToLines(sight.Lines), seed);

            // A model wrote the name and the lines. When they aren't fit, or nobody could check them, the creature gets plain ones
            if (!await IsFineAsync(string.Join('\n', [nature.Name, .. nature.Because.Where(b => b.Length > 0), .. nature.Lines.Values])))
            {
                nature = nature.WithoutWords(seed);
            }

            var path = Shelf.PictureOf(id);
            var beast = new Beast(id, HashOf(userId), path, "", sheet == null ? "" : Shelf.PartsOf(id), "", cut.Beast.Width, cut.Beast.Height, sight.Facing, rig, nature, startedAt, Born: nature.Name);

            if (!await _shelf.KeepAsync(beast, png, sheet == null ? null : ImageUtils.EncodePng(sheet.Rgba, sheet.Width, sheet.Height)))
            {
                // Its maker deleted everything while it was on its way
                _making.SetFor(client, null);
                return;
            }

            beast = await WithUrlAsync(beast);

            // Its maker may have deleted it, here or in another meadow, since it was kept
            if (await _shelf.ReadAsync(id) == null)
            {
                _making.SetFor(client, null);
                return;
            }

            _album.SetFor(client, [new Mine(id, nature.Name, beast.Url), .. _album.ValueFor(client).Where(m => m.Id != id).Take(MostMine - 1)]);
            _keepsDrawing.SetFor(client, false);

            if (Enter(beast, isNew: true))
            {
                await SaveMeadowAsync();

                // Its card opens for whoever made it, except on a phone that is only the camera: there the next drawing is what comes next
                if (!isCamera)
                {
                    _chosen.SetFor(client, id);
                }
            }
            else
            {
                _problem.SetFor(client, "The meadow filled up while your creature was made. You can find your creature in your album.");
            }

            _making.SetFor(client, null);
            Log.Instance.Info(FormattableString.Invariant($"Creature {Mark(id)}: cut in {cutAt:0.00} s, walking after {clock.Elapsed.TotalSeconds:0.0} s; {rig.Gait}{(rig.IsFallback ? " blob" : "")}, {string.Join(' ', Enum.GetValues<PartKind>().Select(k => $"{k}={rig.Count(k)}"))}, refused: {(rig.Refused.Count == 0 ? "nothing" : string.Join("; ", rig.Refused))}"));
        }
        catch (UserException refused)
        {
            Making(_ => new Making("", Problem: refused.Message));
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Creature {Mark(id)} was not made: {TraceOf(e)}");
            Making(_ => new Making("", Problem: "The creature couldn't be made. Try the drawing again."));
            await DropAsync(id, HashOf(userId));
        }

        // Only while this page still waits for this creature: after "Delete my data" there is nothing to tell
        void Making(Func<Making, Making> change)
        {
            if (_making.ValueFor(client) is { Problem: null } now)
            {
                _making.SetFor(client, change(now));
            }
        }
    }

    private async Task DropAsync(string id, string owner)
    {
        try
        {
            await _shelf.DiscardAsync(id, owner);
        }
        catch (Exception e)
        {
            // Its files have an address nobody knows, and the weekly cleaning takes what has no creature's file
            Log.Instance.Warning($"What was left of creature {Mark(id)} was not deleted: {NameOf(e)}");
        }
    }

    /// <summary>Whether a model's words, or words on a drawing, are fit for everybody. When nobody could check them, they aren't.</summary>
    /// <remarks>The check for sentences hardly reacts to a bare name or a single word, so a model reads them as well.</remarks>
    private static async Task<bool> IsFineAsync(string text)
    {
        try
        {
            var moderating = IsFriendlyAsync(new ClassificationInput { Text = text });
            var verdict = await AskAsync<Script.Verdict>([Checker, SecondChecker], LongestCheck, Script.Guard, $"The words, one on each line:\n{text}", _ => null);
            return await moderating && verdict.IsFine;
        }
        catch (Exception e) when (e is UserException or InvalidOperationException)
        {
            // The checks that failed are in the log already
            return false;
        }
    }

    /// <summary>Whether something is fit for everybody.</summary>
    /// <exception cref="UserException">The check failed twice. What nobody could check is not used.</exception>
    private static async Task<bool> IsFriendlyAsync(ClassificationInput input)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([input]).WaitAsync(TimeSpan.FromSeconds(7));
                var scores = result.Details.Select(d => (d.OriginalCategory, (double)d.Score)).ToList();

                // An answer without scores is no check, so it is asked for again and then counts as failed
                return scores.Count > 0 ? Friendly.Is(scores) : throw new InvalidOperationException("The check gave no scores");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check a picture or words failed: {NameOf(e)}");

                if (attempt == 2)
                {
                    throw new UserException("The drawing couldn't be checked just now, so it wasn't used. Try again in a moment.");
                }
            }
        }
    }

    /// <summary>Asks one model, and another one when the first is late, fails or gives something that can't be used.</summary>
    private static async Task<T> AskAsync<T>(LLMModel[] models, TimeSpan longest, string system, string question, Func<T, string?> refuse, params (byte[] Data, string Type)[] pictures) where T : class
    {
        Exception? last = null;
        var asked = question;

        foreach (var model in models)
        {
            using var late = new CancellationTokenSource(longest);
            var clock = Stopwatch.StartNew();

            try
            {
                var context = new LLMContext();

                if (pictures.Length > 0)
                {
                    context = context.Add(new MessageBlock(MessageBlockRole.User, [.. pictures.Select(p => new ImagePart(p.Data, p.Type))]));
                }

                var answer = await Emerge.Run<T>(model, context, pass =>
                {
                    pass.SystemPrompt = system;
                    pass.Command = asked;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }, late.Token).AsTask().WaitAsync(longest);

                Log.Instance.Debug(FormattableString.Invariant($"{model} gave {typeof(T).Name} in {clock.Elapsed.TotalSeconds:0.0} s"));

                if (refuse(answer) is not { } problem)
                {
                    return answer;
                }

                last = new InvalidOperationException(problem);
                asked = $"{question}\n\nAn earlier answer was refused: {problem}";
                Log.Instance.Info($"An answer of {model} for {typeof(T).Name} was refused: {problem}");
            }
            catch (Exception e)
            {
                last = e;
                Log.Instance.Warning($"{model} gave no {typeof(T).Name}: {NameOf(e)}");
            }
        }

        throw new InvalidOperationException($"No model gave a usable {typeof(T).Name}", last);
    }
}
