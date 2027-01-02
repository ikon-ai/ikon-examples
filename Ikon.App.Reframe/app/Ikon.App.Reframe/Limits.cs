/// <summary>What costs money or room and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A video stored for the person.</summary>
    Upload,

    /// <summary>The frames of one video read by the vision model. Every new video starts one.</summary>
    Search,

    /// <summary>A video encoded again, which takes minutes of a processor.</summary>
    Export,
}

/// <summary>How much one person gets in a day (UTC), and how much the app keeps for them.</summary>
internal static class Limits
{
    public const long MaxUploadBytes = 500L * 1024 * 1024;
    public const double MaxMinutes = 5;

    /// <summary>The most videos a person has stored at once.</summary>
    public const int MostKept = 8;

    /// <summary>The most frames the vision model sees of one video, in calls of <see cref="FramesPerCall"/>.</summary>
    public const int MostFrames = 80;

    public const int FramesPerCall = 40;

    /// <summary>A video whose owner has not opened the app for this long is deleted, with its export.</summary>
    public const int DaysKept = 90;

    /// <summary>An upload that never arrived is deleted after this long.</summary>
    public const int DaysUnfinished = 1;

    public static int Most(Costly what) => what switch
    {
        Costly.Upload => 10,
        _ => 20,
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Upload => $"You have added {Most(what)} videos today. Add more tomorrow.",
        Costly.Search => $"Reframe has looked for the subject {Most(what)} times today. Drag the frame onto the subject, or try again tomorrow.",
        _ => $"You have exported {Most(what)} times today. Export more tomorrow.",
    };

    /// <param name="kept">How many videos the person has stored now.</param>
    public static string? WhyNotAnother(int kept) =>
        kept < MostKept ? null : $"You have {MostKept} videos here. Delete one to add another.";

    /// <returns>Why a video that was read is not taken, or null.</returns>
    public static string? WhyNotVideo(VideoInfo video) =>
        video.Duration > MaxMinutes * 60 ? $"Videos can be up to {MaxMinutes:0} minutes long. This one was not kept." : null;

    /// <summary>Whether a stored video has been left for too long. A video is used when its owner opens the app.</summary>
    /// <param name="isFinished">False for an upload that began and never arrived.</param>
    public static bool IsLeft(DateTime usedAt, bool isFinished, DateTime now) =>
        now - usedAt > TimeSpan.FromDays(isFinished ? DaysKept : DaysUnfinished);

    /// <summary>
    /// Whether files that no row points at may be deleted yet. Videos from before videos had rows get their rows when their
    /// owner next opens the app, so the first sweep after that change only notes its time, and nothing is deleted until
    /// everybody has had <see cref="DaysKept"/> days to come back.
    /// </summary>
    /// <param name="firstSweep">When the clean-up first ran with this rule, which the database keeps.</param>
    public static bool MaySweepStrays(DateTime firstSweep, DateTime now) => now - firstSweep >= TimeSpan.FromDays(DaysKept);

    /// <summary>The user ids of the people whose files these are, from the paths users/{user id}/….</summary>
    public static IReadOnlyList<string> OwnersOf(IEnumerable<string> paths) =>
        [.. paths.Select(path => path.Split('/') is ["users", var user, _, ..] ? user : "").Where(user => user.Length > 0).Distinct()];

    /// <summary>
    /// The files under users/ to delete because no row points at them: videos from before videos had rows, whose owner never
    /// came back to get them rows, and what a deletion that ran in another instance left behind. A person's files go together,
    /// and only when the newest of them is older than <see cref="DaysKept"/> days, so nobody who still adds videos loses one.
    /// </summary>
    /// <param name="files">Every file under users/ with when it was last written. A file without a time counts as new.</param>
    /// <param name="pointedAt">The paths that a row points at: its video and its export.</param>
    public static IReadOnlyList<string> Strays(IEnumerable<(string Path, DateTimeOffset? At)> files, IReadOnlySet<string> pointedAt, DateTimeOffset now) =>
    [
        .. files.GroupBy(f => f.Path.Split('/') is ["users", var user, ..] ? user : "")
            .Where(person => person.Key.Length > 0 && person.All(f => f.At is { } at && now - at > TimeSpan.FromDays(DaysKept)))
            .SelectMany(person => person.Select(f => f.Path).Where(path => !pointedAt.Contains(path))),
    ];

    /// <summary>
    /// The files of one person's list of videos from before the lists were rows, when nothing has written them for
    /// <see cref="DaysKept"/> days. A list moves to the table when its person comes, and its file is written then.
    /// </summary>
    /// <param name="files">The files of that person's stored state with when each was last written. A file without a time counts as new.</param>
    /// <param name="stableId">The id under which the platform stores the list, which ends the path of its file.</param>
    public static IReadOnlyList<string> OldLists(IEnumerable<(string Path, DateTime? Modified)> files, string stableId, DateTimeOffset now) =>
        [.. files.Where(f => f.Path.EndsWith("/" + stableId, StringComparison.Ordinal) && f.Modified is { } modified && now.UtcDateTime - modified.ToUniversalTime() > TimeSpan.FromDays(DaysKept)).Select(f => f.Path)];
}
