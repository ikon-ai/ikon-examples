/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A programme made from a document that passed its check, or played again.</summary>
    Programme,

    /// <summary>A link whose page is read.</summary>
    Fetch,

    /// <summary>Something a language model writes: a running order, a turn, an answer.</summary>
    Thought,

    /// <summary>A line made into sound.</summary>
    Line,

    /// <summary>One press of the button to talk, which a recognizer turns into words.</summary>
    Talk,

    /// <summary>Something typed to the hosts.</summary>
    Ask,

    /// <summary>A safety check of a document, a line or a question.</summary>
    Check,

    /// <summary>A ready line or a line of the sample made into sound. Counted for the whole app, not for a person: each is made once and kept as a file.</summary>
    Clip,
}

/// <summary>How much one person gets in a day of each thing that costs money.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Programme => 6,
        Costly.Fetch => 12,
        Costly.Thought => 500,
        Costly.Line => 400,
        Costly.Talk => 60,
        Costly.Ask => 60,
        Costly.Clip => 300,
        _ => 700,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Talk => "The microphone isn't ready. Try again in a moment, or type.",
        Costly.Ask => "The hosts can't take questions right now. Try again in a moment.",
        _ => "The studio isn't ready. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Programme => "You've made all of today's programmes. You can make more tomorrow.",
        Costly.Fetch => "That's enough links for today. You can still paste text.",
        Costly.Talk => "The microphone has listened enough for today. You can still type.",
        Costly.Ask => "You've asked all of today's questions. You can ask more tomorrow.",
        _ => "The hosts have reached today's limit. They can go on tomorrow.",
    };
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"onair forgotten {userId}"))).ToLowerInvariant();

    /// <summary>Whether a link's value can be the id of a studio at all. Anything else is not looked up.</summary>
    public static bool MayBeId(string? id) => id is { Length: >= 8 and <= 40 } && id.All(char.IsAsciiLetterOrDigit);

    /// <summary>An id as the app's log may have it. The id itself opens a page, so only the beginning of its hash is written down.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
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

    /// <summary>The button was held for longer than the longest press, so the end of what was said is missing.</summary>
    public bool IsCutOff { get; private set; }

    /// <summary>Adds what the microphone has sent. What comes after the longest press is dropped.</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        var room = (int)Math.Min(samples.Length, _most - _samples.Count);
        IsCutOff |= room < samples.Length;

        if (room > 0)
        {
            _samples.AddRange(samples[..room]);
        }
    }

    public float[] Sound() => [.. _samples];
}

/// <summary>
/// Who may be heard in a studio. Somebody who breaks in takes the floor: it is theirs while they hold the button and while what they said or typed is read and checked,
/// and no host starts a line meanwhile. Every press, every question and every line carries what it was given here, a <see cref="Hold"/> or a <see cref="Sound"/>,
/// and a result that comes late is used only when that still holds. Whoever uses it from several threads holds a lock.
/// </summary>
public sealed class Air
{
    /// <summary>Somebody's claim on the floor: one press of the button, or one typed question.</summary>
    public readonly record struct Hold(long Id);

    /// <summary>A line that may play: a host's turn, or the ready line a host says to whoever has the floor.</summary>
    public readonly record struct Sound(long Id);

    private readonly Dictionary<long, string> _holds = [];
    private readonly HashSet<long> _sounds = [];
    private long _ids;
    private TaskCompletionSource? _free;

    /// <summary>Counts the programmes that were put in the studio. Nothing of an earlier one is applied to a later.</summary>
    public int Programme { get; private set; }

    public bool IsOn { get; private set; }

    public bool IsFloorTaken => _holds.Count > 0;

    /// <summary>Ends when the floor is free again, or null when it is free now.</summary>
    public Task? FloorFree => _free?.Task;

    /// <summary>Another programme is in the studio, on the air or not. Whatever held the floor or played before is over.</summary>
    /// <returns>The programme's number.</returns>
    public int Put(bool isOn)
    {
        Programme++;
        IsOn = isOn;
        GiveUp();
        _sounds.Clear();
        return Programme;
    }

    /// <summary>The programme is off the air. Nothing plays after this, and nobody has the floor.</summary>
    public void Stop()
    {
        IsOn = false;
        GiveUp();
        _sounds.Clear();
    }

    /// <summary>Gives somebody the floor and ends every line that plays, also the ready line said to somebody who had the floor before.</summary>
    /// <returns>Their hold, or null when nothing is on the air.</returns>
    public Hold? Take(string who)
    {
        if (!IsOn)
        {
            return null;
        }

        _sounds.Clear();
        _free ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = new Hold(++_ids);
        _holds[hold.Id] = who;
        return hold;
    }

    /// <summary>Whether a hold still counts: not after it was given back, the wait for it was given up, another programme was put on, or its person deleted their data.</summary>
    public bool Holds(Hold hold) => _holds.ContainsKey(hold.Id);

    /// <summary>A hold is given back. One that no longer counts changes nothing, so it can't free the floor under somebody else.</summary>
    /// <returns>Whether this freed the floor.</returns>
    public bool Give(Hold hold) => _holds.Remove(hold.Id) && FreeIfEmpty();

    /// <summary>The floor is free, whatever was held: a press that never ended is not waited for any longer, and its hold counts no more.</summary>
    public void GiveUp()
    {
        _holds.Clear();
        FreeIfEmpty();
    }

    /// <summary>Somebody deleted their data: no hold of theirs counts any more.</summary>
    /// <returns>Whether this freed the floor.</returns>
    public bool Forget(string who)
    {
        var theirs = _holds.Where(h => h.Value == who).Select(h => h.Key).ToList();

        foreach (var id in theirs)
        {
            _holds.Remove(id);
        }

        return theirs.Count > 0 && FreeIfEmpty();
    }

    private bool FreeIfEmpty()
    {
        if (_holds.Count > 0)
        {
            return false;
        }

        _free?.TrySetResult();
        _free = null;
        return true;
    }

    /// <summary>A host is about to say a line of a programme.</summary>
    /// <returns>Null when that programme is not the one on the air, or somebody has the floor.</returns>
    public Sound? Begin(int programme) => IsOn && programme == Programme && !IsFloorTaken ? NewSound() : null;

    /// <summary>A host is about to say a ready line to whoever has the floor.</summary>
    /// <returns>Null when their hold no longer counts.</returns>
    public Sound? BeginFor(Hold hold) => IsOn && Holds(hold) ? NewSound() : null;

    private Sound NewSound()
    {
        var sound = new Sound(++_ids);
        _sounds.Add(sound.Id);
        return sound;
    }

    /// <summary>Whether a line may start to play, and whether one that has played was not ended from outside. Asked under the same lock that starts and stops the sound.</summary>
    public bool MayPlay(Sound sound) => _sounds.Contains(sound.Id);

    /// <summary>A line is over.</summary>
    public void End(Sound sound) => _sounds.Remove(sound.Id);

    public bool IsPlaying => _sounds.Count > 0;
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
            _forgotten.AddOrUpdate(userId, at, (_, before) => before > at ? before : at);
            await delete();
        }
        finally
        {
            gate.Release();
        }
    }
}

/// <summary>Who is in a studio and what each may do. Only the host of the session and the listeners the host invited may break in.</summary>
public sealed class Audience
{
    /// <summary>A studio has this many listeners in its list at once. When it is full, a newcomer takes the place of somebody who has left and was not invited. More may listen, and they can't be invited to speak.</summary>
    public const int MostListed = 40;

    private readonly Dictionary<string, Listener> _listeners = new(StringComparer.Ordinal);
    private int _numbers;

    /// <param name="Number">What the host and the transcript call them: "Listener 2". Nobody has a name.</param>
    /// <param name="Pages">How many pages they have open.</param>
    public sealed record Listener(string UserId, int Number, bool IsInvited, int Pages);

    public IReadOnlyList<Listener> Listeners => [.. _listeners.Values.OrderBy(l => l.Number)];

    public int Here(string owner) => _listeners.Values.Count(l => l.Pages > 0 && l.UserId != owner);

    public Listener? Find(string userId) => _listeners.GetValueOrDefault(userId);

    /// <summary>A page has opened. The host of the session is no listener and takes no number.</summary>
    public void Arrive(string userId, bool isHost = false)
    {
        if (isHost)
        {
            return;
        }

        if (_listeners.TryGetValue(userId, out var known))
        {
            _listeners[userId] = known with { Pages = known.Pages + 1 };
        }
        else
        {
            // Somebody who looked in and left does not keep a newcomer out
            if (_listeners.Count >= MostListed && _listeners.Values.Where(l => l.Pages == 0 && !l.IsInvited).OrderBy(l => l.Number).FirstOrDefault() is { } gone)
            {
                _listeners.Remove(gone.UserId);
            }

            if (_listeners.Count < MostListed)
            {
                _listeners[userId] = new Listener(userId, ++_numbers, false, 1);
            }
        }
    }

    /// <summary>A page has closed. Whoever was invited stays invited when they come back.</summary>
    public void Leave(string userId)
    {
        if (_listeners.TryGetValue(userId, out var known))
        {
            _listeners[userId] = known with { Pages = Math.Max(0, known.Pages - 1) };
        }
    }

    /// <returns>False when nobody with that number is in the list.</returns>
    public bool Invite(int number, bool isInvited)
    {
        if (_listeners.Values.FirstOrDefault(l => l.Number == number) is not { } listener)
        {
            return false;
        }

        _listeners[listener.UserId] = listener with { IsInvited = isInvited };
        return true;
    }

    public void Forget(string userId) => _listeners.Remove(userId);

    /// <summary>Why somebody may not break in, or null.</summary>
    /// <param name="owner">The host of the session.</param>
    public string? WhyNotBreakIn(string userId, string owner) =>
        userId.Length > 0 && userId == owner || Find(userId) is { IsInvited: true } ? null : "Only the host and invited listeners can break in. Ask the host to invite you.";
}
