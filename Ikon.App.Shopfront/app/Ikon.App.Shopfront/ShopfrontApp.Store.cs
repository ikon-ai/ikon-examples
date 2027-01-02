/// <summary>A finished campaign that comes with the app. scripts/keep-example.py makes one from a campaign made in the app.</summary>
public sealed record Example(string Id, Campaign Campaign, IReadOnlyList<Scene> Scenes);

/// <summary>Opens, saves and deletes. <see cref="Cabinet"/> knows where everything is.</summary>
public partial class ShopfrontApp
{
    private const int MostMine = 24;

    private readonly Cabinet _cabinet = new(new Tree(app.Files.Private), new Tree(app.Files.Public), TimeProvider.System);

    /// <summary>Whose photo is becoming a campaign, hashed.</summary>
    private string _maker = "";

    private sealed class Tree(AppFileTree files) : ITree
    {
        public async Task<string?> ReadAsync(string path)
        {
            try
            {
                return await files.ReadTextAsync(path);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }

        // Every change writes the campaign again, and what it was before that is not worth keeping
        public Task WriteAsync(string path, string text) => files.WriteTextAsync(path, text, new AppFileWriteOptions { MimeType = "application/json", IsTemporary = true });

        public Task WriteAsync(string path, byte[] bytes, string type) => files.WriteBytesAsync(path, bytes, type);

        public Task DeleteAsync(string path) => files.DeleteAsync(path, permanently: true);

        public Task DeleteFolderAsync(string folder) => files.DeleteFolderAsync(folder, permanently: true);

        public async Task<IReadOnlyList<Entry>> ListAsync(string folder) => [.. (await files.ListAsync(folder)).Where(f => !f.IsShipped).Select(f => new Entry(f.Path, f.LastModified ?? DateTimeOffset.UtcNow))];
    }

    private static bool IsId(string id) => id.Length == 24 && id.All(char.IsAsciiHexDigitLower);

    private async Task<IReadOnlyList<Example>> ReadExamplesAsync()
    {
        var files = (await app.Files.Private.ListAsync("examples")).Where(f => f.IsShipped && f.Path.EndsWith(".json", StringComparison.Ordinal)).OrderBy(f => f.Path, StringComparer.Ordinal);
        return [.. (await Task.WhenAll(files.Select(f => app.Files.Private.ReadTextAsync(f.Path)))).Select(text => JsonSerializer.Deserialize<Example>(text)!)];
    }

    private async Task<Project?> ReadProjectAsync(string room)
    {
        var project = await _cabinet.ReadAsync(room);

        if (project != null)
        {
            _cabinet.UsedAsync(room).ObserveInBackground();
        }

        return project;
    }

    private async Task<ShopPage?> ReadPageAsync(string id)
    {
        var page = IsId(id) ? await _cabinet.ReadPageAsync(id) : null;

        if (page != null)
        {
            _cabinet.UsedAsync(id).ObserveInBackground();
        }

        return page;
    }

    /// <summary>Writes the campaign as it is now.</summary>
    private async Task KeepAsync()
    {
        if (app.SessionIdentity.Room is not { } room)
        {
            return;
        }

        try
        {
            await _cabinet.SaveAsync(room, Update);
        }
        catch (Exception e)
        {
            // The next change writes it again
            Log.Instance.Warning($"The campaign of room {room} was not saved: {e.Message}");
        }
    }

    /// <summary>Puts the campaign in a person's list, and leaves a mark by which it is found when the person's data is deleted.</summary>
    private async Task ListAsync(string userId, bool isOwner)
    {
        if (app.SessionIdentity.Room is not { } room || _project.Value is not { } project)
        {
            return;
        }

        try
        {
            if (isOwner)
            {
                var mine = new Mine(room, project.Now.Copies[0][Slot.Name], project.Now.Product.Cutout.Url);
                _mine.SetFor(userId, new Mines([mine, .. _mine.ValueFor(userId).All.Where(m => m.Room != room).Take(MostMine - 1)]));
            }

            await _cabinet.MarkAsync(HashOf(userId), room);
        }
        catch (Exception e)
        {
            // The campaign is made and saved, and the next change lists it again
            Log.Instance.Warning($"The campaign of room {room} was not put in a person's list: {e.Message}");
        }
    }

    private async Task<Picture> KeepPictureAsync(string projectId, string name, byte[] bytes, string type, int width, int height) =>
        await _cabinet.KeepPictureAsync(projectId, name, bytes, type) is { } path ? new Picture(path, await app.Files.Public.GetUrlAsync(path), width, height) : new Picture("", "", width, height);

    /// <summary>The bytes of a picture that a person's campaign or an example has.</summary>
    private Task<byte[]> ReadPictureAsync(Picture picture) => app.Files.Public.ReadBytesAsync(picture.Path);

    private string? WhyNotDelete => _project.Value is not { } project ? "There is no campaign here yet." : project.Owner != Me ? "Only the person who made the campaign can delete it." : null;

    /// <summary>Deletes the campaign with its pictures and its shop page.</summary>
    private async Task DeleteAsync()
    {
        if (WhyNotDelete is { } reason)
        {
            throw new UserException(reason);
        }

        var room = app.SessionIdentity.Room!;
        Project project;

        lock (_gate)
        {
            project = _project.Value!;
            _project.Value = null;
        }

        _piece.Value = null;
        _mine.Value = new Mines([.. _mine.Value.All.Where(m => m.Room != room)]);
        await _cabinet.DeleteAsync(room, project);
    }

    /// <summary>Puts the shop page online as the campaign is now, or brings it up to date.</summary>
    private async Task PublishAsync()
    {
        OnlyHumansAct.Require("put the shop page online");
        var project = Own();
        var id = project.PageId.Length > 0 ? project.PageId : NewId();
        await _cabinet.PublishAsync(ShopPage.Of(id, project));
        Update(p => p with { PageId = id });
        await KeepAsync();
        await ListAsync(ReactiveScope.UserId, isOwner: project.Owner == Me);
    }

    private async Task UnpublishAsync()
    {
        if (_project.Value is { PageId.Length: > 0 } project)
        {
            Update(p => p with { PageId = "" });
            await _cabinet.UnpublishAsync(project.PageId);
            await KeepAsync();
        }
    }

    /// <summary>Deletes everything the app knows about the person who presses. Only the number of campaigns made today stays, or deleting would lift the limit.</summary>
    private async Task DeleteMineAsync()
    {
        var (client, me) = (ReactiveScope.ClientId, Me);

        lock (_gate)
        {
            // A photo on its way must not become a campaign afterwards
            if (_making.Value != null && _maker == me)
            {
                _makingNumber++;
                _making.Value = null;
            }
        }

        // ClearFor was seen to bring the old list back a moment later
        _name.Value = null;
        _mine.Value = new Mines([]);
        await _cabinet.EraseAsync(me);
        await KeepAsync();
        _nameDraft.SetFor(client, "");
        _noteDraft.SetFor(client, "");
        _wish.SetFor(client, "");
        _piece.SetFor(client, null);
    }

    /// <summary>A person's name, limits and list are their own state, which IKON deletes itself. Their campaigns, and what they wrote in others', are not.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => _cabinet.EraseAsync(HashOf(args.UserId));

    [Scheduled(Weekly = "Monday 04:00", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        if (await _cabinet.ForgetOldAsync() is > 0 and var count)
        {
            Log.Instance.Info($"{count} campaigns that nobody opened for {Cabinet.Lifetime.Days} days were deleted");
        }
    }
}
