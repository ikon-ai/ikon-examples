/// <summary>Paints the places around the product. The painter never gets the product itself.</summary>
public partial class ShopfrontApp
{
    // Small and cheap: the pixels a download needs are added by EnlargeAsync when somebody wants them.
    // Neither painter's company trains on what it gets, because a place can hold the words of somebody's wish
    private const ImageGeneratorModel Painter = ImageGeneratorModel.Seedream50Flash;

    // Takes over when the painter is late, or paints a person, letters or another product. It is another company's
    private const ImageGeneratorModel SecondPainter = ImageGeneratorModel.Gemini31FlashLiteImage;
    private const ImageUpscalerModel Enlarger = ImageUpscalerModel.SeedVr2;

    /// <summary>The only model that touches the product, and only to take away the room behind clear glass.</summary>
    private const ImageGeneratorModel GlassCleaner = ImageGeneratorModel.Seedream50Flash;

    private static readonly TimeSpan LongestPainting = TimeSpan.FromSeconds(35);

    private readonly SemaphoreSlim _enlarging = new(1);

    /// <summary>Paints scenes at the same time, and puts each on the wall when it is ready.</summary>
    private async Task PaintAsync(IReadOnlyList<Scene> scenes, Campaign campaign)
    {
        if (_project.Value is not { } project)
        {
            return;
        }

        await Task.WhenAll(scenes.Select(async scene =>
        {
            var painted = await PaintAsync(project.Id, scene, campaign);
            Update(p => p.Id == project.Id ? p.With(painted) : p);
        }));
        await KeepAsync();
    }

    private async Task<Scene> PaintAsync(string projectId, Scene scene, Campaign campaign)
    {
        var prompt = Script.SceneOf(scene.Piece, campaign.Idea.Place, campaign.Product.Light, campaign.Product.Angle);
        var (width, height) = scene.Piece switch { PieceId.Hero => (1216, 768), PieceId.Post => (960, 960), _ => (720, 1280) };

        foreach (var painter in new[] { Painter, SecondPainter })
        {
            try
            {
                using var generator = new ImageGenerator(painter);
                var painted = (await generator.GenerateImageAsync(new ImageGeneratorConfig { Prompt = prompt, Width = width, Height = height, Timeout = LongestPainting }))[0];
                var (jpeg, w, h) = ImageUtils.EncodeJpeg(await painted.GetDataAsync(), 1280, 88);
                var checking = IsFriendlyAsync(jpeg);
                var sight = await AskAsync<Script.SceneSight>([Looker, SecondLooker], LongestCheck, Script.SceneChecker, "What is in this picture, and where is its surface?", _ => null, ReasoningEffort.None, (ImageUtils.EncodeJpeg(jpeg, 640, 80).Bytes, MimeTypes.ImageJpeg));

                if (!await checking || sight.HasPerson || sight.HasWords || sight.Goods.Length > 0 || sight.IsTaken)
                {
                    Log.Instance.Info($"A scene for {scene.Piece} by {painter} was thrown away: person {sight.HasPerson}, words {sight.HasWords}, goods {sight.Goods.Length > 0}, taken {sight.IsTaken}");
                    continue;
                }

                var (far, near) = Edges.Of(sight.FarEdge / 1000, sight.NearEdge / 1000, campaign.Product.Angle);
                return scene with { FarEdge = far, NearEdge = near, Small = await KeepPictureAsync(projectId, $"{scene.Id}.jpg", jpeg, MimeTypes.ImageJpeg, w, h) };
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Scene {scene.Id} for {scene.Piece} was not painted by {painter}: {e.Message}");
            }
        }

        return scene with { IsLost = true };
    }

    /// <summary>Gives the scenes of the campaign the pixels that a download needs.</summary>
    private async Task EnlargeAsync()
    {
        await _enlarging.WaitAsync();

        try
        {
            if (_project.Value is not { } project)
            {
                return;
            }

            await Task.WhenAll(Piece.WithScene.Select(p => project.SceneOf(p.Id)).OfType<Scene>().Where(s => s is { Small: not null, Large: null }).Select(async scene =>
            {
                try
                {
                    var small = await ReadPictureAsync(scene.Small!);
                    var result = await ImageUpscaler.UpscaleAsync(small, MimeTypes.ImageJpeg, Enlarger, 2);
                    var (jpeg, w, h) = ImageUtils.EncodeJpeg(await result.Image.GetDataAsync(), 2560, 90);
                    var large = await KeepPictureAsync(project.Id, $"{scene.Id}-large.jpg", jpeg, MimeTypes.ImageJpeg, w, h);
                    Update(p => p.Id == project.Id && p.Scenes.TryGetValue(scene.Id, out var now) ? p.With(now with { Large = large }) : p);
                }
                catch (Exception e)
                {
                    // The download has the small one, which is only a little softer behind the product
                    Log.Instance.Warning($"Scene {scene.Id} was not enlarged: {e.Message}");
                }
            }));
            await KeepAsync();
        }
        finally
        {
            _enlarging.Release();
        }
    }

    /// <summary>Takes the room away that is seen through clear glass, and compares the result with the photo.</summary>
    /// <returns>Null when the result isn't the same product. The photo's own pixels stay in use then.</returns>
    private async Task<Product?> CleanGlassAsync(string projectId, Product product, CutOut cut, byte[] photo)
    {
        try
        {
            var (rgba, photoWidth, photoHeight) = ImageUtils.DecodeToRgba(photo);
            var around = cut.Box.Grow(0.03);
            var (width, height) = ((int)((around.Right - around.Left) * photoWidth), (int)((around.Bottom - around.Top) * photoHeight));
            var part = ImageUtils.EncodePng(new Pixels(rgba, photoWidth, photoHeight).Take(around, width, height).Rgba, width, height);
            var scale = Math.Sqrt(1_000_000.0 / (width * height));
            using var generator = new ImageGenerator(GlassCleaner);
            var painted = (await generator.GenerateImageAsync(new ImageGeneratorConfig
            {
                Prompt = Script.GlassCleaner,
                InputImages = [new InputImage { Data = part, MimeType = MimeTypes.ImagePng }],
                Width = (int)(width * scale / 16) * 16,
                Height = (int)(height * scale / 16) * 16,
                Timeout = LongestPainting,
            }))[0];
            var (cleanRgba, w, h) = ImageUtils.DecodeToRgba(ImageUtils.EncodeJpeg(await painted.GetDataAsync(), 2048, 95).Bytes);
            var inside = new Area((cut.Box.Left - around.Left) / (around.Right - around.Left), (cut.Box.Top - around.Top) / (around.Bottom - around.Top),
                (cut.Box.Right - around.Left) / (around.Right - around.Left), (cut.Box.Bottom - around.Top) / (around.Bottom - around.Top));
            var cleaned = new Pixels(cleanRgba, w, h).Take(inside, cut.Product.Width, cut.Product.Height);

            if (Likeness.Compare(cut.Product, cleaned) is { } difference)
            {
                Log.Instance.Info($"Campaign {projectId}: the clean glass was thrown away. {difference.Text}");
                return null;
            }

            var before = ImageUtils.EncodeJpeg(part, 900, 90).Bytes;
            var clear = Likeness.Clear(cut.Product, cleaned);
            var after = ImageUtils.EncodeJpeg(ImageUtils.EncodePng(Likeness.OnSquares(clear).Rgba, clear.Width, clear.Height), 900, 90).Bytes;
            var twin = await AskAsync<Script.Twin>([SecondChecker, SecondLooker], LongestCheck, Script.TwinChecker, "Is it the same product?", _ => null, ReasoningEffort.None, (before, MimeTypes.ImageJpeg), (after, MimeTypes.ImageJpeg));

            if (!twin.IsSame)
            {
                Log.Instance.Info($"Campaign {projectId}: the clean glass was thrown away, because a model saw another product");
                return null;
            }

            return product with { Truth = Truth.Cleaned, Cutout = await KeepPictureAsync(projectId, "clear.png", ImageUtils.EncodePng(clear.Rgba, clear.Width, clear.Height), MimeTypes.ImagePng, clear.Width, clear.Height) };
        }
        catch (Exception e)
        {
            // The photo's own pixels are always good enough to go on with
            Log.Instance.Warning($"Campaign {projectId}: the glass was not cleaned: {e.Message}");
            return null;
        }
    }
}
