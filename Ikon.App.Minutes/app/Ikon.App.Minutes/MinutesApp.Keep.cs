/// <summary>A call in a person's own list.</summary>
/// <param name="At">When it began, on the person's own clock.</param>
public sealed record KeptCall(string Id, DateTime At);

/// <summary>What the door fills in for somebody who comes back.</summary>
public sealed record AboutMe(string Name, string Speaks);

/// <summary>Keeps the page of a call as one private file, which IKON deletes after <see cref="Rules.DaysKept"/> days. Sound and pictures are never kept.</summary>
public partial class MinutesApp
{
    private static readonly TimeSpan BetweenSaves = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BeforeSavingAgain = TimeSpan.FromSeconds(10);
    private const int MostCallsListed = 5;
    private const int DaysKnown = 90;
    private const string MarkedTime = "yyyyMMddHHmm";

    /// <summary>Tells the open calls that somebody deleted their data.</summary>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string Person);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    /// <summary>An <see cref="Allowance"/> as it is stored.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Seconds, int Names);

    /// <summary>One for each person, the same in every call they are in.</summary>
    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    /// <summary>The people who have joined and whose list doesn't have this call yet.</summary>
    private readonly ConcurrentDictionary<string, bool> _unmarked = new();

    private int _isSaving;

    // The page is opened by its link, so it knows people only by this
    private static string IdOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"minutes:{userId}")))[..24];

    private static string FileOf(string callId) => $"calls/{callId}.json";

    private static bool IsCallId(string id) => id.Length is >= 16 and <= 40 && id.All(char.IsAsciiLetterOrDigit);

    private DateTimeOffset KeptUntil => Rules.KeptUntil(_call.Value);

    private string KeptUntilDay => KeptUntil.ToString("d MMMM", CultureInfo.InvariantCulture);

    /// <summary>Temporary, so that what somebody deletes is not kept as an earlier version of the file.</summary>
    private AppFileWriteOptions Kept(string mimeType) => new() { ExpiresAt = KeptUntil, IsTemporary = true, MimeType = mimeType };

    private void SaveSoon()
    {
        if (Interlocked.Exchange(ref _isSaving, 1) == 0)
        {
            SaveLaterAsync().ObserveInBackground();
        }
    }

    private async Task SaveLaterAsync()
    {
        await Task.Delay(BetweenSaves);
        Interlocked.Exchange(ref _isSaving, 0);

        try
        {
            await SaveAsync();
        }
        catch (Exception e)
        {
            // The call itself is all here, and the file still has it as it was at the last save
            Log.Instance.Warning($"Call {CallTag} was not saved and is saved again soon: {e.Message}");
            await Task.Delay(BeforeSavingAgain);
            SaveSoon();
        }
    }

    private readonly SemaphoreSlim _saving = new(1);

    private async Task SaveAsync()
    {
        await _saving.WaitAsync();

        try
        {
            if (_call.Value is { HasBeenHeld: true } call && IsCallId(CallId))
            {
                await app.Files.Private.WriteTextAsync(FileOf(CallId), JsonSerializer.Serialize(call with { Seconds = Now }), Kept("application/json"));

                foreach (var person in _unmarked.Keys)
                {
                    await app.Files.Private.WriteTextAsync(MarkOf(person, call), "", Kept("text/plain"));
                    _unmarked.TryRemove(person, out _);
                }
            }
        }
        finally
        {
            _saving.Release();
        }
    }

    private async Task<Call?> ReadCallAsync(string id) =>
        IsCallId(id) && await app.Files.Private.ExistsAsync(FileOf(id)) && JsonSerializer.Deserialize<Call>(await app.Files.Private.ReadTextAsync(FileOf(id))) is { } call && Rules.KeptUntil(call) > DateTimeOffset.UtcNow
            ? call
            : null;

    /// <summary>One empty file for each call that a person was in. It makes their own list, and finds the calls again when they delete their account.</summary>
    private static string MarkOf(string person, Call call) => $"people/{person}/{call.StartedAt.UtcDateTime.ToString(MarkedTime, CultureInfo.InvariantCulture)}-{call.Id}";

    /// <summary>A call that begins again is kept for longer, and its place in each person's list is by its new time.</summary>
    /// <param name="before">The call as it was until now.</param>
    private void RenewMarks(Call before)
    {
        var now = _call.Value;

        if (!before.HasBeenHeld || MarkOf("", before) == MarkOf("", now))
        {
            return;
        }

        var people = now.People.Where(p => !Rules.IsGone(p)).Select(p => p.Id).ToList();

        foreach (var person in people)
        {
            _unmarked[person] = true;
        }

        // A mark that stays behind would only end sooner than the call, and the list shows a call once
        Task.WhenAll(people.Select(p => app.Files.Private.DeleteAsync(MarkOf(p, before), permanently: true))).ObserveInBackground();
    }

    private static string AboutOf(string person) => $"people/{person}/me.json";

    private Task KeepAboutMeAsync(string person, AboutMe about) =>
        about.Name.Length == 0 ? Task.CompletedTask : app.Files.Private.WriteTextAsync(AboutOf(person), JsonSerializer.Serialize(about), new AppFileWriteOptions { ExpiresAt = DateTimeOffset.UtcNow.AddDays(DaysKnown), IsTemporary = true, MimeType = "application/json" });

    /// <summary>Gives a page the name, the language and the calls of its person from earlier.</summary>
    private async Task ShowKeptAsync(int client, string person, string timezone)
    {
        if (await app.Files.Private.ExistsAsync(AboutOf(person)) && JsonSerializer.Deserialize<AboutMe>(await app.Files.Private.ReadTextAsync(AboutOf(person))) is { } about)
        {
            _name.SetFor(client, about.Name);
            _nameDraft.SetFor(client, about.Name);
            _speaks.SetFor(client, about.Speaks);
        }

        _calls.SetFor(client, await CallsOfAsync(person, timezone));
    }

    /// <summary>The calls of the last days, the newest first.</summary>
    private async Task<IReadOnlyList<KeptCall>> CallsOfAsync(string person, string timezone)
    {
        var oldest = DateTime.UtcNow.AddDays(-Rules.DaysKept);
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out var found) ? found : TimeZoneInfo.Utc;
        return [.. (await app.Files.Private.ListAsync($"people/{person}")).Select(e => ReadMark(Path.GetFileName(e.Path))).OfType<KeptCall>().Where(c => c.At > oldest).OrderByDescending(c => c.At).DistinctBy(c => c.Id).Take(MostCallsListed).Select(c => c with { At = TimeZoneInfo.ConvertTimeFromUtc(c.At, zone) })];
    }

    private static KeptCall? ReadMark(string mark) =>
        mark.Split('-') is [var time, var id] && IsCallId(id) && DateTime.TryParseExact(time, MarkedTime, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? new KeptCall(id, at) : null;

    private void ForgetWords()
    {
        ChangeByMe((call, _) => Rules.Forget(call));
        _isReadingBack.Value = false;
    }

    /// <summary>Deletes the page for everybody. The link then opens an empty call.</summary>
    private async Task DeletePageAsync()
    {
        if (_present.Count > 0)
        {
            throw new UserException("People are still in the call.");
        }

        var gone = _call.Value;

        // A save that is running would otherwise bring the file back
        await _saving.WaitAsync();

        try
        {
            // The file goes first. When that fails the page is still here, and the press can be repeated
            await app.Files.Private.DeleteAsync(FileOf(CallId), permanently: true);
            ChangeByMe((call, _) => _present.Count > 0 ? throw new UserException("Somebody has just joined, so the page wasn't deleted.") : Rules.Empty(call, DateTimeOffset.UtcNow));
            _removed.Value = null;

            foreach (var person in gone.People)
            {
                await app.Files.Private.DeleteAsync(MarkOf(person.Id, gone), permanently: true);
            }
        }
        finally
        {
            _saving.Release();
        }

        _calls.Value = [.. _calls.Value.Where(c => c.Id != CallId)];
        PlayExample(ReactiveScope.ClientId, hasSound: false);
    }

    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args)
    {
        _used.ClearFor(args.UserId);
        await ForgetEverywhereAsync(IdOf(args.UserId));
    }

    /// <summary>For guests too, who have no account to delete. The count of the day stays, or deleting would be a way past the limit.</summary>
    private async Task ForgetMeAsync()
    {
        OnlyHumansAct.Require("delete data");
        await ForgetEverywhereAsync(Me);
        _name.Value = null;
        _nameDraft.Value = "";
        _calls.Value = [];
        _isForgetting.Value = false;
    }

    private async Task ForgetEverywhereAsync(string person)
    {
        // This page first, because the files take a few seconds
        Forget(person);

        await Task.WhenAll((await app.Files.Private.ListAsync($"people/{person}")).Select(e => ReadMark(Path.GetFileName(e.Path))).OfType<KeptCall>().DistinctBy(c => c.Id).Select(async mark =>
        {
            if (await ReadCallAsync(mark.Id) is { } call)
            {
                await app.Files.Private.WriteTextAsync(FileOf(mark.Id), JsonSerializer.Serialize(Rules.Without(call, person)), new AppFileWriteOptions { ExpiresAt = Rules.KeptUntil(call), IsTemporary = true, MimeType = "application/json" });
            }
        }));

        // A call that is open now has it all in memory, and writes the file again without the person
        await SomebodyForgotten.PublishAsync(new Forgotten(person));
        await app.Files.Private.DeleteFolderAsync($"people/{person}", permanently: true);
    }

    private void Forget(string person)
    {
        foreach (var client in _present.Where(p => p.Value == person).Select(p => p.Key).ToList())
        {
            Leave(client);
        }

        _unmarked.TryRemove(person, out _);
        Change(call => Rules.Without(call, person));
    }

    private static int Today => DateOnly.FromDateTime(DateTime.UtcNow).DayNumber;

    private static Allowance AllowanceOf(Used? used) => (used is { } known ? new Allowance(known.Day, known.Seconds, known.Names) : new Allowance(Today)).On(Today);

    private Allowance AllowanceOf(string userId) => AllowanceOf(_used.ValueFor(userId));

    /// <summary>One person can be in two calls, which count at the same moment, so the count is changed in one step and never read and then written.</summary>
    private void Use(string userId, Func<Allowance, Allowance> use) => _used.UpdateFor(userId, used =>
    {
        var now = use(AllowanceOf(used));
        return new Used(now.Day, now.Seconds, now.Names);
    });
}
