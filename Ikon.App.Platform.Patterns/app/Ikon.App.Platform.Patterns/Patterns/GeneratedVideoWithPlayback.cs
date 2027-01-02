namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: generated-video-with-playback — see docs/patterns/generated-video-with-playback.md.
// The example region below is the canonical body the doc extracts.
internal sealed class GeneratedVideoWithPlayback(IAppBase app) : IPatternDemo
{
    public string Slug => "generated-video-with-playback";
    public string Title => "Generated video, played back";
    public string Category => "Image & video";
    public void RenderDemo(IView view) => Render(view);

    #region example:pattern-generated-video-with-playback
    private readonly Reactive<string?> _videoUrl = new(null);
    private readonly ClientReactive<bool> _busy = new(false);
    private readonly ClientReactive<string?> _error = new(null);

    // One path per instance: a write replaces the file and gives it a new URL, so regenerating
    // leaves no old files behind and the browser never plays a cached copy of the last clip.
    private readonly string _videoPath = $"generated/{Guid.NewGuid():N}.mp4";

    private async Task GenerateAsync(string prompt)
    {
        if (_busy.Value)
        {
            return;
        }

        _error.Value = null;
        using var busy = _busy.AsToken();

        try
        {
            using var generator = new VideoGenerator(VideoGeneratorModel.Veo31Fast);

            // Not every model does everything: ask the instance before requesting audio or
            // image-to-video, rather than discovering it as a provider error.
            var result = await generator.GenerateVideoAsync(new VideoGeneratorConfig
            {
                Prompt = prompt,
                AspectRatio = VideoGeneratorAspectRatio.Ratio16x9,

                // 8 is in Veo 3.1 Fast's SupportedLengths. A length a model does not list is
                // refused, not shortened, so changing the model means checking that list again.
                Length = 8,
                GenerateAudio = generator.SupportsAudio ? true : null,
            });

            // A video result is never bytes in memory: it is a file of the app that is deleted after
            // an hour. Streaming it into the app's public files keeps it, and gives the player a
            // URL that does not expire.
            await using (var clip = await result.OpenReadAsync())
            {
                await app.Files.Public.WriteStreamAsync(_videoPath, clip.Content, result.MimeType);
            }

            _videoUrl.Value = await app.Files.Public.GetUrlAsync(_videoPath);
        }
        catch (Exception ex) when (ex is AIException or HttpRequestException or InvalidOperationException)
        {
            _error.Value = "Couldn't create the video — try again.";
        }
    }

    private void Render(IView view)
    {
        view.Column(["gap-3"], content: col =>
        {
            col.Button(
                disabled: _busy.Value,
                onClick: async () => await GenerateAsync("a paper boat on a still lake at dawn"),
                content: v => v.Text(text: _busy.Value ? "Generating" : "Generate"));

            if (_error.Value is { } error)
            {
                col.Text(["text-destructive text-sm"], text: error);
            }

            if (_videoUrl.Value is { } url)
            {
                // Reserve the box before playback so the layout does not jump when the first
                // frame arrives, and keep the aspect the video was generated at.
                col.AspectRatio(ratio: 16.0 / 9.0, content: box =>
                    box.VideoUrlPlayer(["w-full rounded-lg"], url: url, controls: true, playsInline: true));
            }
        });
    }
    #endregion
}
