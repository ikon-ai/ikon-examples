using Chess;

public partial class ChessApp
{
    // The duel this person is in, if any; kept per user so every tab of theirs shows it.
    private readonly UserReactive<string?> _duelId = new(null);
    private readonly ClientReactive<bool> _duelBusy = new(false);
    private readonly ConcurrentDictionary<string, string> _legalPacks = new();
    private readonly ClientReactive<int?> _myRating = new(null);
    private readonly ClientReactive<List<RatingRow>> _topPlayers = new([]);

    private const int StartRating = 1200;

    private static readonly TimeSpan PresenceEvery = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan PresenceAway = TimeSpan.FromMinutes(3);

    // One instance serves one person, so a plain field holds what its presence loop needs.
    private int _presenceRunning;

    private static IDuelCell Duel(string id) => Cells.Instance.Connect<IDuelCell>(new DuelCell.SessionIdentity(id));

    private static ILobbyCell Lobby() => Cells.Instance.Connect<ILobbyCell>(new LobbyCell.SessionIdentity());

    private string Me => app.SessionIdentity.UserId ?? "guest";

    // Tells the lobby that this person, who chose to be listed, has the app open, and keeps telling it while any of their tabs is.
    private async Task ShowPresenceAsync(string userId)
    {
        if (await TellLobbyAsync(userId) && Interlocked.Exchange(ref _presenceRunning, 1) == 0)
        {
            _ = Task.Run(() => KeepPresenceAsync(userId));
        }
    }

    private async Task ShowPresenceIfListedAsync()
    {
        if (app.SessionIdentity.UserId is not { } userId || !_player.Value.Listed)
        {
            return;
        }

        try
        {
            await ShowPresenceAsync(userId);
        }
        catch (Exception e)
        {
            // Presence is optional: the person is just missing from the online list until they open the app again
            Log.Instance.Warning($"The lobby could not be told that user {userId} is here: {e.GetType().Name}");
        }
    }

    /// <summary>Lists the person as online under the name that is saved now, or takes them off the list when they are not listed (any more).</summary>
    /// <returns>Whether they are listed.</returns>
    private async Task<bool> TellLobbyAsync(string userId)
    {
        if (await FindPlayerAsync(userId, seen: false) is { Listed: true } player)
        {
            await Lobby().HereAsync(userId, Names.Shown(userId, player.Name));

            // Read again: a deletion that came while the lobby was being told has already taken them off its list, and this put them back
            if (await FindPlayerAsync(userId, seen: false) is { Listed: true })
            {
                return true;
            }
        }

        await Lobby().GoneAsync(userId);
        return false;
    }

    private async Task KeepPresenceAsync(string userId)
    {
        using var timer = new PeriodicTimer(PresenceEvery);
        try
        {
            while (await timer.WaitForNextTickAsync())
            {
                if (app.GlobalState.GetClientSessionIds().Length == 0)
                {
                    await Lobby().GoneAsync(userId);
                    return;
                }

                // The saved row is read each time: the choice may have been turned off, or the person's data deleted, from elsewhere
                if (!await TellLobbyAsync(userId))
                {
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            // Presence is optional: the person is just missing from the online list until they open the app again
            Log.Instance.Warning($"Presence of user {userId} stopped: {ex.GetType().Name}");
        }
        finally
        {
            Interlocked.Exchange(ref _presenceRunning, 0);
        }
    }

    private async Task InvitePlayerAsync(OnlinePlayer player)
    {
        _duelBusy.Value = true;
        try
        {
            var name = MyName;
            var id = await OpenDuelAsync(name);
            await Lobby().InviteAsync(new DuelInvite(id, player.UserId, Me, name, DateTime.UtcNow));
        }
        finally
        {
            _duelBusy.Value = false;
        }
    }

    private async Task AcceptInviteAsync(DuelInvite invite)
    {
        await Lobby().DropInviteAsync(invite.DuelId);
        await OpenDuelLinkAsync(invite.DuelId);
    }

    private List<DuelInvite> InvitesForMe() =>
        Lobby().Invites.Value.Where(i => i.ToUser == Me && DateTime.UtcNow - i.At < TimeSpan.FromMinutes(10) && _duelId.Value != i.DuelId).ToList();

    // Shown on every page, so an invite is seen wherever the person is.
    private void RenderInvites(UIView view)
    {
        var invites = InvitesForMe();
        if (invites.Count == 0)
        {
            return;
        }

        var invite = invites[^1];
        view.Row([Layout.PageWidth, "pb-0"], content: view =>
        {
            view.Row(["default", "w-full items-center justify-between gap-4 rounded-2xl bg-foreground text-background px-5 py-3 flex-wrap"], content: view =>
            {
                view.Text(["text-lg font-black"], $"{invite.FromName} wants to play");
                view.Row(["default", "gap-2"], content: view =>
                {
                    view.Button([Button.SecondaryMd, "rounded-full border-0 bg-background text-foreground hover:bg-background/90"], text: "Play", path: "/play",
                        onClick: async () => await AcceptInviteAsync(invite));
                    view.Button([Button.GhostMd, "rounded-full text-background hover:bg-background/10 hover:text-background"], text: "Not now",
                        onClick: async () => await Lobby().DropInviteAsync(invite.DuelId));
                });
            });
        });
    }

    // Pairs with the person who has waited longest, or opens a game and waits for the next one.
    private async Task FindOpponentAsync()
    {
        _duelBusy.Value = true;
        try
        {
            var begun = DateTimeOffset.UtcNow;
            var name = MyName;
            var waiting = await Lobby().TakeAsync(Me);

            // A duel whose cell restarted is empty until restored; joined empty, the joiner would take its host's seat
            if (waiting is not null)
            {
                await RestoreDuelAsync(waiting.Id);
            }

            if (waiting is not null && await Duel(waiting.Id).JoinAsync(waiting.Id, Me, name) is null)
            {
                _duelId.Value = waiting.Id;
                await SaveDuelAsync(waiting.Id, begun);
                return;
            }

            var id = await OpenDuelAsync(name);
            await Lobby().AddAsync(new OpenDuel(id, Me, name, DateTime.UtcNow));
        }
        finally
        {
            _duelBusy.Value = false;
        }
    }

    private async Task InviteFriendAsync()
    {
        _duelBusy.Value = true;
        try
        {
            await OpenDuelAsync(MyName);
        }
        finally
        {
            _duelBusy.Value = false;
        }
    }

    private async Task<string> OpenDuelAsync(string name)
    {
        var begun = DateTimeOffset.UtcNow;
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
        await Duel(id).JoinAsync(id, Me, name);
        _duelId.Value = id;
        await SaveDuelAsync(id, begun);
        return id;
    }

    // Opened from an invite link: take the free seat, or come back to a game already joined.
    private async Task OpenDuelLinkAsync(string id)
    {
        var begun = DateTimeOffset.UtcNow;
        var duel = Duel(id);
        await RestoreDuelAsync(id);
        var refused = await duel.JoinAsync(id, Me, MyName);
        if (refused is not null)
        {
            Fail(refused);
            return;
        }

        await Lobby().RemoveAsync(id);
        _duelId.Value = id;
        await SaveDuelAsync(id, begun);
    }

    private async Task DuelMoveAsync(string id, string uci)
    {
        var begun = DateTimeOffset.UtcNow;
        var refused = await Duel(id).MoveAsync(Me, uci);
        if (refused is not null)
        {
            Fail(refused);
            return;
        }

        await SaveDuelAsync(id, begun);
        await RateDuelAsync(id);
    }

    private async Task LeaveDuelAsync(string id, bool resign)
    {
        if (resign)
        {
            var begun = DateTimeOffset.UtcNow;
            await Duel(id).ResignAsync(Me);
            await Lobby().RemoveAsync(id);
            await SaveDuelAsync(id, begun);
            await RateDuelAsync(id);
        }

        await Lobby().DropInviteAsync(id);
        _duelId.Value = null;
        await LoadRatingsAsync();
    }

    // Elo, once per finished duel: the row's rated flag makes the first player to finish it the only one who rates it.
    // The players are read from the locked row, not from the running duel, so a person who deleted their data gets no rating back.
    private async Task RateDuelAsync(string id)
    {
        if (await Duel(id).ReadAsync() is not { Status: "over" })
        {
            return;
        }

        int whiteNew, whiteChange, blackNew, blackChange;
        await using (var connection = await app.DatabaseAsync())
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            var claimed = await connection.ExecuteScalarAsync<string?>(
                "UPDATE duels SET rated = true WHERE id = @id AND NOT rated AND state->>'Status' = 'over' RETURNING state::text", new { id }, transaction);
            if (claimed is null || JsonSerializer.Deserialize<DuelState>(claimed) is not { White: { } whiteId, Black: { } blackId } state || !state.CountsForRatings())
            {
                await transaction.CommitAsync();
                return;
            }

            var rows = (await connection.QueryAsync<(string UserId, int Rating)>(
                "SELECT user_id, rating FROM ratings WHERE user_id = ANY(@ids)", new { ids = new[] { whiteId, blackId } }, transaction))
                .ToDictionary(r => r.UserId, r => r.Rating);
            var white = rows.GetValueOrDefault(whiteId, StartRating);
            var black = rows.GetValueOrDefault(blackId, StartRating);
            var whiteScore = state.Victor() switch { true => 1.0, false => 0.0, null => 0.5 };
            (whiteChange, blackChange) = Elo(white, black, whiteScore);
            whiteNew = white + whiteChange;
            blackNew = black + blackChange;
            const string upsert = """
                INSERT INTO ratings (user_id, rating, games, wins) VALUES (@user, @rating, 1, @win)
                ON CONFLICT (user_id) DO UPDATE SET rating = EXCLUDED.rating,
                    games = ratings.games + 1, wins = ratings.wins + EXCLUDED.wins, used_at = now()
                """;
            await connection.ExecuteAsync(upsert, new { user = whiteId, rating = whiteNew, win = whiteScore == 1.0 ? 1 : 0 }, transaction);
            await connection.ExecuteAsync(upsert, new { user = blackId, rating = blackNew, win = whiteScore == 0.0 ? 1 : 0 }, transaction);
            await transaction.CommitAsync();
        }

        await Duel(id).SetRatingsAsync(whiteNew, whiteChange, blackNew, blackChange);
        await LoadRatingsAsync();
    }

    // The standard Elo change with K = 32, for white's score of 1, 0.5 or 0; black's change is the opposite.
    public static (int White, int Black) Elo(int white, int black, double whiteScore)
    {
        var expected = 1.0 / (1.0 + Math.Pow(10, (black - white) / 400.0));
        var change = (int)Math.Round(32 * (whiteScore - expected));
        return (change, -change);
    }

    private async Task LoadRatingsAsync()
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        _myRating.Value = await connection.ExecuteScalarAsync<int?>("UPDATE ratings SET used_at = now() WHERE user_id = @me RETURNING rating", new { me = Me }) ?? StartRating;

        // Only people who chose to be listed, under their game names
        _topPlayers.Value = (await connection.QueryAsync<(string UserId, string Name, int Rating, int Games)>("""
            SELECT r.user_id, p.name, r.rating, r.games FROM ratings r JOIN players p ON p.user_id = r.user_id
            WHERE p.listed ORDER BY r.rating DESC, r.games DESC LIMIT 5
            """)).Select(r => new RatingRow(Names.Shown(r.UserId, r.Name), r.Rating, r.Games)).ToList();
    }

    private async Task CreateDuelTableAsync()
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS duels (
                id text PRIMARY KEY,
                state jsonb NOT NULL,
                updated_at timestamptz NOT NULL DEFAULT now())
            """);
        await connection.ExecuteAsync("ALTER TABLE duels ADD COLUMN IF NOT EXISTS rated boolean NOT NULL DEFAULT false");
        await connection.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS ratings (
                user_id text PRIMARY KEY,
                rating integer NOT NULL,
                games integer NOT NULL DEFAULT 0,
                wins integer NOT NULL DEFAULT 0)
            """);
    }

    // The cell is the live copy; this row lets a restarted cell continue the same game.
    /// <param name="begun">When the person did what is being saved. A player who deleted their data since then, in whichever instance, is not saved with it.</param>
    private async Task SaveDuelAsync(string id, DateTimeOffset begun)
    {
        var state = await Duel(id).ReadAsync();
        if (!state.Started)
        {
            return;
        }

        var gone = new List<string>();

        await using (var connection = await app.DatabaseAsync())
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            var players = new[] { state.White, state.Black }.OfType<string>().ToList();
            await LockPeopleAsync(connection, transaction, players);
            var marks = (await connection.QueryAsync<string>("SELECT who FROM forgotten WHERE who = ANY(@whos) AND at >= @begun",
                new { whos = players.Select(Keeping.Who).ToArray(), begun }, transaction)).ToHashSet();
            gone.AddRange(players.Where(p => marks.Contains(Keeping.Who(p))));

            // Their deletion found no row to take them out of, or an older one, so they are taken out here as it would have
            state = gone.Aggregate(state, (s, userId) => s.Without(userId));
            var json = JsonSerializer.Serialize(state);
            var isNew = (state.White ?? state.Black) is not null && await connection.ExecuteScalarAsync<string?>(
                "INSERT INTO duels (id, state, updated_at) VALUES (@id, @json::jsonb, now()) ON CONFLICT (id) DO NOTHING RETURNING id", new { id, json }, transaction) is not null;

            if (!isNew)
            {
                var saved = await connection.QuerySingleOrDefaultAsync<string>("SELECT state::text FROM duels WHERE id = @id FOR UPDATE", new { id }, transaction);

                if (saved is not null && (JsonSerializer.Deserialize<DuelState>(saved) is not { } before || state.MayReplace(before)))
                {
                    await connection.ExecuteAsync("UPDATE duels SET state = @json::jsonb, updated_at = now() WHERE id = @id", new { id, json }, transaction);
                }
            }

            await transaction.CommitAsync();
        }

        foreach (var userId in gone)
        {
            await Duel(id).ForgetAsync(userId);
        }
    }

    /// <summary>One person's saves and their deletion take turns in the database, whichever instances they come from: a save either ends before the deletion, which then finds its row, or begins after it and finds its mark.</summary>
    private static async Task LockPeopleAsync(DbConnection connection, DbTransaction transaction, IEnumerable<string> userIds)
    {
        // Always in the same order, so that two saves of one duel never wait for each other
        foreach (var who in userIds.Select(Keeping.Who).Distinct().Order(StringComparer.Ordinal))
        {
            await connection.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@who, 0))", new { who }, transaction);
        }
    }

    private async Task RestoreDuelAsync(string id)
    {
        string? json;
        await using (var connection = await app.DatabaseAsync())
        {
            await connection.OpenAsync();
            json = await connection.QuerySingleOrDefaultAsync<string>("SELECT state::text FROM duels WHERE id = @id", new { id });
        }

        if (json is not null && JsonSerializer.Deserialize<DuelState>(json) is { } saved)
        {
            await Duel(id).RestoreAsync(saved);
        }
    }

    private string LegalPackJson(string fen) => _legalPacks.GetOrAdd(fen, f => ChessBoardExtensions.ToJson(Coach.LegalOnly(f)));

    private void RenderDuelEntry(UIView view)
    {
        var waiting = Lobby().Open.Value.Count(d => d.HostUser != Me);
        view.Column(["default", "items-center gap-8 w-full"], content: view =>
        {
            view.Column(["default", "items-center gap-0"], content: view =>
            {
                view.Text(["text-7xl md:text-8xl font-black tracking-tighter leading-none tabular-nums text-foreground"], (_myRating.Value ?? StartRating).ToString());
                view.Text([Text.Body, "text-muted-foreground"], "rating");
            });

            view.Row(["default", "justify-center items-center gap-2 flex-wrap"], content: view =>
            {
                view.Text([Text.Body, "text-muted-foreground"], $"You play as {MyName}{(_player.Value.Listed ? ", shown to others" : "")}");
                view.Button([Button.GhostSm, "rounded-full"], text: "Change", ariaLabel: "Change your game name or who sees you", onClick: OpenAboutAsync);
            });

            view.Row(["default", "justify-center gap-3 flex-wrap"], content: view =>
            {
                view.Button([Button.PrimaryLg, "rounded-full px-8"], text: waiting > 0 ? $"Play someone ({waiting} waiting)" : "Play someone",
                    disabled: _duelBusy.Value, disabledReason: "Finding a game",
                    onClick: async () => await FindOpponentAsync());
                view.Button([Button.SecondaryLg, "rounded-full border-0"], text: "Invite a friend",
                    disabled: _duelBusy.Value, disabledReason: "Finding a game",
                    onClick: async () => await InviteFriendAsync());
            });

            var online = Lobby().Online.Value
                .Where(p => p.UserId != Me && DateTime.UtcNow - p.Seen < PresenceAway)
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            if (online.Count > 0)
            {
                view.Column(["default", "items-center gap-1 w-full max-w-md"], content: view =>
                {
                    view.Text([Text.Overline, "text-muted-foreground pb-1"], $"Online now ({online.Count})");
                    foreach (var player in online.Take(50))
                    {
                        view.Row(["default", "gap-4 items-center justify-between w-full"], key: $"online-{Names.Tag(player.UserId)}", content: view =>
                        {
                            view.Text(["text-xl font-bold text-foreground truncate min-w-0"], player.Name);
                            view.Button([Button.SecondaryMd, "rounded-full border-0 shrink-0"], text: "Invite", ariaLabel: $"Invite {player.Name}",
                                disabled: _duelBusy.Value, disabledReason: "Finding a game",
                                onClick: async () => await InvitePlayerAsync(player));
                        });
                    }
                });
            }

            if (_topPlayers.Value.Count > 0)
            {
                view.Column(["default", "items-center gap-1 w-full max-w-md"], content: view =>
                {
                    view.Text([Text.Overline, "text-muted-foreground pb-1"], "Top players");
                    foreach (var row in _topPlayers.Value)
                    {
                        view.Row(["default", "gap-6 items-baseline justify-between w-full"], content: view =>
                        {
                            view.Text([Text.Body, "text-foreground truncate min-w-0"], row.Name);
                            view.Text(["text-xl font-black tabular-nums text-foreground"], row.Rating.ToString());
                        });
                    }
                });
            }
        });
    }

    private void RenderDuel(UIView view, string id)
    {
        var profile = _profile.Value;
        var reactive = Duel(id).State;
        if (reactive is MirrorReactive<DuelState> { Status: not MirrorStatus.Live } mirror)
        {
            view.Column([Layout.Page, GamePage, "items-center gap-4"], content: view =>
            {
                view.Text(["text-2xl font-black text-foreground"], mirror.Status == MirrorStatus.Failed ? "Can't connect to the duel. Try again later." : "Joining the duel");
                if (mirror.Status == MirrorStatus.Failed)
                {
                    view.Button([Button.SecondaryMd, "rounded-full border-0"], text: "Back", onClick: async () => _duelId.Value = null);
                }
            });
            return;
        }

        var s = reactive.Value;
        var iAmWhite = s.White == Me;
        var iAmIn = iAmWhite || s.Black == Me;
        var myTurn = s.Status == "playing" && s.WhiteToMove == iAmWhite && iAmIn;
        var opponent = iAmWhite ? s.BlackName : s.WhiteName;

        view.Column([Layout.Page, GamePage, "items-center gap-4"], content: view =>
        {
            view.Column(["default", BoardColumn, "gap-4"], content: view =>
            {
                view.Row(["default", BesideBoard, "items-end justify-between gap-x-6 gap-y-1 flex-wrap"], content: view =>
                {
                    view.Column(["default", "gap-0 min-w-0"], content: view =>
                    {
                        view.Text([Text.Overline, "text-muted-foreground"], "Duel");
                        view.Text(["text-3xl md:text-4xl font-black tracking-tight text-foreground"],
                            s.Status == "waiting" ? "Waiting" : string.IsNullOrEmpty(opponent) ? "Opponent" : opponent);
                    });

                    if (s.Status == "playing")
                    {
                        view.Text(["text-2xl md:text-3xl font-black tracking-tight pb-0.5", myTurn ? "text-foreground" : "text-muted-foreground animate-pulse"],
                            myTurn ? "Your move" : "Their move");
                    }
                    else if (s.Status == "over")
                    {
                        // The result takes the place of the status, so the finished duel still fits on the screen.
                        view.Column(["default", "gap-0 items-end text-right min-w-0"], content: view =>
                        {
                            var whiteWon = s.Victor();
                            var won = iAmIn && whiteWon == iAmWhite;
                            var lost = whiteWon is not null && !won;
                            view.Text(["text-2xl md:text-3xl font-black tracking-tight text-foreground"],
                                s.Result == "Cancelled" ? "Cancelled" : won ? $"{s.Result}. You win" : lost ? $"{s.Result}. They win" : s.Result ?? "Game over");
                            var change = iAmWhite ? s.WhiteChange : s.BlackChange;
                            var rating = iAmWhite ? s.WhiteRating : s.BlackRating;
                            if (rating > 0)
                            {
                                view.Text(["text-sm font-bold tabular-nums", change > 0 ? "text-emerald-400" : change < 0 ? "text-rose-400" : "text-muted-foreground"],
                                    $"Rating {rating} ({(change >= 0 ? "+" : "")}{change})");
                            }
                        });
                    }
                });

                if (s.Status == "waiting")
                {
                    view.Box(["default", BesideBoard], content: view => view.CopyField(app.JoinUrl(new { duel = id }), label: "Invite link"));
                }

                view.ChessBoard(
                    s.Fen,
                    $"Duel. {(myTurn ? "Your move." : "Their move.")}",
                    whiteAtBottom: iAmWhite || !iAmIn,
                    interactive: myTurn,
                    help: "off",
                    theme: BoardTheme(profile.Theme),
                    lines: profile.Lines,
                    glow: profile.Lights,
                    packJson: LegalPackJson(s.Fen),
                    lastMove: s.LastMove,
                    centred: true,
                    onMove: async uci => await DuelMoveAsync(id, uci),
                    key: $"duel-{id}");

                view.Row(["default", BesideBoard, "gap-2 flex-wrap items-center"], content: view =>
                {
                    StyleMenu(view);
                    view.Box(["flex-1"]);
                    if (s.Status == "over" || !iAmIn)
                    {
                        view.Button([Button.PrimaryMd, "rounded-full px-6"], text: "Play again", onClick: async () =>
                        {
                            _duelId.Value = null;
                            await FindOpponentAsync();
                        });
                        view.Button([Button.SecondaryMd, "rounded-full border-0"], text: "Leave", onClick: async () => await LeaveDuelAsync(id, resign: false));
                    }
                    else
                    {
                        view.Button([Button.SecondaryMd, "rounded-full border-0"], text: s.Status == "waiting" ? "Cancel" : "Resign",
                            onClick: async () => await LeaveDuelAsync(id, resign: true));
                    }
                });
            });
        });
    }
}

public sealed record RatingRow(string Name, int Rating, int Games);
