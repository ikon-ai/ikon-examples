namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: long-audio-transcript — see docs/patterns/long-audio-transcript.md.
// `app` is the App's primary-constructor handle. The gallery has no stored recording to cut, so the
// demo draws a sample job part way through, with one part that failed.
internal sealed class LongAudioTranscript(IAppBase app) : IPatternDemo
{
    public string Slug => "long-audio-transcript";
    public string Title => "Transcript of a long recording";
    public string Category => "Voice & audio";

    private static readonly TranscriptJob SampleJob = new(Guid.Empty, "recordings/sample.mp3", false,
    [
        new Part(TimeSpan.Zero, TimeSpan.FromSeconds(301), [
            new TranscriptSegment { Start = TimeSpan.FromSeconds(1), End = TimeSpan.FromSeconds(6), Text = "Welcome, everyone, to the annual meeting." },
            new TranscriptSegment { Start = TimeSpan.FromSeconds(7), End = TimeSpan.FromSeconds(12), Text = "First on the agenda is last year's budget." },
        ], false),
        new Part(TimeSpan.FromSeconds(301), TimeSpan.FromSeconds(598), null, true),
        new Part(TimeSpan.FromSeconds(598), TimeSpan.FromSeconds(903), null, false),
    ]);

    public void RenderDemo(IView view) => RenderJob((UIView)view, _job.Value ?? SampleJob);

    #region example:pattern-long-audio-transcript
    // Lines is null until the part is transcribed; Failed marks a part that could not be transcribed
    private sealed record Part(TimeSpan Start, TimeSpan End, IReadOnlyList<TranscriptSegment>? Lines, bool Failed);

    // Id ties each part's result to its job, so a part of an earlier upload never writes into a newer one
    private sealed record TranscriptJob(Guid Id, string RecordingPath, bool FindingPauses, IReadOnlyList<Part> Parts, string? Error = null);

    // A part is about five minutes, so its request finishes well within PartTimeout
    private static readonly TimeSpan PartLength = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PauseSearch = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan PartTimeout = TimeSpan.FromMinutes(3);
    private const int MaxAttempts = 3;
    private const int PartsAtOnce = 3;

    // Per user, so a reload or a second tab finds the job
    private readonly UserReactive<TranscriptJob?> _job = new();

    // Call with the user id where there is a scope (ReactiveScope.UserId), for example from the upload's
    // onUploadComplete, which stored the recording at recordingPath in app.Files.Private
    private void StartTranscript(string userId, string recordingPath) =>
        Task.Run(() => TranscribeAsync(userId, recordingPath, app.StoppingToken)).ObserveInBackground();

    private async Task TranscribeAsync(string userId, string recordingPath, CancellationToken ct)
    {
        // Keeps the instance running after the person closes the page
        await using var work = await app.BackgroundWork.StartAsync(TimeSpan.FromHours(2), "transcript");
        var jobId = Guid.NewGuid();
        _job.SetFor(userId, new TranscriptJob(jobId, recordingPath, true, []));
        List<Part> parts;

        try
        {
            var (duration, pauses) = await FindPausesAsync(await SignedUrlAsync(recordingPath), ct);
            var cuts = CutPoints(duration, pauses);
            parts = [.. cuts.Zip(cuts.Skip(1), (start, end) => new Part(start, end, null, false))];
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The page shows the error, and the person can upload the file again
            Log.Instance.Warning($"Reading {recordingPath} for a transcript failed: {ex.Message}");
            _job.UpdateFor(userId, current => current?.Id == jobId ? current with { FindingPauses = false, Error = "Couldn't read the recording. Check the file and upload it again." } : current);
            return;
        }

        _job.UpdateFor(userId, current => current?.Id == jobId ? current with { FindingPauses = false, Parts = parts } : current);
        await TranscribePartsAsync(userId, jobId, Enumerable.Range(0, parts.Count).ToList(), ct);
    }

    // Clears the failed marks before anything starts, so a second click finds no failed part to start again
    private void RetryFailedParts(string userId, Guid jobId)
    {
        List<int> failed = [];
        _job.UpdateFor(userId, current =>
        {
            if (current?.Id != jobId)
            {
                return current;
            }

            failed = [.. current.Parts.Select((part, index) => (part, index)).Where(item => item.part.Failed).Select(item => item.index)];
            return current with { Parts = [.. current.Parts.Select(part => part with { Failed = false })] };
        });

        if (failed.Count > 0)
        {
            Task.Run(() => TranscribePartsAsync(userId, jobId, failed, app.StoppingToken)).ObserveInBackground();
        }
    }

    private async Task TranscribePartsAsync(string userId, Guid jobId, IReadOnlyList<int> indexes, CancellationToken ct)
    {
        await using var work = await app.BackgroundWork.StartAsync(TimeSpan.FromHours(2), "transcript");
        using var recognizer = new SpeechRecognizer(SpeechRecognizerModel.WhisperLarge3Turbo);
        using var gate = new SemaphoreSlim(PartsAtOnce);

        await Task.WhenAll(indexes.Select(async index =>
        {
            await gate.WaitAsync(ct);

            try
            {
                // A newer upload replaced this job, so its parts are not needed any more
                if (_job.ValueFor(userId) is not { } job || job.Id != jobId)
                {
                    return;
                }

                var part = job.Parts[index];
                Part done;

                try
                {
                    done = part with { Lines = await TranscribePartAsync(recognizer, job.RecordingPath, part.Start, part.End, ct), Failed = false };
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    // The other parts go on: the person sees a gap with its times and can try this part again
                    Log.Instance.Warning($"Transcribing {job.RecordingPath} at {part.Start} failed, the part is left out: {ex.Message}");
                    done = part with { Failed = true };
                }

                // Parts finish in any order; each keeps its place, so the transcript stays in time order
                _job.UpdateFor(userId, current => current?.Id == jobId ? current with { Parts = [.. current.Parts.Select((p, i) => i == index ? done : p)] } : current);
            }
            finally
            {
                gate.Release();
            }
        }));
    }

    private async Task<IReadOnlyList<TranscriptSegment>> TranscribePartAsync(SpeechRecognizer recognizer, string recordingPath, TimeSpan start, TimeSpan end, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                // The signed URL expires, so each attempt asks for a new one
                var audio = await CutAsync(await SignedUrlAsync(recordingPath), start, end - start, ct);
                var transcript = await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig
                {
                    Data = audio,
                    MimeType = "audio/mpeg",
                    Timestamps = SpeechTimestamps.Segment,
                    Timeout = PartTimeout,
                }, ct);

                // Timings count from the part's own start; adding it gives the time in the recording
                return [.. transcript.Segments.Select(line => line with { Start = line.Start + start, End = line.End + start })];
            }
            catch (RetryableAIException ex) when (attempt < MaxAttempts)
            {
                var delay = ex.RetryAfter ?? TimeSpan.FromSeconds(5 * attempt);
                Log.Instance.Warning($"Transcribing {recordingPath} at {start} failed (attempt {attempt} of {MaxAttempts}), retrying in {delay.TotalSeconds:F0} s: {ex.Message}");
                await Task.Delay(delay, ct);
            }
        }
    }

    private async Task<string> SignedUrlAsync(string recordingPath) =>
        (await Asset.Instance.GetMetadataAsync(app.Files.Private.GetAssetUri(recordingPath))).Url
        ?? throw new InvalidOperationException($"No URL for {recordingPath}");

    // Reads the whole recording once, decoding only the audio, and returns its length and the middle of each pause
    private static async Task<(TimeSpan Duration, List<TimeSpan> Pauses)> FindPausesAsync(string url, CancellationToken ct)
    {
        // Decoding runs much faster than the audio plays, so even a long recording takes a few minutes at most
        var (_, log) = await RunFfmpegAsync(["-hide_banner", "-nostats", "-i", url, "-vn", "-af", "silencedetect=noise=-35dB:d=0.4", "-f", "null", "-"], TimeSpan.FromMinutes(15), ct);
        var duration = TimeSpan.Zero;
        var pauses = new List<TimeSpan>();

        foreach (var line in log.Split('\n'))
        {
            // Read by hand, because TimeSpan.Parse refuses 24 hours or more
            if (Regex.Match(line, @"Duration: (\d+):(\d\d):(\d\d\.\d+)") is { Success: true } total)
            {
                duration = TimeSpan.FromHours(int.Parse(total.Groups[1].Value, CultureInfo.InvariantCulture))
                    + TimeSpan.FromMinutes(int.Parse(total.Groups[2].Value, CultureInfo.InvariantCulture))
                    + TimeSpan.FromSeconds(double.Parse(total.Groups[3].Value, CultureInfo.InvariantCulture));
            }
            else if (Regex.Match(line, @"silence_end: ([\d.]+) \| silence_duration: ([\d.]+)") is { Success: true } pause)
            {
                double end = double.Parse(pause.Groups[1].Value, CultureInfo.InvariantCulture);
                double pauseLength = double.Parse(pause.Groups[2].Value, CultureInfo.InvariantCulture);
                pauses.Add(TimeSpan.FromSeconds(end - pauseLength / 2));
            }
        }

        // Without a length the cut points cannot be worked out. Some live recordings have none in their header
        if (duration == TimeSpan.Zero)
        {
            throw new InvalidOperationException("ffmpeg reported no duration");
        }

        return (duration, pauses);
    }

    // A cut about every PartLength, at the pause nearest to it, so no word is cut in two
    private static List<TimeSpan> CutPoints(TimeSpan duration, IReadOnlyList<TimeSpan> pauses)
    {
        var cuts = new List<TimeSpan> { TimeSpan.Zero };

        while (duration - cuts[^1] > PartLength + PauseSearch)
        {
            var target = cuts[^1] + PartLength;
            var nearest = pauses.Where(pause => (pause - target).Duration() <= PauseSearch).OrderBy(pause => (pause - target).Duration());
            cuts.Add(nearest.Any() ? nearest.First() : target);
        }

        cuts.Add(duration);
        return cuts;
    }

    // One part as mono 16 kHz MP3, about 2 MB for five minutes, read from the URL without a local copy
    private static async Task<byte[]> CutAsync(string url, TimeSpan start, TimeSpan length, CancellationToken ct)
    {
        string Seconds(TimeSpan time) => time.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture);
        var (audio, _) = await RunFfmpegAsync(["-loglevel", "error", "-ss", Seconds(start), "-t", Seconds(length), "-i", url, "-vn", "-ac", "1", "-ar", "16000", "-b:a", "48k", "-f", "mp3", "pipe:1"], TimeSpan.FromMinutes(2), ct);
        return audio;
    }

    private static async Task<(byte[] Output, string Log)> RunFfmpegAsync(string[] arguments, TimeSpan timeout, CancellationToken ct)
    {
        var start = new ProcessStartInfo("ffmpeg") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };

        // ArgumentList passes the signed URL as one argument, with no quoting to get wrong
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        using var output = new MemoryStream();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);

        // Read both pipes at the same time, because ffmpeg blocks when its stderr pipe is full
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        string log;

        try
        {
            await process.StandardOutput.BaseStream.CopyToAsync(output, deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
        }
        finally
        {
            // After a timeout or a failed read ffmpeg still runs; killing it also ends its stderr
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            log = await stderr;
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffmpeg exited with {process.ExitCode}: {log.Trim()}");
        }

        return (output.ToArray(), log);
    }

    private void RenderJob(UIView view, TranscriptJob? job)
    {
        view.Column(["w-full gap-3"], content: view =>
        {
            if (job == null)
            {
                view.EmptyState([EmptyState.RootSm], title: "No transcript yet", description: "Upload a recording to transcribe it.");
                return;
            }

            if (job.Error != null)
            {
                view.Alert(job.Error, tone: SemanticTone.Error);
                return;
            }

            int done = job.Parts.Count(part => part.Lines != null);
            int failed = job.Parts.Count(part => part.Failed);

            // A failed part waits for the person, so the progress shows only while a part is still being transcribed
            bool transcribing = job.Parts.Any(part => part.Lines == null && !part.Failed);

            if (job.FindingPauses)
            {
                view.Text([Text.Body], "Finding the pauses in the recording");
            }
            else if (transcribing)
            {
                view.Text([Text.Body], $"Transcribed {done} of {job.Parts.Count} parts");
                view.Progress(value: done * 100.0 / job.Parts.Count);
            }

            if (failed > 0)
            {
                var userId = ReactiveScope.UserId;
                view.Button([Button.OutlineMd, "self-start"], text: $"Try the {failed} failed part{(failed == 1 ? "" : "s")} again",
                    onClick: () =>
                    {
                        RetryFailedParts(userId, job.Id);
                        return Task.CompletedTask;
                    });
            }

            foreach (var part in job.Parts)
            {
                if (part.Failed)
                {
                    view.Text([Text.Caption, "text-error-primary"], $"{part.Start:h\\:mm\\:ss}–{part.End:h\\:mm\\:ss} couldn't be transcribed");
                    continue;
                }

                foreach (var line in part.Lines ?? [])
                {
                    view.Text([Text.Body], $"{line.Start:h\\:mm\\:ss}  {line.Text}");
                }
            }
        });
    }
    #endregion
}
