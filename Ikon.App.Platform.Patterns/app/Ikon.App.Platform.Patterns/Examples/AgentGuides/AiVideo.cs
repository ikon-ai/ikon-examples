namespace Ikon.App.Platform.Patterns.Examples;

internal sealed partial class AgentGuideExamples
{

    private static async Task<string> DocVideoGenerateOneShotAsync()
    {
        #region example:video-generate-one-shot
        // Without a model the default is Veo31Fast
        var video = await VideoGenerator.GenerateAsync("A timelapse of a flower blooming", VideoGeneratorModel.Kling40Flash);
        // video.AssetUri: a temporary file of the app, deleted after an hour; video.SaveAsync() keeps it
        var playable = await video.GetLinkAsync();
        #endregion

        return playable;
    }

    private static async Task<string> DocVideoGenerateConfigAsync()
    {
        #region example:video-generate-config
        using var generator = new VideoGenerator(VideoGeneratorModel.Veo31);
        var result = await generator.GenerateVideoAsync(new VideoGeneratorConfig
        {
            Prompt = "A timelapse of a flower blooming",
            AspectRatio = VideoGeneratorAspectRatio.Ratio16x9,
            Length = 6  // Veo31 supports lengths 4, 6, and 8 — any other length is refused
        });
        // The clip is deleted after an hour unless result.SaveAsync() keeps it
        var link = await result.GetLinkAsync();
        #endregion

        return link;
    }

    private static async Task<string> DocVideoEnhanceOneShotAsync(string clipUrl)
    {
        #region example:video-enhance-one-shot
        var enhanced = await VideoEnhancer.EnhanceAsync(clipUrl);
        // enhanced.AssetUri (deleted after an hour), enhanced.OutputFps, enhanced.OutputSizeBytes
        #endregion

        return await enhanced.GetLinkAsync();
    }

    private static async Task<string> DocVideoEnhanceConfigAsync(byte[] videoBytes)
    {
        #region example:video-enhance-config
        // The frame rate goes up only with this model and only when TargetFps is set
        using var enhancer = new VideoEnhancer(VideoEnhancerModel.TensorPixFpsBoost);
        var result = await enhancer.EnhanceVideoAsync(new VideoEnhancerConfig
        {
            Data = videoBytes,
            MimeType = "video/mp4",
            TargetFps = 60
        });
        // result.AssetUri (deleted after an hour), result.OutputFps, result.OutputSizeBytes
        var bytes = await result.GetDataAsync();
        #endregion

        return $"{bytes.Length} bytes";
    }

    private static void DocVideoPlayback(UIView view, DocClip clip)
    {
        #region example:video-playback
        view.VideoUrlPlayer(
            ["w-full rounded-xl"],
            url: clip.Url,
            controls: true,
            autoplay: false,
            loop: false,
            muted: false,
            poster: clip.PosterUrl);  // optional still-frame shown before play
        #endregion
    }

    private static void DocVideoFeedSlides(UIView view, IReadOnlyList<DocClip> clips)
    {
        #region example:video-feed-slides
        // MediaUrl only preloads, in a hidden element. The slide's own Content draws the player
        var slides = clips.Select(clip => new FeedSlide(
            Content: slide => slide.VideoUrlPlayer(["h-full w-full object-cover"], url: clip.Url, poster: clip.PosterUrl, loop: true, controls: false),
            Key: clip.Url,
            MediaKind: FeedMediaKind.Video,
            MediaUrl: clip.Url)).ToList();

        view.FeedScroller(slides, style: [FeedScroller.Root, "h-dvh"]);
        #endregion
    }
}
