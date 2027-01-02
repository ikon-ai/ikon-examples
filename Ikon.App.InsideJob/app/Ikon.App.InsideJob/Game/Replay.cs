/// <summary>A line that was said during a job, at its place in the replay.</summary>
/// <param name="At">Seconds of the night.</param>
public sealed record ReplayLine(float At, string Who, string Words, bool IsBest)
{
    /// <summary>The folder of the person who said it, or null for a guard. It is in no file and reaches no browser.</summary>
    [JsonIgnore]
    public string? By { get; init; }
}

/// <summary>A finished job to look at again, from above and in a hurry.</summary>
/// <param name="Path">For each moment the sneaker and then every guard: floor, x and z in tenths of a metre, and heading in 256ths of a turn, six bytes each.</param>
public sealed record Replay(string Id, string Name, Blueprint Blueprint, int Moments, byte[] Path, IReadOnlyList<ReplayLine> Lines, float Seconds, int TimesWalkedOut, bool IsDone, IReadOnlyList<float> Marks)
{
    public const string Anybody = "Somebody";

    /// <summary>The folder of the person who sneaked. It is in no file and reaches no browser.</summary>
    [JsonIgnore]
    public string? By { get; init; }

    /// <summary>The day it was last opened, as <see cref="DateOnly.DayNumber"/>. Writing it keeps the file from growing old.</summary>
    public int OpenedOn { get; init; }

    /// <summary>The replay as one person may share it: with the guards and their own name and words, and nobody else's.</summary>
    public Replay For(string folder) => this with { Name = By == folder ? Name : Anybody, Lines = [.. Lines.Where(l => l.By == null || l.By == folder)] };

    /// <summary>The replay without somebody who has deleted their data.</summary>
    public Replay Without(string folder) => this with { Name = By == folder ? Anybody : Name, By = By == folder ? null : By, Lines = [.. Lines.Where(l => l.By != folder)] };
}

/// <summary>Writes a job down while it is played.</summary>
public sealed class Recorder(Job job)
{
    public const int BytesEach = 6;
    private const float Between = 0.35f;
    private const int MostMoments = 420;
    private const int MostLines = 12;

    private readonly List<byte[]> _moments = [];
    private readonly List<(ReplayLine Line, int Funny)> _lines = [];
    private readonly List<float> _marks = [];
    private float _last = -1;

    /// <summary>Called after every step.</summary>
    public void Look()
    {
        if (job.Time - _last < Between)
        {
            return;
        }

        _last = job.Time;
        _marks.Add(job.Time);
        var bytes = new byte[BytesEach * (job.Guards.Count + 1)];
        Write(bytes, 0, job.At, job.Heading);

        for (var i = 0; i < job.Guards.Count; i++)
        {
            Write(bytes, i + 1, job.Guards[i].At, job.Guards[i].Heading);
        }

        _moments.Add(bytes);
    }

    /// <param name="by">The folder of the person who said it, or null for a guard.</param>
    public void Say(string who, string words, int funny, string? by = null) => _lines.Add((new ReplayLine(job.Time, who, words, false) { By = by }, funny));

    /// <summary>Somebody has deleted their data, so the night goes on without what they said.</summary>
    public void Forget(string folder) => _lines.RemoveAll(l => l.Line.By == folder);

    public string? BestLine => Best()?.Line.Words;

    /// <param name="by">The folder of the person who sneaked.</param>
    public Replay Finish(string id, string name, string? by = null)
    {
        // A long job keeps every second or third moment, so that every replay is about as long
        var every = Math.Max(1, (int)Math.Ceiling(_moments.Count / (double)MostMoments));
        var kept = Enumerable.Range(0, _moments.Count).Where(i => i % every == 0 || i == _moments.Count - 1).ToArray();
        var best = Best()?.Line;
        var from = Math.Max(0, _lines.Count - MostLines);

        // The best line stays, with the answer to it, however long the night was
        if (_lines.FindIndex(l => ReferenceEquals(l.Line, best)) is >= 0 and var at && at < from)
        {
            from = at;
        }

        return new Replay(id, name, job.Plan.Blueprint, kept.Length, [.. kept.SelectMany(i => _moments[i])],
            [.. _lines.Select(l => l.Line with { IsBest = ReferenceEquals(l.Line, best) }).Skip(from).Take(MostLines)], job.Played, job.TimesWalkedOut, job.Phase == JobPhase.Done, [.. kept.Select(i => _marks[i])]) { By = by };
    }

    /// <summary>Only what the sneaker said counts. When two lines are equally funny, the later one wins.</summary>
    private (ReplayLine Line, int Funny)? Best() => _lines.Any(l => l.Funny > 0) ? _lines.Where(l => l.Funny > 0).Reverse().MaxBy(l => l.Funny) : null;

    private static void Write(byte[] bytes, int index, Spot at, float heading)
    {
        var place = bytes.AsSpan(index * BytesEach);
        place[0] = (byte)at.Floor;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(place[1..], (ushort)Math.Clamp(at.X * 10, 0, ushort.MaxValue));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(place[3..], (ushort)Math.Clamp(at.Z * 10, 0, ushort.MaxValue));
        place[5] = (byte)(int)MathF.Round(heading / MathF.Tau * 256);
    }
}
