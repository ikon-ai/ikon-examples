/// <summary>What costs money and is counted for each person and day, and for the whole app.</summary>
public enum Costly
{
    /// <summary>Something a language model writes: a spoken line, an answer, a handover note.</summary>
    Thought,

    /// <summary>A sentence made into sound.</summary>
    Line,

    /// <summary>One press of the button to talk, which a recognizer turns into words.</summary>
    Talk,

    /// <summary>A typed question.</summary>
    Ask,

    /// <summary>A safety check of a name, a question, a spoken line or a note.</summary>
    Check,

    /// <summary>A recording that is uploaded. It costs no AI, and is counted so that nobody fills the database.</summary>
    Upload,
}

/// <summary>How much one person gets in a day of each thing that costs money, and how much everybody together.</summary>
public static class DailyLimit
{
    /// <summary>The user id under which the whole app's day is counted. It is nobody's.</summary>
    public const string Everyone = "(everyone)";

    public static int Most(Costly what) => what switch
    {
        Costly.Thought => 240,
        Costly.Line => 240,
        Costly.Talk => 40,
        Costly.Ask => 60,
        Costly.Upload => 10,
        _ => 400,
    };

    /// <summary>The ceiling for all people together. Past it the shift lead says its plain sentences without a voice, whoever asks.</summary>
    public static int MostForAll(Costly what) => Most(what) * 150;

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Talk => "The microphone isn't ready. Try again in a moment, or type.",
        Costly.Upload => "The recording can't be taken right now. Try again in a moment.",
        _ => "The shift lead can't answer right now. Try again in a moment.",
    };

    /// <summary>What one more of something does to a person's day and to everybody's.</summary>
    /// <param name="Mine">The person's count afterwards.</param>
    /// <param name="Everyone">Everybody's count afterwards.</param>
    /// <param name="WhyNot">Why they don't get this one, or null.</param>
    public readonly record struct Counted(int Mine, int Everyone, string? WhyNot);

    /// <summary>
    /// Decides one request. The person's own limit comes first: a request past it is refused and is counted nowhere, so nobody can use up everybody's day by asking on after their own is over.
    /// Everybody's count goes up only for a request that is granted. The statement in <c>CountAsync</c> does the same in the database, and this is what it is held to.
    /// </summary>
    /// <param name="mine">How many the person has used today, before this one.</param>
    /// <param name="everyone">How many everybody has used today, before this one.</param>
    public static Counted Take(Costly what, int mine, int everyone)
    {
        if (mine >= Most(what))
        {
            return new Counted(mine, everyone, WhyNot(what, isMineOver: true));
        }

        // At the ceiling the person's own count has gone up in the database before everybody's refuses, and it stays so: one statement can't take it back
        return everyone >= MostForAll(what) ? new Counted(mine + 1, everyone, WhyNot(what, isMineOver: false)) : new Counted(mine + 1, everyone + 1, null);
    }

    /// <param name="isMineOver">The person's own day is used up. Otherwise everybody's is.</param>
    public static string WhyNot(Costly what, bool isMineOver) => !isMineOver
        ? "Everybody together has used up today's limit for this. You can use it again tomorrow, and the wall goes on watching."
        : what switch
        {
            Costly.Talk => "You've asked all of today's spoken questions. You can still type.",
            Costly.Ask => "You've asked all of today's questions. You can ask more tomorrow.",
            Costly.Upload => "You've uploaded all of today's recordings. You can upload more tomorrow.",
            Costly.Check => "You've used all of today's safety checks, so nothing new can be checked until tomorrow.",
            _ => "The shift lead has reached today's limit. The wall goes on watching, with plain sentences.",
        };
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"telltale forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be the id of a plant at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: >= 8 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();

    /// <summary>A plant's seed from its id, so that a plant is the same plant every time it is opened.</summary>
    public static ulong Seed(string id) => BitConverter.ToUInt64(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"telltale plant {id}")));
}

/// <summary>How often somebody may do something in a stretch of time.</summary>
public sealed class Allowance(int most, TimeSpan stretch)
{
    private readonly Dictionary<string, Queue<DateTimeOffset>> _taken = [];
    private readonly Lock _gate = new();

    /// <returns>False when they have used up their allowance for now.</returns>
    public bool Take(string who, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_taken.TryGetValue(who, out var times))
            {
                times = _taken[who] = new Queue<DateTimeOffset>();
            }

            while (times.Count > 0 && now - times.Peek() >= stretch)
            {
                times.Dequeue();
            }

            if (times.Count >= most)
            {
                return false;
            }

            times.Enqueue(now);
            return true;
        }
    }
}

/// <summary>The sound of one press of the button to talk. It takes no more than the longest press, however long the button is held.</summary>
/// <param name="longest">The longest press that is listened to.</param>
public sealed class Press(int rate, int channels, TimeSpan longest)
{
    /// <summary>A press shorter than this is a slip of the thumb, and no recognizer gets it.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.3);

    private readonly long _most = (long)(longest.TotalSeconds * rate * Math.Max(1, channels));
    private readonly List<float> _samples = [];

    public int Rate => rate;

    public int Channels => Math.Max(1, channels);

    public TimeSpan Length => TimeSpan.FromSeconds(_samples.Count / (double)(rate * Channels));

    public bool IsWorthHearing => Length >= Shortest;

    /// <summary>Adds what the microphone has sent. What comes after the longest press is dropped.</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        var room = (int)Math.Min(samples.Length, _most - _samples.Count);

        if (room > 0)
        {
            _samples.AddRange(samples[..room]);
        }
    }

    public float[] Sound() => [.. _samples];
}

/// <summary>Writes what belongs to a person, one thing at a time, and nothing from before they deleted their data.</summary>
public sealed class Keeping
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

    /// <param name="since">When the thing that is being written began.</param>
    /// <param name="write">Returns what it wrote, or null when it found in the database that the person has deleted their data.</param>
    /// <returns>What was written, or null when the person has deleted their data in the meantime.</returns>
    public async Task<T?> KeepAsync<T>(string userId, DateTimeOffset since, Func<Task<T?>> write) where T : class
    {
        var gate = _gates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();

        try
        {
            return _forgotten.TryGetValue(userId, out var at) && since <= at ? null : await write();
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
            await delete();

            // Noted only once it has happened: a deletion that failed must not make later writes vanish
            _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);
        }
        finally
        {
            gate.Release();
        }
    }
}

/// <summary>What a safety model's scores allow.</summary>
public static class Friendly
{
    private const double Limit = 0.35;

    /// <param name="scores">What a moderation model found, from 0 to 1. An answer without any score is no check, and a score that is not a number passes nothing.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count > 0 && found.All(s => s.Score < Limit);
    }
}

/// <summary>The names people give themselves on the wall.</summary>
public static partial class Names
{
    public const int Longest = 20;

    [GeneratedRegex(@"[\p{C}\p{Z}]+")]
    private static partial Regex Spaces();

    /// <summary>A name as it is kept: one line, no control characters, no more than <see cref="Longest"/> letters.</summary>
    public static string Tidy(string? name)
    {
        var tidy = Spaces().Replace(name ?? "", " ").Trim();

        // Cut between two characters, never inside one that takes two places
        return Ground.Whole(tidy, Longest).TrimEnd();
    }

    // A site by any ending: letters, a dot and two or more small letters ("example.nl", "casino-win.com"). The endings in the list count in capitals too
    [GeneratedRegex(@"://|@|\b[Ww][Ww][Ww]\.|(?<![\p{L}\p{N}-])[\p{L}\p{N}-]{2,}\.(?:[a-z]{2,24}(?![\p{L}\p{N}])|(?i:com|net|org|io|co|app|dev|ai|info|biz|me|ly|eu|uk|de|fi|fr|se|us|ru|cn|xyz|site|online|link|top)\b)|\b(?i:dot|at)\s+(?i:com|net|org|gmail|hotmail|outlook|yahoo)\b", RegexOptions.CultureInvariant, 500)]
    private static partial Regex Reach();

    // What the app itself calls people. Somebody named "Operator 2" or "Shift lead" would be taken for somebody else
    [GeneratedRegex(@"^(?:(?:an?\s+)?operator(?:\s*\d+)?|(?:the\s+)?shift\s*lead|somebody|someone|nobody|telltale)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 500)]
    private static partial Regex OwnWords();

    /// <summary>Why a name can't be used before any model is asked, or null.</summary>
    public static string? WhyNot(string name)
    {
        if (name.Length < 2)
        {
            return "A name needs two letters at least.";
        }

        // A name is shown beside what somebody did. It is not a place for an address or a number to call
        if (Reach().IsMatch(name) || name.Count(char.IsDigit) > 4 || name.Any(c => c is '<' or '>' or '{' or '}' or '\\' or '/') || !name.Any(char.IsLetter))
        {
            return "Use a plain name, without links or numbers.";
        }

        return OwnWords().IsMatch(name) ? "That is what the wall calls people who have no name. Use a name of your own." : null;
    }
}

/// <summary>
/// Who is on a plant's wall. Everybody gets a number when they arrive ("Operator 3"), which is what the others see until the person's own name has passed its check.
/// </summary>
public sealed class Crew
{
    /// <summary>A plant's wall lists this many people. More may watch.</summary>
    public const int MostListed = 60;

    private readonly Dictionary<string, Member> _members = new(StringComparer.Ordinal);
    private int _numbers;

    /// <param name="Name">Their own name once it has passed its check, or null.</param>
    /// <param name="Pages">How many pages they have open here.</param>
    public sealed record Member(string UserId, int Number, string? Name, int Pages)
    {
        public string Shown => Name ?? $"Operator {Number.ToString(CultureInfo.InvariantCulture)}";
    }

    public IReadOnlyList<Member> Here => [.. _members.Values.Where(m => m.Pages > 0).OrderBy(m => m.Number)];

    public Member? Find(string userId) => _members.GetValueOrDefault(userId);

    /// <summary>What the others see for a user id: the person's name, their number, or "Somebody" for a person who has gone or was never listed.</summary>
    public string NameOf(string userId) => userId.Length > 0 && _members.TryGetValue(userId, out var member) ? member.Shown : "Somebody";

    /// <param name="name">Their name as it is kept, which passed its check when it was saved.</param>
    public void Arrive(string userId, string? name)
    {
        if (_members.TryGetValue(userId, out var known))
        {
            _members[userId] = known with { Pages = known.Pages + 1, Name = name ?? known.Name };
            return;
        }

        // Somebody who looked in, did nothing and left does not keep a newcomer out
        if (_members.Count >= MostListed && _members.Values.Where(m => m.Pages == 0).OrderBy(m => m.Number).FirstOrDefault() is { } gone)
        {
            _members.Remove(gone.UserId);
        }

        if (_members.Count < MostListed)
        {
            _members[userId] = new Member(userId, ++_numbers, name, 1);
        }
    }

    /// <summary>Somebody who pressed something here before and is not here now: the log names them as it names anybody, by their name or their number.</summary>
    public void Remember(string userId, string? name)
    {
        if (userId.Length > 0 && !_members.ContainsKey(userId) && _members.Count < MostListed)
        {
            _members[userId] = new Member(userId, ++_numbers, name, 0);
        }
    }

    public void Leave(string userId)
    {
        if (_members.TryGetValue(userId, out var known))
        {
            _members[userId] = known with { Pages = Math.Max(0, known.Pages - 1) };
        }
    }

    /// <summary>A name that has passed its check, or null to take a name back.</summary>
    public void Rename(string userId, string? name)
    {
        if (_members.TryGetValue(userId, out var known))
        {
            _members[userId] = known with { Name = name };
        }
    }

    /// <summary>The person is somebody new from here on: their number and name are gone, and a page of theirs that is still open gets a new number.</summary>
    public void Forget(string userId)
    {
        if (_members.Remove(userId, out var known) && known.Pages > 0)
        {
            _members[userId] = new Member(userId, ++_numbers, null, known.Pages);
        }
    }
}
