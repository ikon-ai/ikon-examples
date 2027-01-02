using SkiaSharp;

namespace Ikon.App.Platform.Patterns.Examples;

internal sealed partial class AgentGuideExamples
{

    private static async Task<string> DocImageUpscaleOneShotAsync(byte[] imageBytes)
    {
        #region example:image-upscale-one-shot
        var result = await ImageUpscaler.UpscaleAsync(imageBytes, "image/png", scaleFactor: 4);  // SeedVr2 by default
        var bytes = await result.Image.GetDataAsync();
        #endregion

        return $"{bytes.Length} bytes";
    }

    private static async Task<string> DocImageUpscaleConfigAsync()
    {
        #region example:image-upscale-config
        using var imageUpscaler = new ImageUpscaler(ImageUpscalerModel.SeedVr2);
        var result = await imageUpscaler.UpscaleImageAsync(new ImageUpscalerConfig
        {
            InputImage = new InputImage { Url = "https://example.com/photo.png" },
            TargetResolution = UpscaleTargetResolution.Uhd2160
        });
        #endregion

        return result.Image.MimeType ?? "unknown";
    }

    private static async Task DocImageGenerateConfigAsync()
    {
        #region example:image-generate-config
        using var imageGenerator = new ImageGenerator(ImageGeneratorModel.Gemini31FlashLiteImage);
        var results = await imageGenerator.GenerateImageAsync(new ImageGeneratorConfig
        {
            Prompt = "A neon-lit cyberpunk street",
            Width = 512, // this model renders at most 1024 on the longer edge
            Height = 512
        });
        if (results.Count > 0) { var image = results[0]; /* await image.GetDataAsync(), image.MimeType */ }
        #endregion
    }

    private static async Task DocImageEditConfigAsync(byte[] photoBytes)
    {
        #region example:image-edit-input
        using var imageGenerator = new ImageGenerator(ImageGeneratorModel.Gemini31FlashLiteImage);
        var results = await imageGenerator.GenerateImageAsync(new ImageGeneratorConfig
        {
            Prompt = "Edit the provided image. Keep its composition and people; change only the lighting to sunset.",
            InputImages = [new InputImage { Data = photoBytes, MimeType = "image/jpeg", Type = InputImageType.Normal }],
            Width = 0,  // 0 and 0: keep the input's shape instead of the 1024 x 1024 square
            Height = 0
        });
        #endregion

        _ = results;
    }

    private static async Task<string> DocImageSegmentMultipleAsync(byte[] imageBytes)
    {
        #region example:ai-imagesegmentation-multiple
        using var segmenter = new ImageSegmenter(ImageSegmenterModel.Sam31);

        var result = await segmenter.SegmentImageAsync(new ImageSegmenterConfig
        {
            InputImage = new InputImage { Data = imageBytes, MimeType = "image/png" },
            Prompt = "person",
            ReturnMultipleMasks = true,
            MaxMasks = 5
        });

        if (result.Segments.Count > 0)
        {
            await File.WriteAllBytesAsync("mask.png", await result.Segments[0].Mask.GetDataAsync());
        }
        #endregion

        return $"{result.Segments.Count} segments";
    }

    private static async Task<string> GenerateImageOneShotAsync(string prompt)
    {
        #region example:image-generate-one-shot
        var image = await ImageGenerator.GenerateAsync("A neon-lit cyberpunk street");  // ImageGeneratorModel.Default (cheap+fast) by default
        var bytes = await image.GetDataAsync();  // payload bytes, downloaded transparently when delivered as a URL
        // image.MimeType — never null; throws AIException on failure
        #endregion

        return $"{bytes.Length} bytes, {image.MimeType}";
    }

    #region example:image-draw-caption
    // A name, date or caption across the bottom of a picture, as a PNG
    private static async Task<byte[]> AddCaptionAsync(IAppBase app, byte[] picture, string caption)
    {
        // The server has no fonts, so text drawn without a font of the app's own does not show
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(await app.Files.Private.ReadBytesAsync("fonts/BarlowCondensed-Medium.ttf")));
        using var bitmap = SKBitmap.Decode(picture) ?? throw new UserException("This picture could not be read.");
        using var canvas = new SKCanvas(bitmap);
        using var shade = new SKPaint { Color = SKColors.Black.WithAlpha(150) };
        using var ink = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var font = new SKFont(typeface, bitmap.Height * 0.06f);

        // A long caption gets smaller letters, so it always fits the width
        var margin = bitmap.Width * 0.04f;
        font.Size *= Math.Min(1, (bitmap.Width - 2 * margin) / Math.Max(1, font.MeasureText(caption)));

        var band = font.Size * 1.8f;
        canvas.DrawRect(0, bitmap.Height - band, bitmap.Width, band, shade);
        canvas.DrawText(caption, margin, bitmap.Height - font.Size * 0.6f, SKTextAlign.Left, font, ink);

        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
    #endregion
}
