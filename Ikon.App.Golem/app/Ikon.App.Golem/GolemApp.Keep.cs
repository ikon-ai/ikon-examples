/// <summary>The shelf, the links and forgetting.</summary>
public partial class GolemApp
{
    private readonly Keeper _keeper = new(new Store(app), new Guard(), TimeProvider.System);

    // The instance is one person's, so its shelf is theirs
    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Figure>> _figures = new([]);

    // Whatever reads the shelf, saves and then writes the list above holds this, so that a second window opening can't put back a list from before a figure was added
    private readonly SemaphoreSlim _shelving = new(1, 1);

    // The link that the figure on the table came from, while it is somebody else's
    [ServerOnly]
    private readonly ClientReactive<string?> _visiting = new(null);

    [ServerOnly]
    private readonly ClientReactive<string?> _link = new(null);
    private readonly ClientReactive<bool> _isSharing = new(false);
    private readonly ClientReactive<bool> _hasLinks = new(false);
    private readonly ClientReactive<bool> _isChecking = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);

    // The UTC day on which the person had the AIs do as much as one day allows
    private readonly Reactive<DateOnly?> _madeEnoughOn = new(null);
    private readonly Reactive<DateOnly?> _talkedEnoughOn = new(null);

    private DateOnly Today => DateOnly.FromDateTime(_keeper.Now.UtcDateTime);

    private bool IsMine(Figure figure) => _figures.Value.Any(f => f.Id == figure.Id);

    private async Task ArriveAsync()
    {
        var (made, talked) = (_keeper.IsEnoughAsync(UserId, Use.Make), _keeper.IsEnoughAsync(UserId, Use.Talk));
        await _shelving.WaitAsync();

        try
        {
            if (_shelf.ValueFor(UserId) is { Count: > 0 } old)
            {
                foreach (var figure in old.Reverse())
                {
                    await _keeper.AddAsync(UserId, figure, _keeper.Now);
                }

                _shelf.SetFor(UserId, []);
            }

            _figures.Value = await _keeper.ArriveAsync(UserId);
        }
        finally
        {
            _shelving.Release();
        }

        _madeEnoughOn.Value = await made ? Today : null;
        _talkedEnoughOn.Value = await talked ? Today : null;
    }

    /// <summary>Counts something that costs, before it is done.</summary>
    /// <exception cref="UserException">The person has used up the day's limit.</exception>
    private async Task UseAsync(Use use)
    {
        if (await _keeper.UseAsync(UserId, use) is not { } enough)
        {
            return;
        }

        if (use != Use.Share)
        {
            (use == Use.Make ? _madeEnoughOn : _talkedEnoughOn).Value = Today;
        }

        throw new UserException(enough);
    }

    /// <summary>
    /// Changes a figure as it is now, saves it when it is on the shelf, and shows it where it stands on the table. An answer, a remodelling and a
    /// picture can arrive together, and each changes what the others left.
    /// </summary>
    /// <param name="change">Gets the newest figure and returns it changed.</param>
    /// <returns>The figure with the change, or null when it is gone: removed meanwhile, here or by deleting the data, or no longer on the table.</returns>
    private async Task<Figure?> KeepAsync(int client, string figureId, Func<Figure, Figure> change)
    {
        await _shelving.WaitAsync();

        try
        {
            Figure? figure;

            if (_figures.Value.Any(f => f.Id == figureId))
            {
                figure = await _keeper.ChangeAsync(UserId, figureId, change);
                _figures.Value = [.. _figures.Value.Where(f => figure != null || f.Id != figureId).Select(f => f.Id == figureId ? figure! : f)];
            }
            else
            {
                // Somebody else's figure is nowhere but on this table
                figure = _figure.ValueFor(client) is { } met && met.Id == figureId ? change(met) : null;
            }

            if (figure != null && _figure.ValueFor(client).Id == figureId)
            {
                _figure.SetFor(client, figure);
            }

            return figure;
        }
        finally
        {
            _shelving.Release();
        }
    }

    /// <summary>Puts a new figure on the shelf and on the table.</summary>
    /// <param name="begun">When the person asked for it.</param>
    /// <returns>False when the shelf is full, or the person deleted their data meanwhile.</returns>
    private async Task<bool> AddAsync(int client, Figure figure, DateTimeOffset begun)
    {
        await _shelving.WaitAsync();

        try
        {
            if (!await _keeper.AddAsync(UserId, figure, begun))
            {
                return false;
            }

            _figures.Value = [figure, .. _figures.Value.Where(f => f.Id != figure.Id)];
        }
        finally
        {
            _shelving.Release();
        }

        _figure.SetFor(client, figure);
        return true;
    }

    /// <summary>Keeps a copy of somebody else's figure. It is the visitor's own from then on.</summary>
    private async Task KeepCopyAsync()
    {
        var (figure, key) = (_figure.Value, _visiting.Value);

        if (key == null || !await _keeper.IsLinkedAsync(key))
        {
            Open(Figure.Raw);
            throw new UserException(Keeper.Gone);
        }

        if (!await AddAsync(ReactiveScope.ClientId, figure, _keeper.Now))
        {
            throw new UserException(WhyNotMake() ?? Keeper.Gone);
        }

        _visiting.Value = null;
    }

    /// <summary>Takes a figure off the shelf. Its links stop working at once.</summary>
    private async Task RemoveAsync(Figure figure)
    {
        await _shelving.WaitAsync();

        try
        {
            await _keeper.RemoveAsync(UserId, figure.Id);
            _figures.Value = [.. _figures.Value.Where(f => f.Id != figure.Id)];
        }
        finally
        {
            _shelving.Release();
        }

        Open(Figure.Raw);
    }

    private async Task OpenSharingAsync()
    {
        var figure = _figure.Value;
        _link.Value = await _keeper.LinkOfAsync(UserId, figure) is { } key ? app.JoinUrl(new { figure = key }) : null;
        _hasLinks.Value = await _keeper.HasLinksAsync(UserId, figure.Id);
        _isSharing.Value = true;
    }

    /// <summary>Makes a link to a checked copy of the figure as it is now. The link never changes what it opens.</summary>
    private async Task ShareAsync()
    {
        var figure = _figure.Value;
        _isChecking.Value = true;

        try
        {
            var shared = await _keeper.ShareAsync(UserId, figure);

            if (shared.Key == null)
            {
                _isSharing.Value = false;
                throw new UserException(shared.WhyNot ?? Keeper.NotChecked);
            }

            _link.Value = app.JoinUrl(new { figure = shared.Key });
            _hasLinks.Value = true;
        }
        finally
        {
            _isChecking.Value = false;
        }
    }

    private async Task StopSharingAsync()
    {
        var figure = _figure.Value;
        await _keeper.UnlinkAsync(UserId, figure.Id);
        _link.Value = null;
        _hasLinks.Value = false;
        _isSharing.Value = false;
        _note.Value = $"The links to {figure.Name} don't work any more.";
    }

    private async Task VisitAsync(int client, string key)
    {
        if (await _keeper.VisitAsync(key) is not { } figure)
        {
            _note.SetFor(client, Keeper.Gone);
            return;
        }

        var mine = _figures.Value.FirstOrDefault(f => f.Id == figure.Id);
        _figure.SetFor(client, mine ?? figure);
        _visiting.SetFor(client, mine == null ? key : null);
        Play(client, Mood.Happy, Gesture.Wave);
    }

    /// <summary>Deletes the figures of the person who presses, their talks and their links. Only today's counts stay, or deleting would lift the limit.</summary>
    private async Task ForgetMeAsync()
    {
        await _shelving.WaitAsync();

        try
        {
            await _keeper.ForgetAsync(UserId);
            _shelf.SetFor(UserId, []);
            _figures.Value = [];
        }
        finally
        {
            _shelving.Release();
        }

        foreach (var client in app.Clients.Ids)
        {
            Audio.Stop(MediaTargets.To([client]), "speech");
            _figure.SetFor(client, Figure.Raw);
            _visiting.SetFor(client, null);
            _said.SetFor(client, "");
            _link.SetFor(client, null);
            _isSharing.SetFor(client, false);
        }

        _isAbout.Value = false;
        _note.Value = "Your figures, their talks and the links to them are deleted.";
    }

    /// <summary>
    /// Runs when an account is deleted, in an instance that is nobody's. The platform deletes the account's rows and its shelf from before figures
    /// had a table itself. This leaves the mark that keeps the person's own instance from saving a figure it is still modelling.
    /// </summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => _keeper.ForgetAsync(args.UserId);

    /// <summary>Deletes figures whose person didn't come for 90 days, links that nobody opened for as long, and shelves from before figures had a table that are as old.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var (figures, links) = await _keeper.ForgetUnusedAsync();
        var shelves = await new Store(app).TakeOldShelvesAsync(_keeper.Now - Keeper.Lifetime);

        // Links were files before they were checked. None of them opens any more
        var files = (await app.Files.Private.ListAsync("figures")).Where(f => !f.IsShipped).ToList();

        foreach (var file in files)
        {
            await app.Files.Private.DeleteAsync(file.Path, permanently: true);
        }

        if (figures > 0 || links > 0 || shelves > 0 || files.Count > 0)
        {
            Log.Instance.Info($"Deleted {figures} figures, {links} links and {shelves} old shelves that nobody used for {Keeper.Lifetime.Days} days, and {files.Count} old files");
        }
    }
}
