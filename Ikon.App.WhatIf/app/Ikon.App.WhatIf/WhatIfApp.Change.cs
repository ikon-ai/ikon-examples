/// <summary>Changes the business, runs its season again and counts many seasons in the background.</summary>
public partial class WhatIfApp
{
    /// <summary>How long a slider must rest before many seasons are counted.</summary>
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(4);

    private CancellationTokenSource _counting = new();
    private int _version;

    /// <summary>The version that <see cref="_outlook"/> was counted for.</summary>
    private int _counted;

    /// <summary>What is on the page with its many seasons, or null while they are still being counted.</summary>
    private (Season Season, WhatIf? WhatIf, Outlook Outlook)? Counted
    {
        get
        {
            lock (_gate)
            {
                return _counted == _version && _season.Value is { } season && _outlook.Value is { } outlook ? (season, Board.WhatIf, outlook) : null;
            }
        }
    }

    /// <summary>Changes the board as a step that can be undone.</summary>
    private void Do(string what, Func<Board, Board> change, bool isSameStep = false, bool isNewDay = false)
    {
        lock (_gate)
        {
            _offer.Value = null;
            _history.Value = _history.Value.Add(change(Board), what, isSameStep);
            Touched();
            Show(isNewDay);
        }
    }

    private async Task GoAsync(Func<History, History> where)
    {
        lock (_gate)
        {
            _offer.Value = null;
            _history.Value = where(_history.Value);
        }

        Show(isNewDay: false);
        TellPlainly("");
        await KeepAsync();
    }

    /// <summary>The first change makes the room belong to whoever makes it.</summary>
    private void Touched()
    {
        if (_authors.Value.Count == 0)
        {
            _authors.Value = [new Author(Me, DateTimeOffset.UtcNow)];
        }
    }

    /// <summary>Runs the season for the board as it is, and shows it.</summary>
    private void Show(bool isNewDay)
    {
        lock (_gate)
        {
            var board = Board;
            var then = board.Then;
            var now = Simulator.Run(board.Business, board.Business.Seed);
            var other = then == null ? null : Simulator.Run(then, then.Seed);

            if (_season.Value is { } shown && !shown.Now.IsSameAs(board.Business))
            {
                // Neither the range of another business nor a hand on its slider belongs to this one
                _outlook.Value = null;
                _held.Value = null;
            }

            _season.Value = new Season(board.Business, now, then, other);

            if (isNewDay || _day.Value >= now.Days.Count)
            {
                _day.Value = Ideas.DayToWatch(now, other);
                RestartDay();
            }

            _version++;
        }

        SendDaysAsync().ObserveInBackground();
        CountSoon();
    }

    private void CountSoon()
    {
        CancellationTokenSource mine;
        Board board;
        int version;

        lock (_gate)
        {
            _counting.Cancel();
            _counting = mine = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            (board, version) = (Board, _version);
        }

        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Rest, mine.Token);
                var outlook = Outlook.Of(board.Business, board.WhatIf, LongestCount, mine.Token, first => Take(first, isLast: false));
                Take(outlook, isLast: true);
            }
            catch (OperationCanceledException)
            {
                // Another change came, and that one counts for itself
            }
        }).ObserveInBackground();

        void Take(Outlook outlook, bool isLast)
        {
            lock (_gate)
            {
                if (version != _version)
                {
                    return;
                }

                _outlook.Value = outlook;
                _counted = isLast ? version : _counted;
            }
        }
    }

    /// <summary>The slider under the picture: a what-if with only one thing in it, or one more thing in the what-if that is there.</summary>
    /// <param name="on">The business whose slider it was. Another one may have come in the meantime.</param>
    private void Turn(Business on, Dial dial, double value)
    {
        if (!Board.Business.IsSameAs(on))
        {
            return;
        }

        var isSame = Hold(dial);
        Do(Words.ShortName(dial, Board.Business), board =>
        {
            var change = (board.WhatIf ?? new WhatIf([])).Turn(dial, value);

            // Back where it was there is nothing to compare
            return board with { WhatIf = change.Changes.Count == 1 && change.Apply(board.Business)[dial] == board.Business[dial] ? null : change };
        }, isSame);
        TellPlainly("");
    }

    /// <summary>A card: what is known about the business itself.</summary>
    /// <param name="on">As for <see cref="Turn"/>.</param>
    private void Correct(Business on, Dial dial, double value)
    {
        if (!Board.Business.IsSameAs(on))
        {
            return;
        }

        var isSame = Hold(dial);
        Do(Words.ShortName(dial, Board.Business), board =>
        {
            var business = board.Business;
            var kept = Dials.Allowed(dial, business.Mode, value) ?? business[dial];
            business = business.With(dial, business.Dials[dial].Choose(kept));
            business = business[Dial.Owners] > business[Dial.Staff] ? business.With(Dial.Owners, business.Dials[Dial.Owners].Choose(business[Dial.Staff])) : business;
            return board with { Business = business };
        }, isSame);
        TellPlainly("");
    }

    /// <returns>Whether the same person still holds the same slider.</returns>
    private bool Hold(Dial dial)
    {
        (_held.Value, var isSame) = Held.Move(_held.Value, dial, ReactiveScope.ClientId, DateTimeOffset.UtcNow, Board.Business, Heaviest);
        return isSame;
    }

    /// <summary>The two assumptions that matter most.</summary>
    private IReadOnlyList<Dial> Heaviest => _held.Value?.Heavy ?? [.. (_outlook.Value?.Weights ?? []).Take(2).Select(w => w.Dial)];

    private void Release(int person)
    {
        if (_held.Value?.Person == person)
        {
            _held.Value = null;
        }
    }

    /// <summary>For somebody who left. What they were just moving was not written yet.</summary>
    private async Task LeaveAsync(int client)
    {
        _hands.Leave(client);
        var isHolding = _held.Value?.Person == client;
        Release(client);
        await HideHandAsync(client);

        if (isHolding)
        {
            await KeepAsync();
        }
    }

    private async Task LetGoAsync()
    {
        Release(ReactiveScope.ClientId);

        if (Board.WhatIf == null)
        {
            await KeepAndListAsync();
            return;
        }

        await KeepAsync();
    }

    /// <summary>A button's question, which needs no AI.</summary>
    private async Task TryAsync(Business on, Idea idea)
    {
        if (!Board.Business.IsSameAs(on))
        {
            return;
        }

        Do(idea.Text, board => board with { WhatIf = new WhatIf([idea.Change]) }, isNewDay: true);
        TellPlainly("");
        await KeepAsync();
    }

    private async Task KeepChangeAsync()
    {
        Do("Keep the change", board => board.Keep());
        TellPlainly("");
        await KeepAndListAsync();
    }

    private async Task DropChangeAsync()
    {
        Do("Drop the change", board => board with { WhatIf = null });
        TellPlainly("");
        await KeepAsync();
    }

    private async Task TakeAwayAsync(Twist twist)
    {
        Do("Remove a change", board => board with { Business = board.Business with { Twists = [.. board.Business.Twists.Where(t => t != twist)] } });
        TellPlainly("");
        await KeepAsync();
    }

    private async Task SaveVersionAsync()
    {
        if (Counted is not var (season, whatIf, outlook))
        {
            throw new UserException("The results are still being worked out. Try again in a moment.");
        }

        var spread = outlook.Then ?? outlook.Now;
        var name = whatIf?.Say(season.Now) ?? $"{season.Now.Name}, {Words.Of(Dial.Price, season.Now)}, {Words.Of(Dial.Staff, season.Now)} working";
        Do("Save a version", board => board.Save(new Saved(NewId(), name, season.Then ?? season.Now, spread.Low, spread.Middle, spread.High, spread.Losing, spread.Seasons)));
        _isComparing.Value = true;
        await KeepAndListAsync();
    }

    private async Task OpenVersionAsync(Saved version)
    {
        Do("Open a version", board => board with { Business = version.Business, WhatIf = null }, isNewDay: true);
        _isComparing.Value = false;
        TellPlainly("");
        await KeepAsync();
    }

    private async Task ForgetVersionAsync(Saved version)
    {
        Do("Delete a version", board => board with { Versions = [.. board.Versions.Where(v => v.Id != version.Id)] });
        await KeepAsync();
    }

    private async Task OpenExampleAsync(Business example)
    {
        Do(example.Name, board => board with { Business = example, WhatIf = null }, isNewDay: true);
        TellPlainly("");
        await KeepAsync();
    }

    private void TellPlainly(string cannot)
    {
        if (_season.Value is { } season)
        {
            _told.Value = new Told(Telling.Plain(season.Now, season.NowResult, season.ThenResult), cannot);
        }
    }
}
