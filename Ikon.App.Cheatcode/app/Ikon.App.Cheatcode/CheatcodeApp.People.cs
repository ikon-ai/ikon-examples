/// <summary>Sharing a world, taking it back, and forgetting a person.</summary>
public partial class CheatcodeApp
{
    private const string About =
        "What you ask for goes to Google's Gemini, which writes the cheat. When you speak, your voice goes to Groq first, which turns it into text. Neither of them trains on it. Google may keep a request that it flags for up to 90 days. "
        + "Your cheats and the words you asked for them with are kept for you, and deleted when you haven't come for 90 days. "
        + "A link carries the names and the code of your cheats, never your words. Before there is one, OpenAI's moderation and a Google model read the cheats and your wishes; "
        + "when Google's model fails, one of OpenAI's reads them, and OpenAI may keep that for up to 30 days. None of them trains on it.";

    private async Task OpenSharingAsync()
    {
        _link.Value = null;
        _hasLinks.Value = await _keeper.HasLinksAsync(UserId);
        _isSharing.Value = true;
    }

    /// <summary>Keeps the cheats that are on as they are now, under a link that never changes what it opens.</summary>
    private async Task ShareAsync()
    {
        if (_isChecking.Value)
        {
            return;
        }

        var client = ReactiveScope.ClientId;
        _isChecking.Value = true;

        try
        {
            var shared = await _keeper.ShareAsync(UserId, _cheats.Value);

            if (shared.Key == null)
            {
                _isSharing.SetFor(client, false);
                _note.SetFor(client, shared.WhyNot);
                return;
            }

            _hasLinks.SetFor(UserId, true);
            _link.SetFor(client, app.JoinUrl(new { world = shared.Key }));
        }
        finally
        {
            _isChecking.SetFor(client, false);
        }
    }

    private async Task StopSharingAsync()
    {
        await _keeper.StopSharingAsync(UserId);
        _hasLinks.Value = false;
        _link.Value = null;
        _isSharing.Value = false;
        _isAbout.Value = false;
        _note.Value = "The links you shared don't open any more.";
    }

    private async Task ForgetMeAsync()
    {
        await _keeper.ForgetAsync(UserId);
        _mine.SetFor(UserId, []);
        _hasLinks.Value = false;

        foreach (var client in app.Clients.Ids.ToList())
        {
            _cheats.SetFor(client, []);
            _visiting.SetFor(client, false);
            _round.SetFor(client, _round.ValueFor(client) + 1);
            _won.SetFor(client, false);
            _link.SetFor(client, null);
            _isSharing.SetFor(client, false);
        }

        _isAbout.Value = false;
        _note.Value = "Your cheats and the links to them are deleted.";
    }

    /// <summary>The platform deletes the rows of a deleted account itself. This runs the app's own deletion as well, in case the platform's missed a row.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => _keeper.ForgetAsync(args.UserId);

    /// <summary>Deletes worlds whose person didn't come for 90 days, also those from before worlds had a table, and links that nobody opened for as long.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var (worlds, links) = await _keeper.ForgetUnusedAsync();
        var oldWorlds = await new Store(app).TakeOldWorldsAsync(_keeper.Now - Keeper.Lifetime);

        // Before worlds were checked, each link was a file that held its maker's words. Those links don't open any more, so the files are deleted
        var files = (await app.Files.Private.ListAsync("worlds")).Where(f => !f.IsShipped).ToList();

        foreach (var file in files)
        {
            await app.Files.Private.DeleteAsync(file.Path, permanently: true);
        }

        if (worlds > 0 || links > 0 || oldWorlds > 0 || files.Count > 0)
        {
            Log.Instance.Info($"Deleted {worlds} worlds, {links} links and {oldWorlds} worlds from before the table that nobody used for {Keeper.Lifetime.Days} days, and {files.Count} old files");
        }
    }
}
