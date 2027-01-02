/// <summary>The studio and everything in it, drawn in the browser by frontend-node/src/lib/goodform.</summary>
public static class GoodFormNodes
{
    /// <param name="Tone">"count", "fix", "good", "info" or "warn".</param>
    public sealed record ShownCue(string Text, int No, string Tone);

    /// <param name="FaultBits">The rep's faults, one bit for each value of Fault.</param>
    public sealed record ShownRep(int No, int Score, double Seconds, double Peak, IReadOnlyList<string> Faults, int FaultBits);

    public sealed record ShownWords(string State, string Summary, string Tiredness, string Practise);

    public sealed record ShownReview(
        string Id, string Movement, string Name, bool IsHold, bool IsMine, bool IsShared, bool IsSample, string Saved, string Sum, int Score, double Held, int Best, int Worst,
        string Main, IReadOnlyList<ShownRep> Reps, IReadOnlyList<string> Changes, string Practise, IReadOnlyList<string> Unjudged, ShownWords Words, string At, string Trimmed, string Link,
        int NotCounted, int Lost);

    public sealed record ShownPast(string Id, string Name, string At, int Reps, int Score, double Held, bool IsHold);

    /// <summary>What a page shows.</summary>
    /// <param name="Stage">"home", "set", "review" or "history".</param>
    /// <param name="No">The number of the state. Every press and every frame from the page carries it.</param>
    /// <param name="IsGuest">The person has not signed in, so their sets are tied to this browser.</param>
    public sealed record Studio(
        string Stage, int No, string Movement, string Sample, bool IsCamera, int Reps, ShownCue? Cue, string Note, string Problem, bool IsMuted, bool HasAgreed,
        ShownReview? Review, IReadOnlyList<ShownPast> Past, bool IsMenuOpen, bool IsGuest);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What never changes: the movements, the angles each shows and the joints each fault marks.</summary>
    public static string Kit { get; } = JsonSerializer.Serialize(new
    {
        NotMedical = Lines.NotMedical,
        StopOnPain = Lines.StopOnPain,
        Movements = MoveRules.All.Select(m => new
        {
            Id = m.Movement.ToString(),
            m.Name,
            m.IsHold,
            m.Stands,
            m.Clean,
            m.Counts,
            Angles = m.Angles.Select(a => new { a.Name, A = (int)a.A, At = (int)a.At, C = (int)a.C, Warns = a.Warns.Select(f => (int)f) }),
            Marks = m.Checks.Select(c => new { Fault = (int)c.Fault, Joints = c.Marks.Select(j => (int)j) }),
            Samples = Samples.All.Where(s => s.Movement == m.Movement).Select(s => new { s.Id, s.Label }),
        }),
    }, Json);

    /// <param name="track">The frames of the sample to play, as base64 of Track.Encode.</param>
    /// <param name="clips">The replays of the best and the worst rep and the angles of each (Replays.Angles), as base64 with commas between them.</param>
    /// <param name="summary">The page in a few words, for anybody who reads it as text.</param>
    /// <param name="onTell">Gets a verb, what it is about and the number of the state it was pressed in, with colons between them.</param>
    public static void ShowStudio(this UIView view, Studio studio, string track, string clips, string summary, Func<string, Task> onTell, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "goodform-studio",
            new Dictionary<string, object?>
            {
                ["studio"] = JsonSerializer.Serialize(studio, Json),
                ["kit"] = Kit,
                ["track"] = track,
                ["clips"] = clips,
                ["content"] = summary,
                ["tellId"] = view.CreateAction<string>(args => onTell(args.Value ?? ""), unattended: true),
            },
            file: file,
            line: lineNumber);
}
