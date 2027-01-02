/// <summary>What people are called, what they have used today, and the checks before anybody else sees their words.</summary>
public partial class InsideJobApp
{
    private static readonly TimeSpan LongestNameCheck = TimeSpan.FromSeconds(8);

    /// <summary>An <see cref="Allowance"/> as the app's instances send it to each other.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Talks, int Buildings, int Names);

    /// <summary>One for each person, the same in every room they are in.</summary>
    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    private Allowance AllowanceOf(string userId) =>
        (_used.ValueFor(userId) is { } used ? new Allowance(used.Day, used.Talks, used.Buildings, used.Names) : new Allowance(Today)).On(Today);

    /// <returns>Whether the person had one left today. It is counted then.</returns>
    private bool TryUse(string userId, Costly what)
    {
        var now = AllowanceOf(userId);

        if (!now.Has(what))
        {
            return false;
        }

        now = now.Use(what);
        _used.SetFor(userId, new Used(now.Day, now.Talks, now.Buildings, now.Names));
        return true;
    }

    private void Use(string userId, Costly what)
    {
        if (!TryUse(userId, what))
        {
            throw new UserException(Allowance.Sentence(what));
        }
    }

    /// <summary>Whether the sneaker has used up the talks of the day. Then guards answer from written lines and without voices.</summary>
    private bool IsPlain => _kept.TryGetValue(Sneaker, out var kept) && !AllowanceOf(kept.UserId).Has(Costly.Talk);

    // ---------- names ----------

    private async Task RenameAsync()
    {
        var name = Words.Clean(_nameDraft.Value, Words.LongestName);

        if (name.Length == 0)
        {
            throw new UserException("Write a name first.");
        }

        var (me, userId, askedAt) = (ReactiveScope.ClientId, ReactiveScope.UserId, DateTimeOffset.UtcNow);

        if (name == Find(me)?.Name)
        {
            return;
        }

        Use(userId, Costly.Name);
        bool isFine;

        try
        {
            isFine = await IsFineNameAsync(name);
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Warning($"The new name of {Keeper.FolderOf(userId)} could not be checked: {e.GetType().Name}");
            throw new UserException("Your name couldn't be checked. Try again.");
        }

        if (!isFine)
        {
            throw new UserException("That name can't be used here. Try another one.");
        }

        await KeepAsync(me, askedAt, k => k with { Name = name, IsNameChecked = true, UsedOn = Today });

        if (!_keeper.IsForgotten(userId, askedAt))
        {
            UseName(userId, name);
        }
    }

    /// <summary>Uses a name that has been checked on every page of the person in this room.</summary>
    private void UseName(string userId, string name)
    {
        var pages = _kept.Where(k => k.Value.UserId == userId).Select(k => k.Key).ToArray();

        lock (_gate)
        {
            _people.Value = [.. _people.Value.Select(p => pages.Contains(p.Id) ? p with { Name = name } : p)];
        }

        foreach (var page in pages)
        {
            _nameDraft.SetFor(page, name);
        }
    }

    /// <summary>Checks a name that was kept before names were checked twice. Until it has passed, the person has a ready name.</summary>
    private async Task CheckKeptNameAsync(int client, string userId, string name)
    {
        var askedAt = DateTimeOffset.UtcNow;

        try
        {
            var isFine = await IsFineNameAsync(name);
            await KeepAsync(client, askedAt, k => k.Name == name ? k with { Name = isFine ? name : "", IsNameChecked = isFine } : k);

            if (isFine && !_keeper.IsForgotten(userId, askedAt) && KeepsakesOf(client).Name == name)
            {
                UseName(userId, name);
            }
        }
        catch (Exception e)
        {
            // The ready name stays, and the next visit tries again
            Log.Instance.Warning($"The kept name of {Keeper.FolderOf(userId)} could not be checked: {e.GetType().Name}");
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

    /// <summary>What can't be checked is refused.</summary>
    private static async Task<bool> IsForAllAgesAsync(string words)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(TimeSpan.FromSeconds(5));
                return Words.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check some words for all ages failed: {e.GetType().Name}");

                if (attempt == 2)
                {
                    throw new UserException("That couldn't be checked. Try again.");
                }
            }
        }
    }

    private static async Task RequireForAllAgesAsync(string words)
    {
        if (!await IsForAllAgesAsync(words))
        {
            throw new UserException("Keep it fit for all ages, please.");
        }
    }
}
