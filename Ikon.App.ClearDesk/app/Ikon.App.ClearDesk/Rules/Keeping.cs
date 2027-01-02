/// <summary>What costs money and is counted for each person and day, and for everybody together.</summary>
public enum Costly
{
    /// <summary>A conversation read by a model: its lane, its reason and a first draft, in one call.</summary>
    Thread,

    /// <summary>A draft written again, with the person's note.</summary>
    Draft,

    /// <summary>The morning brief read aloud.</summary>
    Voice,

    /// <summary>A mailbox added. It costs no AI by itself, but reading a large export is work.</summary>
    Mailbox,
}

/// <summary>How much one person gets in a day of each thing that costs money, and how much all people together.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Thread => 300,
        Costly.Draft => 60,
        Costly.Voice => 10,
        _ => 10,
    };

    /// <summary>The most that everybody together gets in a day. Past it nobody gets more until the next day, so one day can never cost more than this.</summary>
    public static int MostForAll(Costly what) => what switch
    {
        Costly.Thread => 6000,
        Costly.Draft => 1500,
        Costly.Voice => 300,
        _ => 400,
    };

    /// <summary>What a person is told when the count could not be saved, so the paid service is not used. The text does not say that the day's limit is reached.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Voice => "The brief can\u2019t be read aloud right now. Try again in a moment.",
        Costly.Mailbox => "Mail can\u2019t be added right now. Try again in a moment.",
        Costly.Draft => "A draft can\u2019t be written right now. Try again in a moment.",
        _ => "Mail can\u2019t be read by the AI right now. Try again in a moment.",
    };

    /// <param name="used">How many the person has used today, this one included.</param>
    /// <param name="usedByAll">How many everybody has used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used, int usedByAll)
    {
        if (used > Most(what))
        {
            return what switch
            {
                Costly.Thread => $"The AI has read {Most(what)} conversations for you today, the most for one person. The rest are sorted by the rules alone.",
                Costly.Draft => "You have used all your new drafts for today.",
                Costly.Voice => "You have had the brief read aloud as many times as one person can in a day.",
                _ => "You have added mail as many times as one person can in a day.",
            };
        }

        return usedByAll > MostForAll(what) ? "Clear Desk has done as much as it may in one day for everybody together. Try again tomorrow." : null;
    }
}

/// <summary>How things are written in the database and in the log.</summary>
public static class Stored
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>The row that counts for everybody together. No person has this id.</summary>
    public const string Everybody = "*";

    /// <summary>A user id as the table of deletions has it, so that the table holds no id of anybody.</summary>
    public static string Mark(string userId) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"cleardesk forgotten {userId}"))).ToLowerInvariant();

    /// <summary>The id of a conversation: the same for the same first message, so that mail which is added later finds the conversation it belongs to.</summary>
    public static string ThreadId(Chain chain)
    {
        var first = chain.Messages[0];

        // Two mails can carry one id, and pasted text has none: the sender and the time, or the words themselves, tell them apart
        var key = first.Id.Length > 0 ? $"{first.Id}|{first.From.Email}" : $"{first.From.Email}|{first.Subject}|{first.Text.Length}|{Short(first.Text)}";
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
    }

    /// <summary>An id as the app's log may have it: the beginning of its hash.</summary>
    public static string Short(string id) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..8].ToLowerInvariant();
}

/// <summary>Remembers the newest request under each name, such as the draft of one conversation. A model's answer that arrives after a newer request under its name,
/// or after the person deleted their data, is dropped.</summary>
public sealed class Tokens
{
    private readonly ConcurrentDictionary<string, object> _now = new();

    /// <summary>Begins something under a name and ends whatever was running under it.</summary>
    public object Begin(string name)
    {
        var token = new object();
        _now[name] = token;
        return token;
    }

    public bool IsStill(string name, object token) => _now.TryGetValue(name, out var now) && ReferenceEquals(now, token);

    public bool IsRunning(string name) => _now.ContainsKey(name);

    /// <summary>Ends it, when it is still the one that runs.</summary>
    public void End(string name, object token) => _now.TryRemove(new KeyValuePair<string, object>(name, token));

    /// <summary>Ends whatever runs under a name.</summary>
    public void Leave(string name) => _now.TryRemove(name, out _);

    public void EndAll() => _now.Clear();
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

        var had = _forgotten.TryGetValue(userId, out var before);

        try
        {
            _forgotten.AddOrUpdate(userId, at, (_, earlier) => earlier > at ? earlier : at);
            await delete();
        }
        catch
        {
            // Nothing was deleted, so nothing is forgotten: the time goes back to what it was, and what the person does next is saved again
            if (had)
            {
                _forgotten[userId] = before;
            }
            else
            {
                _forgotten.TryRemove(userId, out _);
            }

            throw;
        }
        finally
        {
            gate.Release();
        }
    }
}

/// <summary>One run at a time. A call while a run is under way makes that run look once more when it has ended its work, so nothing that was added meanwhile is left waiting.</summary>
public sealed class Rounds
{
    private int _busy;
    private int _again;

    public bool IsBusy => Volatile.Read(ref _busy) != 0;

    /// <param name="round">Does one round of the work as it is now, and says whether there was any. It looks afresh at what there is each time, so a run that began for one mailbox goes on with the one that took its place.</param>
    public async Task RunAsync(Func<Task<bool>> round)
    {
        Interlocked.Exchange(ref _again, 1);

        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            return;
        }

        try
        {
            while (Interlocked.Exchange(ref _again, 0) == 1)
            {
                while (await round())
                {
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }

        // A call that came between the last look and the end
        if (Volatile.Read(ref _again) == 1)
        {
            await RunAsync(round);
        }
    }
}

/// <summary>Whether a person's saved mailbox has been read into memory. Until it has, nothing may be saved in its place: a file that is added while the read is under way, or after it failed, would replace mail that nobody has seen.</summary>
public sealed class SavedMail
{
    private int _state;

    /// <summary>The saved mailbox was read, or the database said that there is none.</summary>
    public bool IsRead => Volatile.Read(ref _state) == 1;

    /// <summary>The last read failed.</summary>
    public bool HasFailed => Volatile.Read(ref _state) == 2;

    public void Read() => Volatile.Write(ref _state, 1);

    public void Failed() => Interlocked.CompareExchange(ref _state, 2, 0);

    /// <summary>The person deleted their data: there is nothing saved, which is as good as having read it.</summary>
    public void Emptied() => Volatile.Write(ref _state, 1);

    /// <summary>What was read may no longer be what is saved, so it is read again before anything is saved over it.</summary>
    public void Stale() => Volatile.Write(ref _state, 2);
}

/// <summary>The files of one choice in the file dialog. They arrive one by one and are read together, as one mailbox and one of the day's count.</summary>
public sealed class Arrivals
{
    /// <summary>A file that has arrived.</summary>
    public sealed record Arrived(string Name, byte[] Bytes);

    private sealed class Batch
    {
        public HashSet<string> Arriving { get; } = [];
        public List<Arrived> Files { get; } = [];
        public long Bytes { get; set; }
        public DateTimeOffset Since { get; set; }
    }

    private readonly object _lock = new();
    private readonly Dictionary<int, Batch> _batches = [];
    private readonly Dictionary<string, int> _pages = [];

    /// <summary>How many files are on their way or wait to be read.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _batches.Values.Sum(b => b.Arriving.Count + b.Files.Count);
            }
        }
    }

    /// <summary>A file begins to arrive from a page.</summary>
    /// <param name="size">How large the page says the file is.</param>
    /// <param name="most">The most that the files of one choice may be together.</param>
    /// <returns>False when the file would take the choice over the most, and then it is not expected.</returns>
    public bool Begin(int page, string uploadId, long size, DateTimeOffset now, long most)
    {
        lock (_lock)
        {
            var batch = _batches.TryGetValue(page, out var open) ? open : _batches[page] = new Batch { Since = now };

            if (size < 0 || batch.Bytes + size > most)
            {
                if (batch.Arriving.Count + batch.Files.Count == 0)
                {
                    _batches.Remove(page);
                }

                return false;
            }

            batch.Bytes += size;
            batch.Arriving.Add(uploadId);
            _pages[uploadId] = page;
            return true;
        }
    }

    /// <summary>A file has arrived, or has failed to (then <paramref name="file"/> is null).</summary>
    /// <returns>Whether the file was expected, and the page it came from.</returns>
    public (bool IsExpected, int Page) End(string uploadId, Arrived? file)
    {
        lock (_lock)
        {
            if (!_pages.Remove(uploadId, out var page) || !_batches.TryGetValue(page, out var batch) || !batch.Arriving.Remove(uploadId))
            {
                return (false, 0);
            }

            if (file != null)
            {
                batch.Files.Add(file);
            }
            else if (batch.Arriving.Count + batch.Files.Count == 0)
            {
                _batches.Remove(page);
            }

            return (true, page);
        }
    }

    /// <summary>The files of a page's choice, when all of them have arrived. Null while one is still on its way, or when there are none.</summary>
    /// <returns>The files, and when the first of them began to arrive.</returns>
    public (IReadOnlyList<Arrived> Files, DateTimeOffset Since)? Take(int page)
    {
        lock (_lock)
        {
            if (!_batches.TryGetValue(page, out var batch) || batch.Arriving.Count > 0 || batch.Files.Count == 0)
            {
                return null;
            }

            _batches.Remove(page);
            return (batch.Files, batch.Since);
        }
    }

    /// <summary>A page has closed: what was arriving for it is no longer expected.</summary>
    public void Leave(int page)
    {
        lock (_lock)
        {
            if (_batches.Remove(page, out var batch))
            {
                foreach (var uploadId in batch.Arriving)
                {
                    _pages.Remove(uploadId);
                }
            }
        }
    }
}
