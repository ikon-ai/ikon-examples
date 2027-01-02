/// <summary>An errand for a cottage, and people and pages that answer at once.</summary>
public static class Trial
{
    public static readonly Condition Dog = new("c1", "Dog allowed", ConditionKind.Is, true, "Are dogs allowed?", "koira");
    public static readonly Condition Price = new("c2", "Under 400 €", ConditionKind.AtMost, true, "What does the weekend cost?", "hinta") { Number = 400, Unit = "EUR", Times = [new Times("Night", 2), new Times("Person", 6)] };
    public static readonly Condition Beds = new("c3", "Six people", ConditionKind.AtLeast, true, "How many can sleep there?", "henkilöä") { Number = 6, Unit = "people" };
    public static readonly Condition Close = new("c4", "Within 2 h of Tampere", ConditionKind.Near, true, "Where is it?", "") { Number = 120, Unit = "min", From = new Spot("Tampere", 61.4978, 23.761) };

    public static Brief Brief(params Condition[] conditions) => new("Cottage", "en", "cottage", 3, "fi", "fi") { Conditions = [.. conditions], Trails = [new Trail("A", ["one"]), new Trail("B", ["two"])] };

    public static Errand Errand(params Condition[] conditions) => new("e", "me", "a cottage", DateTimeOffset.UnixEpoch) { Stage = Stage.Running, Brief = Brief(conditions) };

    public static Fact Fact(string about, string value, double? number = null, string unit = "", string per = "", Answer answer = Answer.Unclear, Trust trust = Trust.Checked, int page = 1, int id = 1) =>
        new(id, about, about, value, value, page) { Number = number, Unit = unit, Per = per, Answer = answer, Trust = trust };

    public static Option Option(int id, params Fact[] facts) => new(id, $"Cottage {id}", "cottage", "") { Facts = [.. facts] };
}

/// <summary>A clock that stands still until it is moved.</summary>
public sealed class StillClock : TimeProvider
{
    private TimeSpan _gone;

    public void Go(int seconds) => _gone += TimeSpan.FromSeconds(seconds);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => _gone.Ticks;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + _gone;
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new NoTimer();

    private sealed class NoTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>A web of a few pages, by their addresses.</summary>
public sealed class SmallWeb(params (string Url, string Html)[] pages) : IWeb, IKeep
{
    private readonly Dictionary<int, PageText> _kept = [];

    public List<string> Opened { get; } = [];
    public List<string> Searched { get; } = [];

    /// <summary>Waited for before a page opens.</summary>
    public Func<string, Task> Door { get; set; } = _ => Task.CompletedTask;

    /// <summary>Addresses that send whoever opens them on to another one.</summary>
    public Dictionary<string, string> Leads { get; } = [];

    public Task<IReadOnlyList<Hit>> SearchAsync(string words, string country, string language, CancellationToken stop)
    {
        lock (Searched)
        {
            Searched.Add(words);
        }

        return Task.FromResult<IReadOnlyList<Hit>>([.. pages.Select(p => new Hit(p.Url, "", ""))]);
    }

    public async Task<PageText> OpenAsync(string url, CancellationToken stop)
    {
        lock (Opened)
        {
            Opened.Add(url);
        }

        await Door(url).WaitAsync(stop);
        var end = Leads.GetValueOrDefault(url, url);
        return pages.FirstOrDefault(p => p.Url == end).Html is { } html ? PageText.FromHtml(end, html) : throw new ClosedException("The page is gone");
    }

    public Task WritePageAsync(string errand, int page, PageText text)
    {
        lock (_kept)
        {
            _kept[page] = text;
        }

        return Task.CompletedTask;
    }

    public Task<PageText?> ReadPageAsync(string errand, int page)
    {
        lock (_kept)
        {
            return Task.FromResult(_kept.GetValueOrDefault(page));
        }
    }
}

/// <summary>A mind that says what a test tells it to.</summary>
public sealed class SmallMind : IMind
{
    public Understood Plan { get; set; } = new(Trial.Brief(Trial.Dog));
    public Func<PageText, Notes> Read { get; set; } = _ => new Notes([], "Nothing here");
    public Func<Claim, Meaning> Check { get; set; } = _ => Meaning.Same;
    public Change? Change { get; set; }
    public Words Words { get; set; } = new("", new Dictionary<int, string>(), "");

    /// <summary>What it writes when the first words were wrong.</summary>
    public Words? Better { get; set; }

    public Func<string, Task<bool>> IsFit { get; set; } = _ => Task.FromResult(true);
    public Func<string, bool> Holds { get; set; } = _ => true;

    /// <summary>Waited for before an errand is understood, and before quotes are checked.</summary>
    public Func<CancellationToken, Task> Thinking { get; set; } = _ => Task.CompletedTask;

    /// <summary>A thought that only ends when nobody wants it any more.</summary>
    public static Task Endless(CancellationToken stop)
    {
        var thought = new TaskCompletionSource();
        stop.Register(() => thought.TrySetCanceled(stop));
        return thought.Task;
    }

    public async Task<Understood> UnderstandAsync(string wish, string question, string answer, CancellationToken stop)
    {
        await Thinking(stop);
        return answer.Length > 0 ? new Understood(Trial.Brief(Trial.Dog)) : Plan;
    }

    public Task<IReadOnlyList<int>> ChooseAsync(Errand errand, Job search, IReadOnlyList<Hit> hits, CancellationToken stop) => Task.FromResult<IReadOnlyList<int>>([.. Enumerable.Range(0, hits.Count)]);
    public Task<Notes> ReadAsync(Errand errand, Job job, PageText page, CancellationToken stop) => Task.FromResult(Read(page));
    public async Task<IReadOnlyList<Meaning>> CheckAsync(IReadOnlyList<Claim> claims, CancellationToken stop)
    {
        await Thinking(stop);
        return [.. claims.Select(Check)];
    }

    public Task<Change> ChangeAsync(Errand errand, string said, CancellationToken stop) => Task.FromResult(Change!);
    public Task<Words> WriteAsync(Errand errand, IReadOnlyList<Option> picks, IReadOnlyList<string> wrong, CancellationToken stop) => Task.FromResult(wrong.Count > 0 ? Better ?? Words : Words);
    public Task<IReadOnlyList<string>> HoldAsync(Errand errand, IReadOnlyList<Option> picks, IReadOnlyList<string> sentences, CancellationToken stop) => Task.FromResult<IReadOnlyList<string>>([.. sentences.Select(s => Holds(s) ? "" : "Not so")]);
    public Task<bool> IsFitAsync(string words, CancellationToken stop) => IsFit(words);
}

/// <summary>Files in memory, with the time at which each would be deleted.</summary>
public sealed class SmallFiles : IFiles
{
    public Dictionary<string, (string Text, DateTimeOffset Expires)> All { get; } = [];

    /// <summary>How many times deleting a folder fails before it works.</summary>
    public int FolderDeletionsThatFail { get; set; }

    public Task<string?> ReadAsync(string path) => Task.FromResult(All.TryGetValue(path, out var file) ? file.Text : null);

    public Task WriteAsync(string path, string text, DateTimeOffset expires)
    {
        All[path] = (text, expires);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string path)
    {
        All.Remove(path);
        return Task.CompletedTask;
    }

    public Task DeleteFolderAsync(string folder)
    {
        if (FolderDeletionsThatFail-- > 0)
        {
            throw new IOException("The storage didn't answer");
        }

        foreach (var path in All.Keys.Where(p => p.StartsWith($"{folder}/", StringComparison.Ordinal)).ToList())
        {
            All.Remove(path);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListAsync(string folder) => Task.FromResult<IReadOnlyList<string>>([.. All.Keys.Where(p => p.StartsWith($"{folder}/", StringComparison.Ordinal)).Order()]);
}
