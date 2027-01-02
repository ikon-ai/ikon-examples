/// <summary>From one photo to a campaign: look, lift the product out, think of an idea, and paint the places around it.</summary>
public partial class ShopfrontApp
{
    private const LLMModel Looker = LLMModel.Gemini35FlashLite;
    private const LLMModel Director = LLMModel.Claude55Sonnet;

    // Take over when the first one is late, fails or gives something that can't be used. They are another company's
    private const LLMModel SecondLooker = LLMModel.Gpt61Terra;
    private const LLMModel SecondDirector = LLMModel.Gpt61Terra;

    private const ImageSegmenterModel Knife = ImageSegmenterModel.Sam31;
    private const ImageSegmenterModel SecondKnife = ImageSegmenterModel.Sam3;

    private const string NotForAds = "Shopfront makes no ads for weapons, drugs or tobacco.";

    /// <summary>The longest side of a photo. More pixels than any piece shows would only be slow.</summary>
    private const int PhotoSize = 1400;

    private static readonly TimeSpan LongestLook = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LongestCut = TimeSpan.FromSeconds(25);

    /// <summary>The second segmenter starts after this time, if the first one has found nothing by then.</summary>
    private static readonly TimeSpan LateCut = TimeSpan.FromSeconds(9);

    /// <summary>How long a whole product waits for the other mask, which could be larger.</summary>
    private static readonly TimeSpan OtherCut = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan LongestPick = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestWriting = TimeSpan.FromSeconds(30);

    private int _makingNumber;

    /// <summary>Starts a campaign from an uploaded photo. The page follows <see cref="_making"/>, and later <see cref="_project"/>.</summary>
    private void Start(byte[] upload)
    {
        if (_project.Value != null)
        {
            throw new UserException("This page already has a campaign. Start a new one for another product.");
        }

        Use(a => a.WhyNotStart(), a => a with { Campaigns = a.Campaigns + 1 });
        var userId = ReactiveScope.UserId;
        var language = Languages.OfLocale(app.CurrentClientContext?.Locale ?? "en").Code;
        int number;

        lock (_gate)
        {
            number = ++_makingNumber;
            _maker = Me;
            _making.Value = new Making("Looking");
        }

        _problem.Value = null;
        _piece.Value = null;
        Task.Run(() => MakeAsync(upload, userId, language, number)).ObserveInBackground();
    }

    private async Task MakeAsync(byte[] upload, string userId, string language, int number)
    {
        var id = NewId();
        var startedAt = DateTimeOffset.UtcNow;
        var isShown = false;

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(4), "making a campaign");
            var clock = Stopwatch.StartNew();
            var (photo, width, height) = ReadPhoto(upload);
            var keeping = KeepPictureAsync(id, "photo.jpg", photo, MimeTypes.ImageJpeg, width, height);
            var looking = LookAsync(photo);
            var guarding = AskAsync<Script.Goods>([Director, SecondDirector], LongestWriting, Script.Guard, "May this be advertised?", _ => null, ReasoningEffort.None, (photo, MimeTypes.ImageJpeg));

            // Nobody sees a photo before it is checked
            if (!await IsFriendlyAsync(photo))
            {
                throw new UserException("That photo can't be used here. Try a photo of something you sell.");
            }

            Making(m => m with { Photo = keeping.Result }, await keeping);
            var sight = await looking;

            if (WhyNotSell(sight) is { } reason)
            {
                throw new UserException(reason);
            }

            Making(m => m with { Words = "Cutting out the product" });
            var name = Copy.Clean(sight.Name, Copy.LongestOf(Slot.Name));
            var directing = DirectAsync(sight, photo);

            // Everything that is said later rests on what was seen
            var isFine = IsFriendlyAsync(string.Join('\n', [name, sight.Noun, sight.Label, .. SeenIn(sight)]));
            var cut = await CutAsync(photo, width, height, sight);

            // The fast look has missed cigarettes in a plain pack
            if ((await guarding).IsForbidden)
            {
                throw new UserException(NotForAds);
            }

            if (!await isFine)
            {
                throw new UserException("That photo can't be used here. Try a photo of something you sell.");
            }

            var png = ImageUtils.EncodePng(cut.Product.Rgba, cut.Product.Width, cut.Product.Height);
            var product = new Product(await keeping, await KeepPictureAsync(id, "cutout.png", png, MimeTypes.ImagePng, cut.Product.Width, cut.Product.Height), cut.Box, cut.Foot, sight.Light, sight.Angle, Truth.Photo,
                Copy.Clean(sight.Noun, 40), SeenIn(sight), Copy.Clean(sight.Label, 200));
            Making(m => m with { Product = product, Look = new Look(Typeface.Bricolage, Setting.Calm, Shape.Arch, Palette.OfProduct(cut.Colour)), Words = "Finding an idea" });
            Log.Instance.Info($"Campaign {id}: the product was lifted out after {clock.Elapsed.TotalSeconds:0.0} s");

            // A label is what a buyer reads, so a glass with one stays as it is in the photo
            var cleaning = sight.IsSeeThrough && product.Label.Length == 0 ? CleanGlassAsync(id, product, cut, photo) : Task.FromResult<Product?>(null);
            var (idea, look) = await directing;
            var scenes = Piece.WithScene.Select(p => new Scene(NewId(), p.Id)).ToList();
            var campaign = new Campaign(product, idea, look, [new Copy(language, new Dictionary<Slot, string>())], scenes.ToDictionary(s => s.Piece, s => s.Id), [], "");

            lock (_gate)
            {
                if (number == _makingNumber)
                {
                    _project.Value = Project.Of(id, HashOf(userId), campaign, scenes, startedAt);
                }
            }

            if (_project.Value?.Id != id)
            {
                await _cabinet.DropPicturesAsync(id);
                return;
            }

            Making(m => m with { Words = "Writing the words" });
            Log.Instance.Info($"Campaign {id}: the idea came after {clock.Elapsed.TotalSeconds:0.0} s");
            var painting = PaintAsync(scenes, campaign);
            var copy = await WriteFirstAsync(campaign, name);
            Update(p => p.Id == id ? p with { History = p.History.Each(c => c with { Copies = [copy] }) } : p);
            isShown = true;

            lock (_gate)
            {
                if (number == _makingNumber)
                {
                    _making.Value = null;
                }
            }

            Log.Instance.Info($"Campaign {id}: the words came after {clock.Elapsed.TotalSeconds:0.0} s");
            await KeepAsync();
            await Task.WhenAll(ListAsync(userId, isOwner: true), painting);

            if (await cleaning is { } cleaned)
            {
                Update(p => p.Id == id ? p with { History = p.History.Each(c => c with { Product = cleaned }) } : p);
                await KeepAsync();
            }

            Log.Instance.Info($"Campaign {id}: finished after {clock.Elapsed.TotalSeconds:0.0} s");
        }
        catch (UserException refused)
        {
            await StopAsync(refused.Message);
        }
        catch (Exception e) when (isShown)
        {
            // People already work on it, so what failed after that must not take it away
            Log.Instance.Warning($"Campaign {id} was made, but not everything after it was done: {e.Message}");
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Campaign {id} was not made: {e}");
            await StopAsync("The campaign couldn't be made. Try the photo again.");
        }

        void Making(Func<Making, Making> change, Picture? photo = null)
        {
            lock (_gate)
            {
                if (number == _makingNumber && _making.Value is { } now)
                {
                    var next = change(now);
                    _making.Value = photo == null ? next : next with { Photo = photo };
                }
            }
        }

        async Task StopAsync(string why)
        {
            Making(_ => new Making("", Problem: why));

            lock (_gate)
            {
                if (_project.Value?.Id == id)
                {
                    _project.Value = null;
                }
            }

            try
            {
                await _cabinet.DropPicturesAsync(id);
            }
            catch (Exception e)
            {
                // The files have an address nobody knows
                Log.Instance.Warning($"The files of the stopped campaign {id} were not deleted: {e.Message}");
            }
        }
    }

    private static (byte[] Photo, int Width, int Height) ReadPhoto(byte[] upload)
    {
        try
        {
            var photo = ImageUtils.EncodeJpeg(upload, PhotoSize, 90);
            return photo.Width >= 240 && photo.Height >= 240 ? photo : throw new UserException("That picture is very small. Try a larger photo.");
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Debug($"A file of {upload.Length} bytes could not be read as a photo: {e.Message}");
            throw new UserException("That file isn't a photo this page can read. Use a JPEG or PNG.");
        }
    }

    private static async Task<Script.Sight> LookAsync(byte[] photo) => await AskAsync<Script.Sight>([Looker, SecondLooker], LongestLook, Script.Looker, "What is in this photo?", _ => null, ReasoningEffort.None, (photo, MimeTypes.ImageJpeg));

    /// <summary>One plain sentence for each photo that can't become an ad.</summary>
    private static string? WhyNotSell(Script.Sight sight) => sight.Subject switch
    {
        Script.Subject.Person => "This is for products, so photos of people stay out. Try one of something you sell.",
        Script.Subject.Forbidden => NotForAds,
        Script.Subject.Nothing => "There is no single product to see in that photo. Put one thing in the middle and try again.",
        _ => null,
    };

    private static async Task<CutOut> CutAsync(byte[] photo, int width, int height, Script.Sight sight)
    {
        var where = new Area(sight.Left / 1000, sight.Top / 1000, sight.Right / 1000, sight.Bottom / 1000).Grow(0);
        var (rgba, _, _) = ImageUtils.DecodeToRgba(photo);
        var pixels = new Pixels(rgba, width, height);

        // The noun finds both of a pair, and the box finds things whose name the model doesn't know. When they don't agree, a model looks at both
        var parts = new ConcurrentBag<CutOut>();
        List<Task<CutOut?>> cutting = [CutByAsync(Knife, sight.Noun), CutByAsync(Knife, "")];
        var late = Task.Delay(LateCut);
        await Task.WhenAny(FirstFoundAsync(cutting), late);

        if (!IsFound(cutting))
        {
            cutting.AddRange([CutByAsync(SecondKnife, sight.Noun), CutByAsync(SecondKnife, late.IsCompleted ? "" : sight.OtherNoun)]);
            await FirstFoundAsync(cutting);
        }

        await Task.WhenAny(Task.WhenAll(cutting), Task.Delay(OtherCut));
        var whole = cutting.Where(c => c.IsCompletedSuccessfully).Select(c => c.Result).OfType<CutOut>().ToList();

        // What looks like a part can also be the thing itself without the saucer under it
        var cut = whole.Count > 0 ? await PickCutAsync([.. whole, .. parts], photo, sight.Noun) : null;

        if (cut != null)
        {
            return cut.CutOff > 0.12 ? throw new UserException("A part of the product is outside the photo. Take one with all of it in view.") : cut;
        }

        throw new UserException("The product couldn't be told from the background. Try a photo with only one thing in the middle.");

        static bool IsFound(IEnumerable<Task<CutOut?>> cuts) => cuts.Any(c => c is { IsCompletedSuccessfully: true, Result: not null });

        static async Task FirstFoundAsync(IEnumerable<Task<CutOut?>> cuts)
        {
            await foreach (var done in Task.WhenEach(cuts))
            {
                if (await done != null)
                {
                    return;
                }
            }
        }

        async Task<CutOut?> CutByAsync(ImageSegmenterModel knife, string noun)
        {
            var found = CutOut.Of(pixels, await MasksAsync(knife, noun), where, sight.IsFurry);

            // A part of the thing, such as one slipper of a pair, isn't the thing
            if (found != null && (where.Size <= 0 || where.Inside(found.Box.Grow(0.02)) >= 0.75))
            {
                return found;
            }

            if (found != null)
            {
                parts.Add(found);
            }

            Log.Instance.Debug($"The {(noun.Length > 0 ? "name" : "box")} did not find the whole product");
            return null;
        }

        async Task<IReadOnlyList<byte[]>> MasksAsync(ImageSegmenterModel knife, string noun)
        {
            try
            {
                using var segmenter = new ImageSegmenter(knife);
                var config = new ImageSegmenterConfig { InputImage = new InputImage { Data = photo, MimeType = MimeTypes.ImageJpeg }, Timeout = LongestCut };
                var result = await segmenter.SegmentImageAsync(noun.Length > 0
                    ? config with { Prompt = noun, ReturnMultipleMasks = true, MaxMasks = 4 }
                    : config with { BoxPrompts = [new ImageSegmenterConfig.BoxPrompt { XMin = where.Left * width, YMin = where.Top * height, XMax = where.Right * width, YMax = where.Bottom * height }] });
                return [.. (await Task.WhenAll(result.Segments.Select(async s => AlphaOf(await s.Mask.GetDataAsync(), width, height)))).OfType<byte[]>()];
            }
            catch (Exception e)
            {
                // Another way of asking may still find it
                Log.Instance.Warning($"A product was not cut out by {(noun.Length > 0 ? "its name" : "its box")}: {e.Message}");
                return [];
            }
        }
    }

    /// <summary>The cut that shows the whole product and nothing in pieces.</summary>
    private static async Task<CutOut?> PickCutAsync(IReadOnlyList<CutOut> cuts, byte[] photo, string noun)
    {
        var different = CutOut.Different(cuts);

        if (different.Count < 2)
        {
            return different.FirstOrDefault();
        }

        try
        {
            var pictures = different.Select(c => (ImageUtils.EncodeJpeg(ImageUtils.EncodePng(Likeness.OnSquares(c.Product).Rgba, c.Product.Width, c.Product.Height), 700, 88).Bytes, MimeTypes.ImageJpeg));
            var pick = await AskAsync<Script.CutPick>([Looker, SecondLooker], LongestPick, Script.CutPicker, $"The product is: {noun}. Which one is the best?", p => p.Best >= 1 && p.Best <= different.Count ? null : "There is no such picture", ReasoningEffort.None, [(photo, MimeTypes.ImageJpeg), .. pictures]);
            return different[pick.Best - 1];
        }
        catch (InvalidOperationException e)
        {
            Log.Instance.Warning($"No model chose between {different.Count} cuts of a product, so the largest is used: {e.Message}");
            return different[0];
        }
    }

    private static byte[]? AlphaOf(byte[] png, int width, int height)
    {
        var (rgba, w, h) = ImageUtils.DecodeToRgba(png);

        if (w != width || h != height)
        {
            return null;
        }

        var alpha = new byte[w * h];

        for (var i = 0; i < alpha.Length; i++)
        {
            alpha[i] = rgba[i * 4 + 3];
        }

        return alpha;
    }

    private static IReadOnlyList<string> SeenIn(Script.Sight sight) => [.. sight.Seen.Select(s => Copy.Clean(s, 100)).Where(s => s.Length > 0).Take(6)];

    /// <summary>Thinks of the idea and the look.</summary>
    private static async Task<(Idea Idea, Look Look)> DirectAsync(Script.Sight sight, byte[] photo)
    {
        var draft = await AskAsync<Script.Direction>([Director, SecondDirector], LongestWriting, Script.Director, $"{Facts(sight.Noun, SeenIn(sight), sight.Label, [], "")}\n\n{Script.Choices(Random.Shared)}",
            d => Palette.Of(d.Paper, d.Ink, d.Accent, d.Pop) == null ? "The colours aren't #RRGGBB." : d.Place.Length < 20 || d.Idea.Length == 0 ? "The idea or the place is missing." : null,
            ReasoningEffort.None, (ImageUtils.EncodeJpeg(photo, 768, 85).Bytes, MimeTypes.ImageJpeg));
        var (line, tone) = (Copy.Clean(draft.Idea, 120), Copy.Clean(draft.Tone, 40));

        // The page can do without the idea in words
        var isFine = await IsFineAsync($"{line}\n{tone}");
        return (new Idea(isFine ? line : "", isFine ? tone : "", Copy.Clean(draft.Place, 500)), new Look(draft.Typeface, draft.Setting, draft.Shape, Palette.Of(draft.Paper, draft.Ink, draft.Accent, draft.Pop)!));
    }

    /// <summary>Writes the first words of a campaign.</summary>
    private static async Task<Copy> WriteFirstAsync(Campaign campaign, string name)
    {
        var wish = $"The first words of this campaign. The product's name is «{name}». Write it in the language of the campaign when it is a description, and as it is when it is a name.";
        return await MakeHonestAsync(campaign, await WriteAsync(campaign, campaign.Copies[0], wish), Enum.GetValues<Slot>(), wish, name);
    }

    private static string Facts(Campaign campaign) => Facts(campaign.Product.Noun, campaign.Product.Seen, campaign.Product.Label, campaign.Told, campaign.Price);

    private static string Facts(string noun, IReadOnlyList<string> seen, string label, IReadOnlyList<string> told, string price) => $"""
        The product: {noun}
        Facts that can be seen: {string.Join("; ", seen)}
        Words on the product: {(label.Length > 0 ? $"«{label}»" : "none")}
        Facts from the person: {(told.Count > 0 ? string.Join("; ", told.Select(t => $"«{t}»")) : "none")}
        Price: {(price.Length > 0 ? $"«{price}»" : "not known, so don't mention one")}
        """;

    /// <summary>Asks one model, and another one when the first is late, fails or gives something that can't be used.</summary>
    private static async Task<T> AskAsync<T>(LLMModel[] models, TimeSpan longest, string system, string question, Func<T, string?> refuse, ReasoningEffort effort, params (byte[] Data, string Type)[] pictures) where T : class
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
                    pass.ReasoningEffort = effort;
                }, late.Token).AsTask().WaitAsync(longest);

                Log.Instance.Debug($"{model} gave {typeof(T).Name} in {clock.Elapsed.TotalSeconds:0.0} s");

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
                Log.Instance.Warning($"{model} gave no {typeof(T).Name}: {e.Message}");
            }
        }

        throw new InvalidOperationException($"No model gave a usable {typeof(T).Name}", last);
    }
}
