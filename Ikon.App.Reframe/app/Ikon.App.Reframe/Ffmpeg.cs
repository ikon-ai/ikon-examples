
/// <summary>What a video file holds. Width and height are as shown, with a phone's rotation applied.</summary>
internal sealed record VideoInfo(int Width, int Height, double Duration, bool HasAudio);

/// <summary>Runs ffmpeg and ffprobe. A source is a file path or a URL.</summary>
internal static partial class Ffmpeg
{
    private const double SceneChangeScore = 0.3;

    // ffmpeg prints a frame's time rounded. A cut placed slightly before its frame can never miss it.
    private const double CutLead = 0.005;

    /// <summary>
    /// How every command names its source. Only the kinds of file the app takes are read, and only from a disk
    /// or over HTTPS, so a file named .mp4 that is a playlist or a script can't make ffmpeg fetch other addresses.
    /// </summary>
    internal static IReadOnlyList<string> Input(string source) =>
        ["-format_whitelist", "mov,mp4,m4a,3gp,3g2,mj2,matroska,webm", "-protocol_whitelist", "file,https,tls,tcp,crypto", "-i", source];

    /// <summary>ffmpeg's output without the source, which for a stored video is an address that opens it.</summary>
    internal static string Scrub(string log, string source) => Address().Replace(log.Replace(source, "the video"), "an address");

    [GeneratedRegex(@"[a-z][a-z0-9+.-]*://\S+", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    public static async Task<VideoInfo?> ProbeAsync(string source)
    {
        var (exitCode, output, _) = await RunAsync("ffprobe",
            ["-v", "error", "-print_format", "json", "-show_streams", "-show_format", .. Input(source)], TimeSpan.FromMinutes(1));

        if (exitCode != 0)
        {
            return null;
        }

        using var json = JsonDocument.Parse(output);
        var streams = json.RootElement.GetProperty("streams").EnumerateArray().ToList();
        var picture = streams.FirstOrDefault(stream => TextOf(stream, "codec_type") == "video");

        if (picture.ValueKind == JsonValueKind.Undefined
            || !picture.TryGetProperty("width", out var width)
            || !picture.TryGetProperty("height", out var height)
            || !json.RootElement.TryGetProperty("format", out var format)
            || !double.TryParse(TextOf(format, "duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out double duration)
            || duration <= 0)
        {
            return null;
        }

        bool hasAudio = streams.Any(stream => TextOf(stream, "codec_type") == "audio");

        return IsSideways(picture)
            ? new VideoInfo(height.GetInt32(), width.GetInt32(), duration, hasAudio)
            : new VideoInfo(width.GetInt32(), height.GetInt32(), duration, hasAudio);
    }

    private static string? TextOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : null;

    // A phone stores an upright video sideways with a rotation beside it, and ffmpeg applies it when it decodes
    private static bool IsSideways(JsonElement stream) =>
        stream.TryGetProperty("side_data_list", out var sideData)
        && sideData.EnumerateArray().Any(entry =>
            entry.TryGetProperty("rotation", out var rotation) && Math.Abs((int)Math.Round(rotation.GetDouble())) % 180 == 90);

    /// <summary>The moments where the picture changes to another scene.</summary>
    public static async Task<IReadOnlyList<double>> FindCutsAsync(string source)
    {
        var (exitCode, _, log) = await RunAsync("ffmpeg",
            [
                "-nostdin", "-nostats", "-threads", "1", .. Input(source),
                "-vf", $"scale=480:-2,select='gt(scene,{SceneChangeScore.ToString(CultureInfo.InvariantCulture)})',showinfo",
                "-an", "-f", "null", "-",
            ], TimeSpan.FromMinutes(10));

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"Finding the scene changes failed: {Tail(log, source)}");
        }

        return FrameTime().Matches(log)
            .Select(match => double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) - CutLead)
            .Where(at => at > 0)
            .ToList();
    }

    [GeneratedRegex(@"pts_time:(\d+(?:\.\d+)?)")]
    private static partial Regex FrameTime();

    /// <summary>One frame as a JPEG file.</summary>
    public static async Task<byte[]?> FrameAsync(string source, double at, string path)
    {
        var (exitCode, _, _) = await RunAsync("ffmpeg",
            [
                "-nostdin", "-y", "-threads", "1", "-ss", at.ToString("0.###", CultureInfo.InvariantCulture), .. Input(source),
                "-frames:v", "1", "-vf", "scale=640:-2", "-q:v", "4", path,
            ], TimeSpan.FromMinutes(1));

        return exitCode == 0 && File.Exists(path) ? await File.ReadAllBytesAsync(path) : null;
    }

    /// <summary>Writes the cropped video as an MP4.</summary>
    public static async Task ExportAsync(string source, VideoInfo video, CropWindow window, IReadOnlyList<CropKey> keys, Shape shape, string output)
    {
        string slide = Crop.OffsetExpression(keys, window.SlidesX ? video.Width : video.Height, window.SlidesX ? window.Width : window.Height);
        string x = window.SlidesX ? $"'{slide}'" : $"{window.CrossOffset}";
        string y = window.SlidesX ? $"{window.CrossOffset}" : $"'{slide}'";

        List<string> arguments =
        [
            "-nostdin", "-y", "-threads", "1", .. Input(source), "-filter_threads", "1",
            "-vf", $"crop=w={window.Width}:h={window.Height}:x={x}:y={y},scale={shape.Width}:{shape.Height}:flags=lanczos,setsar=1,format=yuv420p",
            "-map", "0:v:0", "-map", "0:a:0?", "-c:a", "aac", "-b:a", "192k",
            // One thread and a short lookahead keep the encoder inside a small container's memory
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "19", "-threads", "1", "-rc-lookahead", "10",
            "-movflags", "+faststart", output,
        ];

        var (exitCode, _, log) = await RunAsync("ffmpeg", arguments, TimeSpan.FromMinutes(30));

        if (exitCode != 0 || !File.Exists(output))
        {
            throw new InvalidOperationException($"The export failed: {Tail(log, source)}");
        }
    }

    private static string Tail(string log, string source)
    {
        string text = Scrub(log, source);
        return text.Length > 600 ? text[^600..] : text;
    }

    private static async Task<(int ExitCode, string Output, string Log)> RunAsync(string program, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        }) ?? throw new InvalidOperationException($"{program} did not start");

        using var deadline = new CancellationTokenSource(timeout);

        try
        {
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            string log = await process.StandardError.ReadToEndAsync(deadline.Token);
            string text = await output;
            await process.WaitForExitAsync(deadline.Token);
            return (process.ExitCode, text, log);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{program} took longer than {timeout.TotalMinutes:0} minutes");
        }
    }
}
