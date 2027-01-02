// Deleting a walk, everything of one person, and walks that nobody opened for a long time.
public partial class SnagApp
{
    // Each open walk has its own copy, so the others are told to look whether theirs is still there
    private static readonly GlobalSignal WalksDeleted = new();

    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isForgetting = new(false);

    private sealed record HelpersRow(string[] Helpers);

    /// <summary>Deletes this walk with its faults and close-ups, for everybody.</summary>
    private async Task DeleteAsync()
    {
        Require(Part.Owner, "Only the person who started the walk can delete it.");

        await using (var db = await OpenAsync())
        {
            await db.ExecuteAsync("DELETE FROM snag_walk WHERE room = @Room", new { Room });
        }

        await CloseAsync();
        await GoAsync(app.JoinUrl(new { }));
    }

    /// <summary>The walk is gone: nobody here gets anything of it any more, and its link opens nothing.</summary>
    private async Task CloseAsync()
    {
        if (_filming.Value is { } filming)
        {
            await EndAsync(filming);
        }

        lock (_gate)
        {
            _walk.Value = null;
            _owner = null;
        }

        _shots.Clear();
        _checked.Clear();
        _isShared.Value = false;
        Seat();
    }

    /// <summary>"Delete my data": every walk that the person began, with or without an account, and their devices' right to film in other walks.</summary>
    private async Task ForgetMeAsync()
    {
        var client = ReactiveScope.ClientId;
        await ForgetAsync(ReactiveScope.UserId);
        _earlier.SetFor(client, []);
        _isForgetting.SetFor(client, false);
    }

    /// <summary>The platform deletes the person's rows when their account is deleted. This does the rest, and tells the open walks.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task ForgetPersonAsync(UserDataErasureEventArgs args) => ForgetAsync(args.UserId);

    private async Task ForgetAsync(string userId)
    {
        await using (var db = await OpenAsync())
        {
            // The faults and close-ups go with their walk. The counts of the day stay, or deleting would give a new day.
            await db.ExecuteAsync("""
                DELETE FROM snag_walk WHERE user_id = @userId;
                UPDATE snag_walk SET helpers = array_remove(helpers, @userId) WHERE @userId = ANY(helpers);
                """, new { userId });
        }

        await WalksDeleted.PublishAsync();
    }

    /// <summary>Looks whether this walk is still there, and who its owner's devices are.</summary>
    private void Recheck() => Task.Run(async () =>
    {
        HelpersRow? row;

        await using (var db = await OpenAsync())
        {
            row = await db.QueryFirstOrDefaultAsync<HelpersRow>("SELECT helpers AS Helpers FROM snag_walk WHERE room = @Room", new { Room });
        }

        if (row == null)
        {
            await CloseAsync();
        }
        else if (_owner is { } owner && !owner.Helpers.SequenceEqual(row.Helpers))
        {
            _owner = owner with { Helpers = row.Helpers };
            Seat();
        }
    }).ObserveInBackground();

    /// <summary>Deletes the walks that nobody opened for 90 days. Also cuts whole pictures, which earlier versions of the app saved, to their close-ups.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        int old;
        int cut;

        await using (var db = await OpenAsync())
        {
            old = await db.ExecuteAsync("DELETE FROM snag_walk WHERE opened < now() - @KeptUnused", new { Limits.KeptUnused });
            await db.ExecuteAsync("DELETE FROM snag_use WHERE day < current_date - 1");
            cut = await CutAllOldAsync(db);
        }

        if (cut > 0)
        {
            Log.Instance.Info($"Cut {cut} whole pictures that an earlier version saved to their close-ups");
        }

        if (old > 0)
        {
            Log.Instance.Info($"Deleted {old} walks that nobody opened for {Limits.KeptUnused.TotalDays:0} days");
            await WalksDeleted.PublishAsync();
        }
    }
}
