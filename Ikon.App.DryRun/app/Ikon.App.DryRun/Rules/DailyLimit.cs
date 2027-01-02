/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A rehearsal that is started.</summary>
    Rehearsal,

    /// <summary>One stretch of speech at the open microphone, which a recognizer turns into words.</summary>
    Stretch,

    /// <summary>Something a model writes: a turn of the other side, or the comments after a rehearsal.</summary>
    Thought,

    /// <summary>A line that a model wrote, made into sound.</summary>
    Line,

    /// <summary>Something a moderation model reads.</summary>
    Check,

    /// <summary>A debrief that is given a link.</summary>
    Share,

    /// <summary>One of the app's own lines made into sound. Counted for the whole app and day, not for a person: each is made once and kept as a file.</summary>
    Clip,
}

/// <summary>How much one person gets in a day of each thing that costs money, and how long one rehearsal and one stretch of speech may be.</summary>
public static class DailyLimit
{
    /// <summary>A rehearsal ends by itself after this long.</summary>
    public static readonly TimeSpan LongestRehearsal = TimeSpan.FromMinutes(6);

    /// <summary>One stretch of speech is listened to for this long, in seconds.</summary>
    public const double LongestStretch = 45;

    /// <summary>The other side speaks at most this often in one rehearsal, moments tried again included.</summary>
    public const int MostTurns = 40;

    public static int Most(Costly what) => what switch
    {
        Costly.Rehearsal => 10,
        Costly.Stretch => 300,
        Costly.Thought => 400,
        Costly.Line => 300,
        Costly.Check => 60,
        Costly.Clip => 400,
        _ => 20,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Stretch => "The microphone isn't ready. Try again in a moment, or type.",
        Costly.Share => "A link can't be made right now. Try again in a moment.",
        Costly.Thought => "The AI that writes the other side's words can't be reached right now, so the other side answers with ready lines.",
        Costly.Line => "The voice can't be reached right now, so the other side's lines are shown as text.",
        Costly.Clip => "Sound isn't available right now, so the lines are shown as text.",
        _ => "Dry Run isn't ready right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Rehearsal => "You've had your ten rehearsals for today. You can start more tomorrow.",
        Costly.Stretch => "The microphone has reached its limit for today. You can still type.",
        Costly.Share => "You've made as many links as one day allows.",
        Costly.Thought => "The AI has written all it may for you today, so the other side answers with ready lines.",
        Costly.Line => "The voice has reached its limit for today, so the other side's lines are shown as text.",
        Costly.Check => "The safety check has reached its limit for today. Try again tomorrow.",
        Costly.Clip => "Sound isn't available today, so the lines are shown as text.",
        _ => "You've reached the limit for today. Try again tomorrow.",
    };
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"dryrun forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be the id of a debrief at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: > 0 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
}
