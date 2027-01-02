/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A question that a model answers.</summary>
    Question,

    /// <summary>A question asked aloud: one press of the microphone, heard by a speech recognizer.</summary>
    Talk,

    /// <summary>An answer read aloud.</summary>
    Voice,

    /// <summary>An answer given a link, which a safety model reads first.</summary>
    Link,

    /// <summary>A document added. It costs no AI, but reading a large PDF is work.</summary>
    Document,
}

/// <summary>How much one person gets in a day of each thing that costs money.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Question => 40,
        Costly.Talk => 30,
        Costly.Voice => 20,
        Costly.Link => 10,
        _ => 20,
    };

    /// <summary>What a person is told when the count could not be saved, so the paid service is not used. The text does not say that the day's limit is reached.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Link => "A link can't be made right now. Try again in a moment.",
        Costly.Voice => "The answer can't be read aloud right now. Try again in a moment.",
        Costly.Talk => "The microphone can't be used right now. You can type your question.",
        Costly.Document => "A document can't be added right now. Try again in a moment.",
        _ => "Questions can't be answered right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Question => $"You have used all {Most(what)} questions for today, the most for one person. Ask again tomorrow.",
        Costly.Talk => "You have used all your spoken questions for today. You can type your question.",
        Costly.Voice => "You have used all your answers read aloud for today.",
        Costly.Link => "You have used all your links for today.",
        _ => "You have used all your new documents for today.",
    };
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"footnote forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be an id at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: > 0 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();

    public const int LongestName = 60;
    public const int LongestQuestion = 300;

    /// <summary>A name that a person gave a document, without marks that do not print, and of a length that fits a tab.</summary>
    public static string Name(string? name) => Cut(Tidy(name ?? "", @"[\p{C}<>]+"), LongestName) is { Length: > 0 } tidy ? tidy : "Document";

    /// <summary>A question as it is asked and kept: one line, of a length that a person types.</summary>
    public static string Question(string? question) => Cut(Tidy(question ?? "", @"[\p{C}\s]+"), LongestQuestion);

    private static string Tidy(string text, string unwanted)
    {
        // Far more than is kept, so that the pattern never runs over a megabyte of pasted marks
        var near = text.Length > LongestQuestion * 8 ? Cut(text, LongestQuestion * 8) : text;
        return Regex.Replace(near, unwanted, " ", RegexOptions.None, TimeSpan.FromMilliseconds(250)).Trim();
    }

    /// <summary>The beginning of a text, cut between two characters and never inside one: an emoji is two code units, and half of one can't be saved.</summary>
    public static string Cut(string text, int most) => text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)].Trim();
}

/// <summary>A place that one thing at a time may have, such as the reading of a document. Whoever takes it gets a hold, and only that hold gives the place back:
/// a failure that is reported late for an earlier holder does not free the place of the one that has it now.</summary>
public sealed class OneAtATime
{
    /// <param name="Page">The page that took the place.</param>
    /// <param name="Since">When it was taken. What is saved in the end began then, not when its file had arrived.</param>
    public sealed record Hold(int Page, DateTimeOffset Since);

    private Hold? _held;

    public bool IsTaken => Volatile.Read(ref _held) != null;

    /// <returns>The hold, or null when the place is taken.</returns>
    public Hold? Take(int page, DateTimeOffset now)
    {
        var hold = new Hold(page, now);
        return Interlocked.CompareExchange(ref _held, hold, null) == null ? hold : null;
    }

    /// <summary>The hold of a page, when that page has the place.</summary>
    public Hold? Of(int page) => Volatile.Read(ref _held) is { } held && held.Page == page ? held : null;

    /// <returns>False when the hold no longer has the place.</returns>
    public bool Release(Hold? hold) => hold != null && ReferenceEquals(Interlocked.CompareExchange(ref _held, null, hold), hold);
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

    // A site by any ending: letters, a dot and two or more small letters ("example.nl", "report.pdf"). The endings in the list count in capitals too
    [GeneratedRegex(@"://|@|\b[Ww][Ww][Ww]\.|(?<![\p{L}\p{N}-])[\p{L}\p{N}-]{2,}\.(?:[a-z]{2,24}(?![\p{L}\p{N}])|(?i:com|net|org|io|co|app|dev|ai|info|biz|me|ly|eu|uk|de|fi|fr|se|us|ru|cn|xyz|site|online|link|top)\b)|\b(?i:dot|at)\s+(?i:com|net|org|gmail|hotmail|outlook|yahoo)\b", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Reach { get; }

    // Eight digits or more, with the marks that phone numbers are written with
    [GeneratedRegex(@"\+?\d(?:[\s().-]{0,3}\d){7,}", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Phone { get; }

    // What is written like a phone number and is none: a date, a time, an amount with a decimal, and a number in groups of three ("1 250 000")
    [GeneratedRegex(@"\b\d{1,4}([./-])\d{1,2}\1\d{1,4}\b|\b\d{1,2}:\d{2}(:\d{2})?\b|(?<!\d[ \u00A0\u202F.,])\b[1-9]\d{0,2}(?:[ \u00A0\u202F.,]\d{3})+(?:[.,]\d+)?(?![ \u00A0\u202F.,]?\d)|\b\d+[.,]\d+\b", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex NoPhone { get; }

    /// <param name="scores">What a moderation model found, from 0 to 1. An empty list does not pass, and neither does a score that is not a number.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count > 0 && found.All(s => s.Score < Limit);
    }

    /// <summary>The first thing in a text that could reach a person or a site: a link, an address, a phone number. Null when there is none.</summary>
    public static string? Address(string text) =>
        Reach.Match(text) is { Success: true } found ? found.Value : Phone.Match(NoPhone.Replace(text, " \u2022 ")) is { Success: true } phone ? phone.Value.Trim() : null;
}
