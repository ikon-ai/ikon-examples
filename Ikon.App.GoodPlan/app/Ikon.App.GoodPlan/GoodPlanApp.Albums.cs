/// <summary>The albums and what a person has of their own. <see cref="Gallery"/> knows where everything is.</summary>
public partial class GoodPlanApp
{
    private const int MostAlbums = 12;

    private readonly Gallery _gallery = new(new Tree(app.Files.Private), new Tree(app.Files.Public), TimeProvider.System);

    /// <summary>When people deleted their data here, so that a character that is still being drawn isn't kept.</summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _erasedAt = new();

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

        public Task WriteAsync(string path, string text) => files.WriteTextAsync(path, text, new AppFileWriteOptions { MimeType = "application/json", IsTemporary = true });

        public Task WriteAsync(string path, byte[] bytes, string type) => files.WriteBytesAsync(path, bytes, type);

        public Task DeleteAsync(string path) => files.DeleteAsync(path, permanently: true);

        public Task DeleteFolderAsync(string folder) => files.DeleteFolderAsync(folder, permanently: true);

        public async Task<IReadOnlyList<Entry>> ListAsync(string folder) => [.. (await files.ListAsync(folder)).Where(f => !f.IsShipped).Select(f => new Entry(f.Path, f.LastModified ?? DateTimeOffset.UtcNow))];
    }

    // An album says who made which plan only by a hash, which is enough to find a person's part in it again
    private static string HashOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"goodplan:{userId}")))[..24];

    /// <summary>Writes the album as it is now: after each round, so that a game that nobody finishes has one too, and again when a picture or a voice of a told comic comes late.</summary>
    private async Task KeepAlbumAsync()
    {
        if (HostId is not { } host)
        {
            return;
        }

        Dictionary<string, string> people = [];
        List<Story> stories = [];
        Album? written = null;
        var left = await _gallery.KeepAsync(() =>
        {
            lock (_gate)
            {
                var game = _game.Value;
                var kept = Rules.Kept(game);
                people = kept.Select(s => s.Who).Append(host).Distinct().ToDictionary(HashOf);
                stories = [.. kept.Select(s => s with { Who = HashOf(s.Who) })];
                var winners = Rules.Winners(game).Select(p => new Winner(HashOf(p.Id), p.Name)).Where(w => stories.Any(s => s.Who == w.Who));
                return written = new Album(_albumId.Value, HashOf(host), stories, _albumFrom) { Winners = [.. winners] };
            }
        });
        var album = written!;

        if (left == null)
        {
            // Its host has deleted it, or all their data, on another page
            lock (_gate)
            {
                if (_albumId.Value == album.Id)
                {
                    StartAlbum();
                    Change(g => g with { Told = [], Stories = [] });
                }
            }

            return;
        }

        foreach (var gone in stories.Where(s => left.Stories.All(l => l.Id != s.Id)))
        {
            _workshop.Stop(gone.Id);
            Change(g => Rules.Remove(g, gone.Id));
        }

        foreach (var (who, userId) in people)
        {
            if (who == left.Host || left.Stories.Any(s => s.Who == who))
            {
                await ListAsync(userId, left);
            }
        }
    }

    private void StartAlbum()
    {
        _albumId.Value = NewId();
        _albumFrom = DateTimeOffset.UtcNow;
    }

    private static Poster PosterOf(Album album)
    {
        var cover = album.Stories.OrderByDescending(s => s.Points).First();
        return new Poster(album.Id, cover.Title, cover.Panels.Select(p => p.Picture).LastOrDefault(p => p.Length > 0) ?? cover.Hero.Url);
    }

    private async Task ListAsync(string userId, Album album)
    {
        await _posters.LoadForAsync(userId);
        var others = _posters.ValueFor(userId).All.Where(p => p.Id != album.Id).ToList();
        _posters.UpdateFor(userId, now => new Posters([.. album.Stories.Count == 0 ? [] : new[] { PosterOf(album) }, .. now.All.Where(p => p.Id != album.Id).Take(MostAlbums - 1)]));

        if (album.Host != HashOf(userId))
        {
            return;
        }

        foreach (var old in others.Skip(MostAlbums - 1))
        {
            if (await _gallery.ReadAsync(old.Id) is { } gone && gone.Host == album.Host)
            {
                await _gallery.DeleteAsync(old.Id);
            }
        }
    }

    /// <summary>Takes albums out of a person's list that have been deleted, and covers whose comic was taken back.</summary>
    private async Task TidyShelfAsync(string userId)
    {
        try
        {
            await _gallery.UsedAsync(HashOf(userId));
            var listed = _posters.ValueFor(userId).All.Select(p => p.Id).ToList();
            var albums = (await Task.WhenAll(listed.Select(_gallery.ReadAsync))).OfType<Album>().Where(a => a.Stories.Count > 0).ToDictionary(a => a.Id, PosterOf);

            if (!_posters.ValueFor(userId).All.Where(p => listed.Contains(p.Id)).SequenceEqual(albums.Values))
            {
                _posters.UpdateFor(userId, now => new Posters([.. now.All.Select(p => listed.Contains(p.Id) ? albums.GetValueOrDefault(p.Id) : p).OfType<Poster>()]));
            }
        }
        catch (Exception e)
        {
            // The list is read again on the next visit
            Log.Instance.Warning($"The albums of user {userId} could not be looked through: {e.Message}");
        }
    }

    private async Task<Album?> OpenAlbumAsync(string id)
    {
        var album = await _gallery.ReadAsync(id);

        if (album != null)
        {
            _gallery.UsedAsync(id).ObserveInBackground();
        }

        return album;
    }

    private static bool IsMine(Album album) => album.Host == HashOf(ReactiveScope.UserId);

    /// <summary>Takes one comic out of an album that is opened by its link.</summary>
    private async Task RemoveFromAlbumAsync(Album album, Story story)
    {
        var who = HashOf(ReactiveScope.UserId);

        if (!album.CanRemove(story, who))
        {
            throw new UserException("Only the host and the one who made the plan can do that.");
        }

        _album.Value = await _gallery.RemoveAsync(album.Id, story.Id, who);
    }

    private async Task DeleteWholeAlbumAsync(Album album)
    {
        if (!IsMine(album))
        {
            throw new UserException("Only the host of the game can do that.");
        }

        await _gallery.DeleteAsync(album.Id);
        _posters.Update(now => new Posters([.. now.All.Where(p => p.Id != album.Id)]));
        _album.Value = null;
    }

    /// <summary>Deletes everything the app knows about the person who presses. Only today's count of comics stays, or deleting would lift the limit.</summary>
    private async Task DeleteMineAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        _erasedAt[userId] = DateTimeOffset.UtcNow;
        _isCasting.Value = false;
        _planDraft.Value = _troubleDraft.Value = _lookDraft.Value = "";
        _posters.Value = new Posters([]);
        _me.SetFor(userId, Newcomer());
        _nameDraft.Value = Mine.Name;
        CancellationToken stop;

        lock (_gate)
        {
            if (HostId == userId)
            {
                // The album goes with its host, and the game that filled it
                stop = StartGame(g => Rules.Without(Rules.Again(Rules.WithoutTroubles(g, HashOf(userId)), Fresh(g)), userId));
            }
            else
            {
                foreach (var story in _game.Value.Stories.Concat(_game.Value.Told).Where(s => s.Who == userId).ToList())
                {
                    _workshop.Stop(story.Id);
                    _gallery.DropAsync(_albumId.Value, story.Id).ObserveInBackground();
                }

                var game = Change(g => Rules.WithoutTroubles(Rules.Without(g, userId), HashOf(userId)));

                if (game.Phase == Phase.Tell && game.Stories.All(s => s.Id != _beat.Value.StoryId))
                {
                    SkipPart();
                }
            }
        }

        await _gallery.EraseAsync(HashOf(userId));
        _problem.SetFor(client, null);
    }

    /// <summary>A person's name, character, limits and list of albums are their own state, which IKON deletes itself. Their comics and pictures are not.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => _gallery.EraseAsync(HashOf(args.UserId));

    [Scheduled(Weekly = "Monday 04:15", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        if (await _gallery.ForgetOldAsync() is > 0 and var count)
        {
            Log.Instance.Info($"{count} albums that nobody opened for {Gallery.Lifetime.Days} days were deleted");
        }
    }
}
