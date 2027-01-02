/// <summary>Where the subject is in each frame, as the vision model reads it.</summary>
public sealed class SubjectReading
{
    public List<SubjectInFrame> Frames { get; set; } = [];
}

public sealed class SubjectInFrame
{
    /// <summary>The frame's number in the order the frames were attached, from 1.</summary>
    public int Frame { get; set; }

    /// <summary>The subject's centre along the asked axis, 0 at the left or top edge and 1 at the right or bottom.</summary>
    public double Centre { get; set; }
}

// Reads a video, finds its scenes and sets the first crop, with no input from the person
public partial class ReframeApp
{
    private void StartPreparing(string filmId)
    {
        _ = Task.Run(async () =>
        {
            await using var work = await app.BackgroundWork.StartAsync();
            await _decoding.WaitAsync();
            string folder = Directory.CreateTempSubdirectory("reframe-").FullName;

            try
            {
                await PrepareAsync(filmId, folder);
            }
            catch (Exception ex)
            {
                Log.Instance.Warning($"Reframe could not read film {filmId}: {ex.GetType().Name}");
                Update(filmId, film => film with { State = VideoState.Failed });
            }
            finally
            {
                _decoding.Release();
                Directory.Delete(folder, recursive: true);
            }
        });
    }

    private async Task PrepareAsync(string filmId, string folder)
    {
        if (FilmOf(filmId) is not { } film)
        {
            return;
        }

        string source = await SourceForToolsAsync(film, folder);
        var video = await Ffmpeg.ProbeAsync(source);

        if (video is null)
        {
            Update(filmId, live => live with { State = VideoState.Failed });
            return;
        }

        // A video the app does not take is not kept either
        if (Limits.WhyNotVideo(video) is { } reason)
        {
            await RemoveAsync(film);
            _error.Value = reason;
            return;
        }

        Update(filmId, live => live with
        {
            State = VideoState.FindingSubject,
            Shape = live.State == VideoState.Reading && video.Height > video.Width ? "16:9" : live.Shape,
            Width = video.Width,
            Height = video.Height,
            Duration = video.Duration,
            HasAudio = video.HasAudio,
        });

        var cuts = await Ffmpeg.FindCutsAsync(source);
        Update(filmId, live => live with { Cuts = cuts });

        if (FilmOf(filmId) is { } current)
        {
            await FindSubjectAsync(current, source, folder);
        }

        Update(filmId, live => live with { State = VideoState.Ready });
    }

    private async Task FindSubjectAgainAsync(Film film, string shape)
    {
        _error.Value = "";
        Edit(film, live => live with { Shape = shape, State = VideoState.FindingSubject });
        await using var work = await app.BackgroundWork.StartAsync();
        await _decoding.WaitAsync();
        string folder = Directory.CreateTempSubdirectory("reframe-").FullName;

        try
        {
            await FindSubjectAsync(film with { Shape = shape }, await SourceForToolsAsync(film, folder), folder);
        }
        finally
        {
            Update(film.Id, live => live with { State = VideoState.Ready });
            _decoding.Release();
            Directory.Delete(folder, recursive: true);
        }
    }

    private async Task FindSubjectAsync(Film film, string source, string folder)
    {
        int erasures = _erasures;

        try
        {
            if (await WhyNotAsync(Costly.Search) is { } reason)
            {
                _error.Value = reason;
                return;
            }

            var scenes = Crop.Scenes(film.Cuts ?? [], film.Duration);
            var frames = await FramesAsync(scenes, source, folder);
            bool slidesX = SlidesX(film);

            // The person deleted their data while the frames were cut out, so no frame of theirs goes to the model
            if (erasures != _erasures)
            {
                return;
            }

            var calls = frames.Chunk(Limits.FramesPerCall).Select(chunk => ReadSubjectsAsync(chunk, slidesX));
            var sightings = (await Task.WhenAll(calls)).SelectMany(found => found).ToList();
            var keys = Crop.FitKeys(scenes, sightings);

            Log.Instance.Debug($"Reframe set the crop of film {film.Id}: {string.Join(", ", keys)}");

            if (keys.Count > 0)
            {
                Update(film.Id, live => live with { Keys = keys, Exported = false });
                return;
            }
        }
        catch (Exception ex)
        {
            Log.Instance.Warning($"Reframe could not find the subject of film {film.Id}: {ex.GetType().Name}");
        }

        // The video can still be cropped by hand
        _error.Value = "The subject was not found. Drag the frame onto the subject.";
    }

    private static async Task<List<(int Scene, double At, byte[] Jpeg)>> FramesAsync(
        List<(double From, double To)> scenes, string source, string folder)
    {
        var moments = Crop.Moments(scenes, Limits.MostFrames);
        var frames = new List<(int Scene, double At, byte[] Jpeg)>();

        foreach (var (scene, at) in moments)
        {
            if (await Ffmpeg.FrameAsync(source, at, Path.Combine(folder, "frame.jpg")) is { } jpeg)
            {
                frames.Add((scene, at, jpeg));
            }
        }

        return frames;
    }

    // The model sees many frames in one call, so it reads the same subject the same way in each
    private static async Task<List<(int Scene, double At, double Centre)>> ReadSubjectsAsync(
        (int Scene, double At, byte[] Jpeg)[] frames, bool slidesX)
    {
        var context = new LLMContext().Add(new MessageBlock(MessageBlockRole.User,
            [.. frames.Select(frame => (IMessagePart)new ImagePart(frame.Jpeg, "image/jpeg"))]));

        string axis = slidesX
            ? "horizontal centre as a fraction of the frame's width: 0 at the left edge, 0.5 in the middle, 1 at the right edge"
            : "vertical centre as a fraction of the frame's height: 0 at the top edge, 0.5 in the middle, 1 at the bottom edge";

        var reading = await Emerge.Run<SubjectReading>(LLMModel.Claude55Sonnet, context, pass =>
        {
            pass.Command = $"""
                These are {frames.Length} frames from one video, in order, numbered from 1. Each will be cropped to a
                {(slidesX ? "narrower" : "shorter")} picture that must keep the subject in view.

                For every frame, give the subject's {axis}.

                The subject is what a viewer's eye goes to. For a person, an animal or a character it is the face, even
                when the body fills most of the frame. When several share a frame, take the one who is acting or talking.
                In a view with no subject, take what the composition leads to. Stay with the same subject across
                neighbouring frames that show the same scene. Give a position for every frame.
                """;
        });

        return reading.Frames
            .Where(found => found.Frame >= 1 && found.Frame <= frames.Length)
            .Select(found => (frames[found.Frame - 1].Scene, frames[found.Frame - 1].At, Math.Clamp(found.Centre, 0, 1)))
            .ToList();
    }

    // ffmpeg reads an uploaded video over its URL, so the container never holds a copy of it
    private async Task<string> SourceForToolsAsync(Film film, string folder)
    {
        if (!film.IsSample)
        {
            return await app.Files.Private.GetUrlAsync(film.SourcePath);
        }

        string path = Path.Combine(folder, film.SourcePath);
        await File.WriteAllBytesAsync(path, await app.Files.Public.ReadBytesAsync(film.SourcePath));
        return path;
    }
}
