/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"shortlist forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be an id at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: > 0 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();

    public const int LongestName = 60;

    // Far more than is kept of a name, and little enough that a pattern never runs over a megabyte of pasted marks
    private const int Near = 2400;

    /// <summary>A name that a person gave a document, without marks that do not print, and of a length that fits a tab.</summary>
    public static string Name(string? name) => Cut(Tidy(name ?? "", @"[\p{C}<>]+"), LongestName) is { Length: > 0 } tidy ? tidy : "Document";

    private static string Tidy(string text, string unwanted)
    {
        var near = text.Length > Near ? Cut(text, Near) : text;
        return Regex.Replace(near, unwanted, " ", RegexOptions.None, TimeSpan.FromSeconds(2)).Trim();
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

    /// <returns>The hold, or null when the place is taken.</returns>
    public Hold? Take(int page, DateTimeOffset now)
    {
        var hold = new Hold(page, now);
        return Interlocked.CompareExchange(ref _held, hold, null) == null ? hold : null;
    }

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
    /// <param name="delete">Deletes the rows. When it throws, nothing was deleted, and the person's things are kept on as before: the time of the deletion is taken back, so what they do next is saved.</param>
    public async Task ForgetAsync(string userId, DateTimeOffset at, Func<Task> delete)
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            var hadBefore = _forgotten.TryGetValue(userId, out var before);
            _forgotten[userId] = hadBefore && before > at ? before : at;

            try
            {
                await delete();
            }
            catch
            {
                if (hadBefore)
                {
                    _forgotten[userId] = before;
                }
                else
                {
                    _forgotten.TryRemove(userId, out _);
                }

                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }
}

/// <summary>How a save of the newest state ended.</summary>
public enum Kept
{
    Saved,

    /// <summary>A newer change exists, which saves itself and carries this one. Nothing was written.</summary>
    Superseded,

    /// <summary>The person deleted their data after the state began, so nothing is kept.</summary>
    Forgotten,

    /// <summary>It could not be written after every attempt.</summary>
    Failed,
}

/// <summary>The newest state of something that is saved a moment after it changes, such as a person's comparison. Every change gets a number, and a save is made for one number:
/// a save whose number is no longer the newest writes nothing, at whichever attempt it finds that out, so a late retry never puts an older state over a newer one.</summary>
public sealed class Latest<T>(T first, DateTimeOffset since)
{
    private readonly Lock _gate = new();
    private T _value = first;
    private long _version;
    private DateTimeOffset _since = since;

    public T Value
    {
        get
        {
            lock (_gate)
            {
                return _value;
            }
        }
    }

    public long Version
    {
        get
        {
            lock (_gate)
            {
                return _version;
            }
        }
    }

    /// <summary>Changes the state. The new state is made before anything is replaced: when making it throws, the state stays as it was.</summary>
    /// <param name="then">Runs under the same lock with the new state, such as putting it on the pages.</param>
    /// <returns>The number of the change.</returns>
    public long Change(Func<T, T> change, Action<T>? then = null)
    {
        lock (_gate)
        {
            var next = change(_value);
            then?.Invoke(next);
            _value = next;
            return ++_version;
        }
    }

    /// <summary>Puts in a state that was read from where it is kept, or an empty one after a deletion. It is newer than every change before it.</summary>
    /// <param name="version">The number that the kept state has. The next change gets a higher one.</param>
    /// <param name="since">When the state began. Nothing in it is from before.</param>
    public long Reset(T value, long version, DateTimeOffset since, Action<T>? then = null)
    {
        lock (_gate)
        {
            then?.Invoke(value);
            _value = value;
            _since = since;
            return _version = Math.Max(_version, version) + 1;
        }
    }

    /// <summary>A new number for the state as it is, so that it is saved again.</summary>
    public long Touch() => Change(value => value);

    /// <summary>What a save that was made for a number writes: the state, when that number is still the newest. Null when a newer change exists.</summary>
    public (T Value, DateTimeOffset Since)? ToSave(long version)
    {
        lock (_gate)
        {
            return version == _version ? (_value, _since) : null;
        }
    }

    /// <summary>Saves the state that a number was given for. The state is taken again at every attempt, inside the person's gate, so an attempt that follows a newer change writes nothing.</summary>
    /// <param name="write">Writes the state with its number, and answers whether it was kept: false when the person has deleted their data since. It refuses a number that is not higher than the one kept.</param>
    /// <param name="pause">Waits before the next attempt, by its number from 1.</param>
    public async Task<Kept> SaveAsync(long version, Keeping keeping, string userId, Func<T, long, DateTimeOffset, Task<bool>> write, Func<int, Task> pause, int attempts, Action<int, Exception>? failed = null)
    {
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                var kept = Kept.Superseded;
                var isForgotten = await keeping.KeepAsync(userId, DateTimeOffset.MaxValue, async () =>
                {
                    if (ToSave(version) is var (value, began))
                    {
                        kept = keeping.IsForgottenSince(userId, began) || !await write(value, version, began) ? Kept.Forgotten : Kept.Saved;
                    }

                    return (object)kept;
                }) == null;
                return isForgotten ? Kept.Forgotten : kept;
            }
            catch (Exception e)
            {
                failed?.Invoke(attempt, e);

                if (attempt < attempts)
                {
                    await pause(attempt);
                }
            }
        }

        return Kept.Failed;
    }
}

/// <summary>Weights that somebody proposes for a shared table, as a link carries them: "5.3.2~1f9c2a". The letters after the weights are made from the ids of the requirements that the weights were set for,
/// so weights that were made for an earlier list of requirements are never put on another list.</summary>
public static class Proposal
{
    public const int Longest = 80;

    private static string Mark(IEnumerable<string> requirements) => Stored.Short(string.Join("\n", requirements))[..6];

    public static string Write(IReadOnlyList<int> weights, IEnumerable<string> requirements) => $"{string.Join(".", weights)}~{Mark(requirements)}";

    /// <returns>The weights, one for each requirement in order, or null when there are none to use. <c>IsStale</c> says that weights were given and were made for another list of requirements.</returns>
    public static (IReadOnlyList<int>? Weights, bool IsStale) Read(string? written, IReadOnlyList<string> requirements)
    {
        if (written is not { Length: > 0 and <= Longest } || written.Split('~') is not [var numbers, var mark])
        {
            return (null, false);
        }

        var weights = numbers.Split('.').Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var w) && w is >= 0 and <= Requirements.MostWeight ? w : -1).ToList();

        if (weights.Contains(-1))
        {
            return (null, false);
        }

        return weights.Count == requirements.Count && mark == Mark(requirements) ? (weights, false) : (null, true);
    }
}

/// <summary>What may be shown to somebody who did not write it.</summary>
public static partial class Decency
{
    private const double Limit = 0.35;

    private const int PatternTime = 2000;

    // A site by any ending: letters, a dot and two or more small letters ("example.nl", "report.pdf"). The endings in the list count in capitals too
    [GeneratedRegex(@"://|@|\b[Ww][Ww][Ww]\.|(?<![\p{L}\p{N}-])[\p{L}\p{N}-]{2,}\.(?:[a-z]{2,24}(?![\p{L}\p{N}])|(?i:com|net|org|io|co|app|dev|ai|info|biz|me|ly|eu|uk|de|fi|fr|se|us|ru|cn|xyz|site|online|link|top)\b)|\b(?i:dot|at)\s+(?i:com|net|org|gmail|hotmail|outlook|yahoo)\b", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Reach { get; }

    // Eight digits or more, with the marks that phone numbers are written with. A phone number begins with a plus, a nought or a bracket, or stands after a word such as "tel":
    // "Laptop 40 1200 48000" is a row of a price table
    [GeneratedRegex(@"(?:(?<![0-9])(?:\+|\(?0)|\b(?:tel|telephone|phone|mobile|mob|fax|call|whatsapp|sms)\b[\s.:]{0,3}\(?)[0-9](?:[\s().-]{0,3}[0-9]){6,24}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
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
    /// <remarks>The patterns run on at most <see cref="Longest"/> characters. A longer text is looked at in pieces of that length, so the work is bounded by the length of the text.</remarks>
    public static string? Address(string text)
    {
        for (var at = 0; at < text.Length; at += Longest - 64)
        {
            if (AddressIn(text.Substring(at, Math.Min(Longest, text.Length - at))) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    public const int Longest = 4000;

    private static string? AddressIn(string text) =>
        Reach.Match(text) is { Success: true } found ? found.Value : Phone.Match(NoPhone.Replace(text, " \u2022 ")) is { Success: true } phone ? phone.Value.Trim() : null;
}
