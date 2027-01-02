/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A comparison whose changes a model explains.</summary>
    Comparison,

    /// <summary>A question about a change that a model answers.</summary>
    Question,

    /// <summary>A question asked aloud: one press of the microphone, heard by a speech recognizer.</summary>
    Talk,

    /// <summary>A comparison given a link, which a safety model reads first.</summary>
    Link,

    /// <summary>A file or a text read in. It costs no AI, but reading a large PDF is work.</summary>
    Version,
}

/// <summary>How much one person gets in a day of each thing that costs money.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Comparison => 12,
        Costly.Question => 40,
        Costly.Talk => 30,
        Costly.Link => 10,
        _ => 40,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Link => "A link can't be made right now. Try again in a moment.",
        Costly.Talk => "The microphone can't be used right now. You can type your question.",
        Costly.Version => "A file can't be read right now. Try again in a moment.",
        Costly.Comparison => "The changes can't be explained right now. Try again in a moment.",
        _ => "Questions can't be answered right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Comparison => $"You have used all {Most(what)} comparisons for today. You can make more tomorrow.",
        Costly.Question => $"You have used all {Most(what)} questions for today. You can ask more tomorrow.",
        Costly.Talk => $"You have used all {Most(what)} spoken questions for today. You can type your question.",
        Costly.Link => $"You have used all {Most(what)} links for today. You can make more tomorrow.",
        _ => $"You have added {Most(what)} files or texts today, the most in a day. You can add more tomorrow.",
    };
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"redline forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be an id at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: > 0 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();

    /// <summary>A name that a person gave a version, without marks that do not print, and of a length that fits the page.</summary>
    public static string Name(string? name, string otherwise)
    {
        var tidy = Regex.Replace(name ?? "", @"[\p{C}<>]+", " ").Trim();
        return tidy.Length == 0 ? otherwise : tidy.Length > 60 ? tidy[..60].Trim() : tidy;
    }
}

/// <summary>What each page is waiting for. Whatever a person does on a page begins a new turn, and a slow read that began in an earlier turn is dropped when it arrives,
/// so it does not replace what the person opened or asked after it.</summary>
public sealed class Turns
{
    private readonly ConcurrentDictionary<int, object> _turns = new();

    /// <summary>Begins a turn on a page and ends the one before it.</summary>
    public object Begin(int page)
    {
        var turn = new object();
        _turns[page] = turn;
        return turn;
    }

    public bool IsStill(int page, object turn) => _turns.TryGetValue(page, out var now) && ReferenceEquals(now, turn);

    public void Leave(int page) => _turns.TryRemove(page, out _);
}

/// <summary>What is going on with each comparison: one thing at a time may write to it, and a deletion ends whatever is under way.</summary>
public sealed class Works
{
    private readonly ConcurrentDictionary<string, object> _busy = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _gone = new();

    /// <summary>Takes the comparison for one piece of work: explaining it, or making or stopping its link.</summary>
    /// <returns>The hold to give back, or null when other work has it.</returns>
    public object? Take(string id)
    {
        var hold = new object();
        return _busy.TryAdd(id, hold) ? hold : null;
    }

    public bool IsTaken(string id) => _busy.ContainsKey(id);

    public void Release(string id, object? hold)
    {
        if (hold != null)
        {
            _busy.TryRemove(new KeyValuePair<string, object>(id, hold));
        }
    }

    /// <summary>Notes that the comparison was deleted.</summary>
    public void Delete(string id, DateTimeOffset at) => _gone.AddOrUpdate(id, at, (_, before) => before > at ? before : at);

    /// <summary>Whether the comparison was deleted since something began: a read that was under way does not put it back on a page.</summary>
    public bool IsDeletedSince(string id, DateTimeOffset since) => _gone.TryGetValue(id, out var at) && since <= at;
}

/// <summary>Writes what belongs to a person, one thing at a time, and nothing from before they deleted their data.</summary>
public sealed class Keeping
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

    /// <summary>Whether the person has deleted their data since something began.</summary>
    public bool IsForgottenSince(string userId, DateTimeOffset since) => _forgotten.TryGetValue(userId, out var at) && since <= at;

    /// <param name="since">When the thing that is being written began, such as the arrival of a file.</param>
    /// <param name="write">Returns what it wrote, or null when it found in the database that the person has deleted their data.</param>
    /// <returns>What was written, or null when the person has deleted their data in the meantime.</returns>
    public async Task<T?> KeepAsync<T>(string userId, DateTimeOffset since, Func<Task<T?>> write) where T : class
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            return IsForgottenSince(userId, since) ? null : await write();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Notes a deletion that another instance has carried out, so that this one writes nothing from before it either.</summary>
    public void Forget(string userId, DateTimeOffset at) => _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);

    /// <param name="at">When the person asked for it.</param>
    public async Task ForgetAsync(string userId, DateTimeOffset at, Func<Task> delete)
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);
            await delete();
        }
        finally
        {
            gate.Release();
        }
    }
}

/// <summary>What may be shown to somebody who did not write it.</summary>
public static partial class Decency
{
    private const double Limit = 0.35;

    private const int PatternTime = 500;

    /// <summary>No address is longer than this. A longer run of letters without a gap is not searched, so that it can't keep a pattern busy.</summary>
    private const int LongestWord = 2000;

    // A site by any ending: letters, a dot and two or more small letters ("example.nl", "report.pdf"). The endings in the list count in capitals too
    [GeneratedRegex(@"://|@|\b[Ww][Ww][Ww]\.|(?<![\p{L}\p{N}-])[\p{L}\p{N}-]{2,}\.(?:[a-z]{2,24}(?![\p{L}\p{N}])|(?i:com|net|org|io|co|app|dev|ai|info|biz|me|ly|eu|uk|de|fi|fr|se|us|ru|cn|xyz|site|online|link|top)\b)|\b(?i:dot)\s+(?i:com|net|org)\b|\b(?i:at)\s+(?i:gmail|hotmail|outlook|yahoo)\b", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Reach { get; }

    // Eight digits or more, with the marks that phone numbers are written with
    [GeneratedRegex(@"\+?\d(?:[\s().-]{0,3}\d){7,}", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Phone { get; }

    // What is written like a phone number and is none: a date or two with a dash between them, a time, an amount with a decimal, and a number in groups of three ("1 250 000", "100.000.000")
    [GeneratedRegex(@"\b\d{1,4}([./-])\d{1,2}\1\d{1,4}\b|\b\d{1,2}:\d{2}(:\d{2})?\b|(?<!\d[ \u00A0\u202F.,])\b[1-9]\d{0,2}(?:[ \u00A0\u202F.,]\d{3})+(?:[.,]\d+)?(?![ \u00A0\u202F.,]?\d)|\b\d+[.,]\d+\b", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex NoPhone { get; }

    [GeneratedRegex(@"\S+", RegexOptions.None, PatternTime)]
    private static partial Regex Run { get; }

    /// <param name="scores">What a moderation model found, from 0 to 1. An empty list does not pass, and neither does a score that is not a number.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count > 0 && found.All(s => s.Score < Limit);
    }

    /// <summary>The first thing in a text that could reach a person or a site: a link, an address, a phone number. Null when there is none.
    /// A sentence that ends without a gap before the next ("the end.The next") reads as a site and is refused too.</summary>
    public static string? Address(string text)
    {
        // The length is looked at before any pattern is
        if (Run.Matches(text).Any(r => r.Length > LongestWord))
        {
            return "";
        }

        return Reach.Match(text) is { Success: true } found ? found.Value : Phone.Match(NoPhone.Replace(text, " \u2022 ")) is { Success: true } phone ? phone.Value.Trim() : null;
    }
}

/// <summary>Decides whether a press of the microphone holds a voice at all, before its sound is sent to a recognizer, which makes words out of silence ("Thank you.").</summary>
public static class Hearing
{
    /// <summary>The loudest half second of a press has to be at least this loud, from 0 to 1. The number is a guess: it was not tried with many microphones.
    /// It is set low, so that a soft voice gets through and the recognizer decides.</summary>
    public const double Quietest = 0.002;

    /// <summary>How loud the loudest half second of a sound is. A person who talks for two seconds of a long press is as loud as one who talks all the time.</summary>
    /// <param name="perSecond">How many samples a second has, for all channels together.</param>
    public static double Loudest(ReadOnlySpan<float> samples, int perSecond)
    {
        var window = Math.Max(1, perSecond / 2);
        double loudest = 0;

        for (var from = 0; from < samples.Length; from += window)
        {
            var part = samples.Slice(from, Math.Min(window, samples.Length - from));
            double sum = 0;

            foreach (var sample in part)
            {
                sum += (double)sample * sample;
            }

            loudest = Math.Max(loudest, Math.Sqrt(sum / part.Length));
        }

        return loudest;
    }

    public static bool IsSilent(ReadOnlySpan<float> samples, int perSecond) => Loudest(samples, perSecond) < Quietest;
}
