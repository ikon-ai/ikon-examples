/// <summary>What riders are called, what they have used today, the checks before anybody sees or hears something, and how somebody is forgotten.</summary>
public partial class DetourApp
{
    private static readonly TimeSpan LongestNameCheck = TimeSpan.FromSeconds(8);

    /// <summary>A person's name, the same in every room.</summary>
    /// <param name="IsChecked">Whether it has passed both checks. Until then others see the person's colour.</param>
    [Ikon.Teleport.Teleport]
    public sealed partial record Called(string Name, bool IsChecked);

    /// <summary>An <see cref="Allowance"/> as the app's instances send it to each other.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Hunts, int Questions, int Names);

    /// <summary>Tells the app's other instances that somebody deleted their data.</summary>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Called?> _called = new(null);

    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    // Names were kept for each room before they were checked. One that is found is moved to the person's one name and checked
    private readonly PersistentUserReactive<string> _name = new("");

    private readonly Keeping _keeping = new();
    private readonly ConcurrentDictionary<string, Task> _known = new();
    private readonly ClientReactive<bool> _isForgetting = new(false);

    private static int Today => DateOnly.FromDateTime(DateTime.UtcNow).DayNumber;

    /// <summary>Reads what is kept for a person, once for each stay in the room. Whatever counts or changes it waits for this, so that it never starts from nothing and writes over what was kept.</summary>
    private Task KnowAsync(string userId) => _known.GetOrAdd(userId, _ => ReadAsync(userId));

    private async Task ReadAsync(string userId)
    {
        try
        {
            await Task.WhenAll(_called.LoadForAsync(userId), _used.LoadForAsync(userId));
        }
        catch (Exception e)
        {
            // They ride under their colour, and are asked to try again when they want something that is counted
            _known.TryRemove(userId, out _);
            Log.Instance.Warning($"What is kept of {FolderOf(userId)} could not be read in room {Room}: {e.GetType().Name}");
            throw new UserException("That didn't work. Try again.");
        }

        var called = _called.ValueFor(userId);

        if (_name.ValueFor(userId) is { Length: > 0 } old)
        {
            called ??= new Called(old, false);
            _called.SetFor(userId, called);
            _name.SetFor(userId, "");
        }

        if (called is { Name.Length: > 0, IsChecked: true })
        {
            UseName(userId, called.Name);
        }
        else if (called is { Name.Length: > 0 })
        {
            CheckKeptNameAsync(userId, called.Name).ObserveInBackground();
        }
    }

    // ---------- the day's allowance ----------

    private Allowance AllowanceOf(string userId) =>
        (_used.ValueFor(userId) is { } used ? new Allowance(used.Day, used.Hunts, used.Questions, used.Names) : new Allowance(Today)).On(Today);

    /// <summary>Counts one for the person, or refuses with the sentence that says why.</summary>
    private void Use(string userId, Costly what)
    {
        var now = AllowanceOf(userId);

        if (now.WhyNot(what) is { } reason)
        {
            throw new UserException(reason);
        }

        now = now.Use(what);
        _used.SetFor(userId, new Used(now.Day, now.Hunts, now.Questions, now.Names));
    }

    // ---------- names ----------

    private async Task RenameAsync()
    {
        var name = Rules.Clean(_nameDraft.Value, Rules.LongestName);

        if (name.Length == 0)
        {
            throw new UserException("Write a name first.");
        }

        var (me, userId, askedAt) = (ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow);
        await KnowAsync(userId);

        if (name == _riders.Value.Find(r => r.Id == me)?.Name)
        {
            return;
        }

        Use(userId, Costly.Name);
        bool isFine;

        try
        {
            isFine = await IsFineNameAsync(name);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The new name of {FolderOf(userId)} could not be checked in room {Room}: {e.GetType().Name}");
            throw new UserException("Your name couldn't be checked. Try again.");
        }

        if (!isFine)
        {
            throw new UserException("That name can't be used here. Try another one.");
        }

        if (!_keeping.IsForgotten(FolderOf(userId), askedAt))
        {
            _called.SetFor(userId, new Called(name, true));
            UseName(userId, name);
        }
    }

    /// <summary>Shows a person's name, or their colour when they have none that passed, on every page of theirs in this room.</summary>
    private void UseName(string userId, string name)
    {
        var pages = app.Clients.Where(c => c.UserId == userId).Select(c => c.SessionId).ToArray();

        lock (_gate)
        {
            _riders.Value = [.. _riders.Value.Select(r => pages.Contains(r.Id) ? r with { Name = name.Length > 0 ? name : Rider.Colors[r.Color].Name } : r)];
        }

        foreach (var rider in _riders.Value.Where(r => pages.Contains(r.Id)))
        {
            _nameDraft.SetFor(rider.Id, rider.Name);
        }
    }

    /// <summary>Checks a name that was kept without both checks. Until it has passed, the person rides under their colour.</summary>
    private async Task CheckKeptNameAsync(string userId, string name)
    {
        var askedAt = DateTimeOffset.UtcNow;

        try
        {
            var isFine = await IsFineNameAsync(name);

            if (_keeping.IsForgotten(FolderOf(userId), askedAt) || _called.ValueFor(userId)?.Name != name)
            {
                return;
            }

            _called.SetFor(userId, new Called(isFine ? name : "", isFine));

            if (isFine)
            {
                UseName(userId, name);
            }
        }
        catch (Exception e)
        {
            // The colour stays, and the next visit tries again
            Log.Instance.Warning($"The kept name of {FolderOf(userId)} could not be checked: {e.GetType().Name}");
        }
    }

    /// <summary>Whether a name can be shown to others. A safety model judges sentences and hardly reacts to a bare name, so a language model looks as well.</summary>
    /// <exception cref="Exception">A check failed. A name that nobody could check is not used.</exception>
    private async Task<bool> IsFineNameAsync(string name)
    {
        var fit = IsForAllAgesAsync(name);
        var fine = JudgeNameAsync(name);
        await Task.WhenAll(fit, fine);
        return await fit && await fine;
    }

    private async Task<bool> JudgeNameAsync(string name)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        limit.CancelAfter(LongestNameCheck);
        var judged = await Emerge.Run<NameDraft>(LLMModel.Gemini35FlashLite, pass =>
        {
            pass.SystemPrompt = NameDraft.Guide;
            pass.Command = $"The name: {JsonSerializer.Serialize(name)}";
            pass.ReasoningEffort = ReasoningEffort.None;
        }, limit.Token).AsTask();
        return judged.IsFine;
    }

    // ---------- checks for all ages ----------

    /// <exception cref="Exception">The check failed twice. What nobody could check is not used.</exception>
    private async Task<bool> IsForAllAgesAsync(string text)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(TimeSpan.FromSeconds(4), app.StoppingToken);
                return Rules.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e) when (attempt == 1 && !app.StoppingToken.IsCancellationRequested)
            {
                Log.Instance.Warning($"A check in room {Room} is tried again: {e.GetType().Name}");
            }
        }
    }

    /// <summary>Whether something an AI wrote may be shown and read aloud. What was refused or could not be checked may not.</summary>
    private async Task<bool> IsFitAsync(string text)
    {
        try
        {
            return text.Length > 0 && await IsForAllAgesAsync(text);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Something the guide wrote could not be checked in room {Room}, so it is not used: {e.GetType().Name}");
            return false;
        }
    }

    // ---------- deleting ----------

    private async Task ForgetMeAsync()
    {
        OnlyHumansAct.Require("delete data");
        var userId = ReactiveScope.UserId;
        await KnowAsync(userId);
        _isForgetting.Value = false;
        _problem.Value = null;
        await ForgetEverywhereAsync(userId);
    }

    /// <summary>The name and the hunts that the person shared go. The count of the day goes too, because the account is gone.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args)
    {
        _used.ClearFor(args.UserId);
        await ForgetEverywhereAsync(args.UserId);
        _called.ClearFor(args.UserId);
    }

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await ForgetAsync(userId, now);
        await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
    }

    /// <summary>Another room may have written something of theirs just before it heard, so each one deletes again after its last write.</summary>
    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At)).ObserveInBackground();

    private async Task HearForgottenAsync(string userId, DateTimeOffset at)
    {
        try
        {
            await ForgetAsync(userId, at);
        }
        catch (Exception e)
        {
            // The room that they asked has deleted the hunts, and here nothing from before is written any more
            Log.Instance.Warning($"Room {Room} could not delete again what {FolderOf(userId)} deleted: {e.GetType().Name}");
        }
    }

    private async Task ForgetAsync(string userId, DateTimeOffset now)
    {
        var folder = FolderOf(userId);

        // From here on nothing from before is written
        var deleting = _keeping.ForgetAsync(folder, now, () => app.Files.Private.DeleteFolderAsync($"hunts/{folder}", permanently: true));

        // An empty name stays in place of the old one. A name from before names were checked may still be kept in a room that is asleep:
        // it is never shown or moved over again, and it is cleared when the person next opens that room
        _called.SetFor(userId, new Called("", false));
        UseName(userId, "");

        foreach (var client in app.Clients.Where(c => c.UserId == userId))
        {
            _link.SetFor(client.SessionId, null);
        }

        await deleting;
    }

    /// <summary>The shared hunts that nobody has opened for 90 days are deleted.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task ForgetOldAsync()
    {
        var files = new List<(string Path, DateTimeOffset WrittenAt)>();

        await foreach (var entry in app.Files.Private.EnumerateAsync("hunts"))
        {
            if (entry is { IsShipped: false, LastModified: { } writtenAt })
            {
                files.Add((entry.Path, writtenAt));
            }
        }

        var old = Rules.Old(files, DateTimeOffset.UtcNow).ToList();

        foreach (var path in old)
        {
            await app.Files.Private.DeleteAsync(path, permanently: true);
        }

        if (old.Count > 0)
        {
            Log.Instance.Info($"{old.Count} shared hunts that nobody had opened for {Rules.KeptDays} days were deleted");
        }
    }
}
