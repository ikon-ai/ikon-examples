using Npgsql;

// What is kept about people, besides the lessons, settings and unfinished game, which the platform keeps as values of each person:
//   players     the name a person chose for the game and whether they chose to be listed. Whose: that person's.
//   ratings     a person's rating after duels. Whose: that person's.
//   used        how many name checks, which cost money, a person has asked for today. Whose: that person's.
//   duels       a game between two people (DuelPage.cs). Whose: both players'; one who leaves is taken out of it.
//   challenges  a position somebody made a link to (Challenges.cs). Whose: the author's.
//   forgotten   when somebody deleted their data, for a day, so that no instance saves afterwards what began before. It holds a hash of the
//               user id and a time. It is not declared as personal data, because deleting the account is exactly when the mark is needed.
public sealed record Player(string Name, bool Listed);

/// <summary>What people are called, who is listed, and how somebody is forgotten.</summary>
public partial class ChessApp
{
    // The person's own row; an empty name means the nickname
    private readonly UserReactive<Player> _player = new(new Player("", false));
    private readonly ClientReactive<bool> _aboutOpen = new(false);
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string?> _aboutNote = new(null);
    private readonly ClientReactive<bool> _aboutBusy = new(false);
    private readonly ClientReactive<bool> _confirmDelete = new(false);

    // Where the platform keeps the values of each person when it keeps them in the database, and the folder when it keeps them as files
    private const string StateTable = "ikon_reactive_storage";
    private const string StateFolder = "reactive-storage/";

    private static readonly TimeSpan LongestNameCheck = TimeSpan.FromSeconds(8);

    private string MyName => Names.Shown(Me, _player.Value.Name);

    private string RequireUser() => app.SessionIdentity.UserId ?? throw new UserException("Open the app again to do this.");

    private async Task CreatePeopleTablesAsync()
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();

        // One transaction: a first start that fails halfway starts again as a first start, and takes the old names out then
        await using var transaction = await connection.BeginTransactionAsync();
        var isFirstStart = await connection.ExecuteScalarAsync<string?>("SELECT to_regclass('players')::text", transaction: transaction) is null;
        await connection.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS players (
                user_id text PRIMARY KEY,
                name text NOT NULL DEFAULT '',
                listed boolean NOT NULL DEFAULT false,
                seen_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            ALTER TABLE ratings DROP COLUMN IF EXISTS name;
            ALTER TABLE ratings ADD COLUMN IF NOT EXISTS used_at timestamptz NOT NULL DEFAULT now();
            ALTER TABLE challenges DROP COLUMN IF EXISTS author;
            ALTER TABLE challenges ADD COLUMN IF NOT EXISTS used_at timestamptz NOT NULL DEFAULT now();
            CREATE TABLE IF NOT EXISTS forgotten (who text PRIMARY KEY, at timestamptz NOT NULL);
            """, transaction: transaction);

        if (isFirstStart)
        {
            // Duels from before people chose game names hold account names that nobody checked or agreed to show
            await connection.ExecuteAsync("""UPDATE duels SET state = state || '{"WhiteName": "", "BlackName": ""}'""", transaction: transaction);
        }

        await transaction.CommitAsync();
    }

    private async Task<Player?> FindPlayerAsync(string userId, bool seen)
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return await connection.QueryFirstOrDefaultAsync<Player>(seen
            ? "UPDATE players SET seen_at = now() WHERE user_id = @userId RETURNING name AS Name, listed AS Listed"
            : "SELECT name AS Name, listed AS Listed FROM players WHERE user_id = @userId", new { userId });
    }

    /// <summary>Saves the name, the listed choice or both. A value that is null stays as it was.</summary>
    /// <param name="begun">When the person asked for it.</param>
    /// <param name="name">Only one that has passed the check, or empty for the nickname.</param>
    /// <returns>False, with nothing saved, when the person deleted their data at or after <paramref name="begun"/>, in whichever instance.</returns>
    private async Task<bool> SavePlayerAsync(string userId, DateTimeOffset begun, string? name = null, bool? listed = null)
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await LockPeopleAsync(connection, transaction, [userId]);
        var saved = await connection.ExecuteAsync("""
            INSERT INTO players (user_id, name, listed)
            SELECT @userId, COALESCE(@name::text, ''), COALESCE(@listed::boolean, false)
            WHERE NOT EXISTS (SELECT 1 FROM forgotten WHERE who = @who AND at >= @begun)
            ON CONFLICT (user_id) DO UPDATE SET name = COALESCE(@name::text, players.name), listed = COALESCE(@listed::boolean, players.listed), seen_at = now()
            """, new { userId, name, listed, begun, who = Keeping.Who(userId) }, transaction);
        await transaction.CommitAsync();
        return saved > 0;
    }

    /// <summary>Counts one more name check for the person today, and says why they don't get it when the day is used up.</summary>
    private async Task<string?> WhyNotNameCheckAsync(string userId)
    {
        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        var used = await connection.QueryFirstAsync<int>("""
            INSERT INTO used (user_id, day, what, used) VALUES (@userId, @day, 'name', 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow) });
        return Allowance.WhyNot(used);
    }

    private async Task LoadPlayerAsync()
    {
        if (app.SessionIdentity.UserId is not { } userId)
        {
            return;
        }

        _player.Value = await FindPlayerAsync(userId, seen: true) ?? new Player("", false);
    }

    /// <summary>Takes over the typed name once it has been checked. An empty field brings the nickname back.</summary>
    private async Task RenameAsync()
    {
        var userId = RequireUser();
        var begun = DateTimeOffset.UtcNow;
        var isEmpty = _nameDraft.Value.Trim().Length == 0;
        var name = isEmpty ? "" : Names.Clean(_nameDraft.Value) ?? throw new UserException("Write a name with letters in it.");

        if (name == _player.Value.Name)
        {
            _aboutNote.Value = null;
            return;
        }

        if (!isEmpty)
        {
            if (await WhyNotNameCheckAsync(userId) is { } reason)
            {
                throw new UserException(reason);
            }

            var fit = IsForEverybodyAsync(name);
            var fine = IsFineNameAsync(name);
            await Task.WhenAll(fit, fine);

            if (!await fit || !await fine)
            {
                throw new UserException("That name can't be used here. Try another.");
            }
        }

        // False when they deleted their data while the name was being checked: then nothing of it is kept
        if (!await SavePlayerAsync(userId, begun, name: name))
        {
            return;
        }

        var player = _player.Value with { Name = name };
        _player.Value = player;
        _nameDraft.Value = "";
        _aboutNote.Value = isEmpty ? $"You play as {MyName} again." : $"You play as {name} now.";

        if (player.Listed)
        {
            await TellLobbyAsync(userId);
        }
    }

    /// <summary>Turns on or off whether the person is listed as online, where others can invite them, and among the top players. It is off until they turn it on.</summary>
    private async Task ListMeAsync(bool listed)
    {
        var userId = RequireUser();

        if (!await SavePlayerAsync(userId, DateTimeOffset.UtcNow, listed: listed))
        {
            return;
        }

        _player.Value = _player.Value with { Listed = listed };

        if (listed)
        {
            await ShowPresenceAsync(userId);
        }
        else
        {
            await Lobby().GoneAsync(userId);
        }

        await LoadRatingsAsync();
    }

    /// <summary>Whether a name can be shown to strangers. A bare name says too little to the moderation model, so a language model reads it too.</summary>
    /// <exception cref="UserException">The check could not run. A name nobody could check is not used.</exception>
    private async Task<bool> IsFineNameAsync(string name)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            limit.CancelAfter(LongestNameCheck);
            var judged = await Emerge.Run<NameDraft>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = NameDraft.Guide;
                pass.Command = $"The name: {JsonSerializer.Serialize(name)}";
                pass.ReasoningEffort = ReasoningEffort.Minimal;
            }, limit.Token).AsTask();
            return judged.IsFine;
        }
        catch (Exception e)
        {
            // The message of a model's failure may quote the name
            Log.Instance.Warning($"Checking a name for user {Me} failed: {e.GetType().Name}");
            throw new UserException("The name couldn't be checked just now, so it isn't used. Try again later.");
        }
    }

    /// <exception cref="UserException">The check failed twice. A name nobody could check is not used.</exception>
    private async Task<bool> IsForEverybodyAsync(string text)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(TimeSpan.FromSeconds(5));
                return Names.IsForEverybody(result.Details.Select(d => (d.OriginalCategory, d.Score))) ?? throw new InvalidOperationException("The answer had no kinds or a kind without a score");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check a name for user {Me} failed: {e.GetType().Name}");

                if (attempt == 2)
                {
                    throw new UserException("The name couldn't be checked just now, so it isn't used. Try again later.");
                }
            }
        }
    }

    /// <summary>Runs when the person presses "Delete my data". Deletes what the app keeps about them, and takes them out of their duels.</summary>
    private async Task ForgetMeAsync()
    {
        var userId = RequireUser();
        await ForgetAsync(userId);

        // app.EraseUserStateAsync is not used here, because it would also delete today's count of name checks, and the person could start the day's limit again.
        // Writing empty values over the saved ones deletes the lessons, the settings and the saved game.
        _player.Value = new Player("", false);
        _duelId.Value = null;
        _freeGame.Value = null;
        _lessonGame.Value = null;
        _savedGame.Value = null;
        _profile.Value = new Profile();
        _challenge.Value = null;
        _shareLink.Value = null;
        _nameDraft.Value = "";
        _confirmDelete.Value = false;
        _aboutNote.Value = "Your data is deleted.";
        await ApplyThemeAsync(_profile.Value.Theme);
        await LoadRatingsAsync();
        Bump();
    }

    /// <summary>The platform deletes the declared rows of a deleted account. This also takes the person out of duels, running ones too.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args)
    {
        await ForgetAsync(args.UserId);

        await using var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        await connection.ExecuteAsync("DELETE FROM used WHERE user_id = @userId", new { userId = args.UserId });
    }

    private async Task ForgetAsync(string userId)
    {
        var running = new List<string>();

        await using (var connection = await app.DatabaseAsync())
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await LockPeopleAsync(connection, transaction, [userId]);

            // A name or a duel that any instance began to save before now is not saved after this
            await connection.ExecuteAsync("INSERT INTO forgotten (who, at) VALUES (@who, @at) ON CONFLICT (who) DO UPDATE SET at = greatest(forgotten.at, excluded.at)",
                new { who = Keeping.Who(userId), at = DateTimeOffset.UtcNow }, transaction);

            // The rows are locked. A rating that is being worked out for one of these duels is therefore either saved already, and deleted below, or worked out after the person is gone from the duel
            var duels = await connection.QueryAsync<(string Id, string State, bool Recent)>("""
                SELECT id, state::text, updated_at > now() - interval '2 days' FROM duels
                WHERE @userId IN (state->>'White', state->>'Black') FOR UPDATE
                """, new { userId }, transaction);

            foreach (var (id, json, recent) in duels)
            {
                if (JsonSerializer.Deserialize<DuelState>(json) is not { } state)
                {
                    continue;
                }

                if (recent || state.Status != "over")
                {
                    running.Add(id);
                }

                await connection.ExecuteAsync("UPDATE duels SET state = @state::jsonb WHERE id = @id",
                    new { id, state = JsonSerializer.Serialize(state.Without(userId)) }, transaction);
            }

            // Today's count in "used" stays: without it the person could start the day's limit again. The clean-up deletes it two days later.
            await connection.ExecuteAsync("""
                DELETE FROM challenges WHERE author_id = @userId;
                DELETE FROM ratings WHERE user_id = @userId;
                DELETE FROM players WHERE user_id = @userId;
                """, new { userId }, transaction);
            await transaction.CommitAsync();
        }

        try
        {
            await Lobby().ForgetAsync(userId);

            foreach (var id in running)
            {
                await Duel(id).ForgetAsync(userId);
            }
        }
        catch (Exception e)
        {
            // The person is already gone from the rows, and those are final. A running duel that did not get the message can't save or rate the person again. It only shows their game name until it closes
            Log.Instance.Warning($"A running duel or the lobby could not be told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    /// <summary>Deletes what nobody has used for 90 days: the rows, and the lessons, settings and unfinished games of people who have not come.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var since = DateTimeOffset.UtcNow - Keeping.Lifetime;
        int count;

        await using (var connection = await app.DatabaseAsync())
        {
            await connection.OpenAsync();
            count = await connection.ExecuteAsync("""
                DELETE FROM used WHERE day < current_date - 1;
                DELETE FROM players WHERE seen_at < @since;
                DELETE FROM ratings WHERE used_at < @since;
                DELETE FROM duels WHERE updated_at < @since;
                DELETE FROM challenges WHERE used_at < @since;
                DELETE FROM forgotten WHERE at < @marksSince;
                """, new { since, marksSince = DateTimeOffset.UtcNow - Keeping.MarkLifetime });

            try
            {
                // The app keeps nothing else for one person there. A visit writes the day into the profile, so a person whose newest row is old has not come
                count += await connection.ExecuteAsync($"""
                    DELETE FROM {StateTable} old WHERE old.scope_key LIKE '%:user:%'
                    AND NOT EXISTS (SELECT 1 FROM {StateTable} newer WHERE newer.scope_key = old.scope_key AND newer.updated_at >= @since)
                    """, new { since });
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // The platform keeps these values as files, which are deleted below
            }
        }

        var files = await ForgetUnusedStateFilesAsync(since);

        if (count > 0 || files > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows and {files} files that nobody has used for {Keeping.Lifetime.Days} days");
        }
    }

    /// <summary>Deletes the lessons, settings and unfinished games that the platform keeps as files, of the people who have not come since <paramref name="since"/>.</summary>
    /// <returns>How many files.</returns>
    private static async Task<int> ForgetUnusedStateFilesAsync(DateTimeOffset since)
    {
        // The platform files every person's values of an app under one owner, which it names after the app's class, in a folder for each person
        var owner = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(typeof(ChessApp).FullName ?? nameof(ChessApp))))[..16];
        var files = new Dictionary<string, AssetListingEntry>();

        await foreach (var file in Asset.Instance.EnumerateAsync(new AssetQuery(AssetClass.CloudFilePrivate) { UserId = owner, FolderPrefix = StateFolder }))
        {
            files[file.AssetUri.Path] = file;
        }

        var unused = Keeping.Unused(files.Select(f => (f.Key, f.Value.Metadata.LastModified)), since);

        foreach (var path in unused)
        {
            await Asset.Instance.DeleteAsync(files[path].AssetUri, permanently: true);
        }

        return unused.Count;
    }

    private async Task OpenAboutAsync()
    {
        _nameDraft.Value = "";
        _aboutNote.Value = null;
        _confirmDelete.Value = false;
        _aboutOpen.Value = true;
    }

    // Runs one of the dialog's actions. When the action is refused, the reason is shown in the dialog, where the person is looking.
    private async Task InAboutAsync(Func<Task> action)
    {
        _aboutBusy.Value = true;
        _aboutNote.Value = null;
        try
        {
            await action();
        }
        catch (UserException e)
        {
            _aboutNote.Value = e.Message;
        }
        finally
        {
            _aboutBusy.Value = false;
        }
    }

    private void RenderAbout(UIView view)
    {
        var player = _player.Value;
        view.Dialog(
            open: _aboutOpen.Value,
            onOpenChange: async open => _aboutOpen.Value = open,
            title: "You and your data",
            description: "The chess runs in the app, without AI. Others see you only under your game name, never your account name.",
            content: view =>
            {
                view.Column(["default", "gap-6"], content: view =>
                {
                    view.Column(["default", "gap-2"], content: view =>
                    {
                        view.Text([Text.Overline, "text-muted-foreground"], "Game name");
                        view.Text(["text-2xl font-black text-foreground"], MyName);
                        view.Row(["default", "gap-2 items-end flex-wrap"], content: view =>
                        {
                            view.TextField(["default", "flex-1 min-w-40"], bind: _nameDraft, label: "New name", placeholder: "Leave empty for a nickname", maxLength: Names.Longest,
                                onSubmit: async _ => await InAboutAsync(RenameAsync), clearOnSubmit: false);
                            view.Button([Button.SecondaryMd, "rounded-full border-0"], text: "Save name",
                                disabled: _aboutBusy.Value, disabledReason: "Checking the name",
                                onClick: async () => await InAboutAsync(RenameAsync));
                        });
                        view.Text([Text.Caption, "text-muted-foreground"], "A name you type is checked by an AI service before anyone else sees it. The service does not train on it.");
                    });

                    view.Row(["default", "gap-4 items-center justify-between"], content: view =>
                    {
                        view.Column(["default", "gap-0 min-w-0"], content: view =>
                        {
                            view.Text([Text.Body, "font-bold text-foreground"], "Show me to other players");
                            view.Text([Text.Caption, "text-muted-foreground"], "Others see your game name in the list of people online, where anyone can invite you, and among the top players. This is off until you turn it on.");
                        });
                        view.Switch(value: player.Listed, ariaLabel: "Show me to other players", disabled: _aboutBusy.Value,
                            onValueChange: async on => await InAboutAsync(() => ListMeAsync(on)));
                    });

                    if (_aboutNote.Value is { } note)
                    {
                        view.Text([Text.Body, "font-bold text-foreground"], note);
                    }

                    view.Column(["default", "gap-2"], content: view =>
                    {
                        view.Text([Text.Overline, "text-muted-foreground"], "What is kept");
                        view.Text([Text.Caption, "text-muted-foreground"],
                            "Your lessons, settings and unfinished game, your rating, your game name, the duels you played and the challenge links you made. Your rating, game name, duels and challenge links are deleted when they have not been used for 90 days.");

                        if (_confirmDelete.Value)
                        {
                            view.Text([Text.Caption, "text-foreground"], "This deletes everything listed above. If you are in a duel, you resign it. Your challenge links stop working.");
                            view.Row(["default", "gap-2 flex-wrap"], content: view =>
                            {
                                view.Button([Button.OutlineErrorSm, "rounded-full"], text: "Yes, delete it",
                                    disabled: _aboutBusy.Value, disabledReason: "Working",
                                    onClick: async () => await InAboutAsync(ForgetMeAsync));
                                view.Button([Button.GhostSm, "rounded-full"], text: "Keep it", onClick: async () => _confirmDelete.Value = false);
                            });
                        }
                        else
                        {
                            view.Row(["default"], content: view =>
                            {
                                view.Button([Button.OutlineErrorSm, "rounded-full"], text: "Delete my data", onClick: async () => _confirmDelete.Value = true);
                            });
                        }
                    });
                });
            });
    }
}
