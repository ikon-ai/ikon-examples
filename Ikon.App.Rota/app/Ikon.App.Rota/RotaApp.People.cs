/// <summary>Who is in a team and who is who: the manager's changes to the team, a team member saying which name is theirs, saving the example as a team, a person's list of teams, and how somebody is forgotten.</summary>
public partial class RotaApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    [Ikon.Teleport.Teleport]
    private sealed partial record Deleted(string TeamId);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();
    private static readonly GlobalSignal<Deleted> TeamDeleted = new();

    /// <summary>
    /// The manager changed the team: its name, its people, their hours and skills, and the cover. New names are read by a safety model before anybody else can see them.
    /// A corrected name changes nothing else. Any other change is solved again from the plan there is, and Undo takes the solve back.
    /// </summary>
    private async Task SaveTeamAsync(int client, TeamForm form)
    {
        Board board;
        Seat seat;
        Team team;
        string version;
        List<string> typed;

        lock (_gate)
        {
            (board, seat) = AsManager(client);

            if (seat.IsSaving)
            {
                return;
            }

            team = board.FromForm(form, Heard.Today(DateTimeOffset.UtcNow, seat.Zone));
            version = board.TeamVersion;
            typed = [.. team.People.Select(p => p.Name).Append(team.Name).Except(board.Team.People.Select(p => p.Name).Append(board.Team.Name), StringComparer.Ordinal)];
            seat.IsSaving = true;
        }

        Show(client);
        var isSolve = false;

        try
        {
            // On the example the names stay on the visitor's own page. In a team, others read them
            if (!board.IsExample && typed.Count > 0)
            {
                await PassNamesAsync(typed, seat.UserId);
            }

            lock (_gate)
            {
                // The team changed while the names were checked: the form was filled in for a team that is no longer the one on the board
                if (BoardOf(client) != board || board.TeamVersion != version)
                {
                    throw new Refused("The team changed meanwhile. Close the form and open it again.");
                }

                isSolve = board.ChangeTeam(team);

                // A sentence that waits to be confirmed was written for the team as it was
                foreach (var (page, other) in _seats)
                {
                    if (BoardOf(page) == board)
                    {
                        (other.Draft, other.Asked) = (null, other.Asked + 1);
                    }
                }

                seat.FormDone++;
                After(board);
            }
        }
        finally
        {
            lock (_gate)
            {
                seat.IsSaving = false;
            }

            ShowAll(board);
        }

        if (isSolve)
        {
            Solve(board, seat.UserId);
        }
    }

    /// <summary>Counts the check for the day and has a safety model read the names. Throws, with words for the page, unless every name passed.</summary>
    private async Task PassNamesAsync(IReadOnlyList<string> names, string userId)
    {
        if (await WhyNotAsync(userId, Costly.Check) is { } limit)
        {
            throw new Refused(limit);
        }

        switch (await CheckAsync(string.Join("\n", names), userId))
        {
            case Fit.No:
                throw new Refused("One of those names can't be used here. Change it and save again.");
            case Fit.NotChecked:
                throw new Refused("The names can't be checked right now, so they are not saved. Try again in a moment.");
        }
    }

    /// <summary>
    /// "Save as my team" on the example. A safety model reads the names first, because the team's link shows them to whoever opens it. Then the page moves to the team.
    /// The team gets its id at the first press, so a second press, or one after an answer that came too late, saves the same team and not another.
    /// </summary>
    private async Task StartTeamAsync(int client)
    {
        Board example;
        Seat seat;
        List<string> typed;
        long epoch;
        var since = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            (example, seat) = Here(client);

            if (!IsFront || seat.IsSaving)
            {
                return;
            }

            if (example.IsSolving)
            {
                throw new Refused("The plan is being solved. Save it in a moment.");
            }

            if (seat.UserId.Length == 0)
            {
                throw new Refused("The team can't be saved right now.");
            }

            var sample = Sample.Ward(example.Team.Start);
            epoch = example.Epoch;
            typed = [.. example.Team.People.Select(p => p.Name).Append(example.Team.Name).Except(sample.People.Select(p => p.Name).Append(sample.Name), StringComparer.Ordinal)];
            seat.IsSaving = true;
        }

        Show(client);

        try
        {
            if (typed.Count > 0)
            {
                await PassNamesAsync(typed, seat.UserId);
            }

            Board saved;

            lock (_gate)
            {
                // Changed while the names were checked: what would be saved is not what was checked
                if (BoardOf(client) != example || example.Epoch != epoch)
                {
                    throw new Refused("The plan changed meanwhile. Save it again.");
                }

                // A changed example is another team; the same example saved twice is one
                example.SaveId = example.SaveId is { } kept && kept.StartsWith($"{epoch}:", StringComparison.Ordinal) ? kept : $"{epoch}:{Stored.NewId()}";
                saved = example.ForSaving(example.SaveId[(example.SaveId.IndexOf(':') + 1)..], seat.UserId, since);
            }

            try
            {
                await InsertTeamAsync(saved).WaitAsync(LongestRead);
            }
            catch (Exception e) when (e is not (UserException or Refused))
            {
                Log.Instance.Warning($"A team of user {seat.UserId} could not be saved: {e.GetType().Name}");
                throw new Refused("The team can't be saved right now. Press \"Save as my team\" again in a moment: the team is saved once, however often you press.");
            }

            Log.Instance.Info($"User {seat.UserId} saved a team");
            await ClientFunctions.NavigateToAsync(app.JoinUrl(new { team = saved.Id }), client);
        }
        finally
        {
            lock (_gate)
            {
                seat.IsSaving = false;
            }

            Show(client);
        }
    }

    /// <summary>Somebody who opened the team's link says which team member they are, or that they are not that one after all. The manager can free anybody's name.</summary>
    private void Claim(int client, string? personId, bool isRelease)
    {
        Board board;

        lock (_gate)
        {
            (board, var seat) = Here(client);
            var holder = isRelease && board.IsManager(seat.UserId) ? board.Claims.GetValueOrDefault(personId ?? "") : seat.UserId;

            if (isRelease)
            {
                if (!board.Release(seat.UserId, personId))
                {
                    return;
                }
            }
            else
            {
                board.Claim(seat.UserId, personId);
            }

            // What a page was asking or confirming was for the name its person had. With another name, or none, it is gone
            foreach (var other in _seats.Values.Where(s => s.UserId == holder))
            {
                (other.Open, other.Draft, other.Listening, other.Asked) = (null, null, null, other.Asked + 1);
            }

            After(board);
        }

        ShowAll(board);
    }

    private sealed record ListedRow(string Id, string Doc, bool IsMine);

    /// <summary>Reads the teams somebody can open again: those they saved, and those they picked their name in. So nobody needs to have kept a link.</summary>
    private async Task ListTeamsAsync(int client, string userId)
    {
        if (userId.Length == 0)
        {
            return;
        }

        List<TeamLink> teams = [];

        try
        {
            await using var db = await OpenAsync();
            var rows = await db.QueryAsync<ListedRow>("""
                SELECT t.id AS Id, t.doc AS Doc, (t.user_id = @userId) AS IsMine FROM rota_team t
                WHERE t.user_id = @userId OR t.id IN (SELECT m.team_id FROM rota_member m WHERE m.user_id = @userId)
                ORDER BY (t.user_id = @userId) DESC, t.seen_at DESC LIMIT 20
                """, new { userId }).WaitAsync(LongestRead);

            foreach (var row in rows)
            {
                if (JsonSerializer.Deserialize<Doc>(row.Doc, RowFormat) is { Team.Name: var name })
                {
                    teams.Add(new TeamLink(row.Id, name, app.JoinUrl(new { team = row.Id }), row.IsMine));
                }
            }
        }
        catch (Exception e)
        {
            // The page works without the list: the example needs no database, and a team is still reached by its link
            Log.Instance.Warning($"The teams of user {userId} could not be listed: {e.GetType().Name}");
            return;
        }

        lock (_gate)
        {
            if (!_seats.TryGetValue(client, out var seat) || seat.UserId != userId)
            {
                return;
            }

            seat.Teams = teams;
        }

        Show(client);
    }

    /// <summary>Deletes one team of the person's list, from any page. Its own instance is told, and every page that shows it says that it is gone.</summary>
    private async Task DeleteListedAsync(int client, string teamId)
    {
        string userId;

        lock (_gate)
        {
            if (!_seats.TryGetValue(client, out var seat) || seat.Teams.All(t => t.Id != teamId || !t.IsMine))
            {
                throw new Refused("Only a team you saved can be deleted here.");
            }

            userId = seat.UserId;
        }

        await DeleteRowsAsync(teamId, userId);
        await ListTeamsAsync(client, userId);
    }

    /// <summary>Deletes a team's rows for its owner: its plan, everybody's wishes and trades in it, and who picked which name. Then tells the instances.</summary>
    private async Task DeleteRowsAsync(string teamId, string userId)
    {
        try
        {
            await using var db = await OpenAsync();
            await using var deleting = await db.BeginTransactionAsync();
            await db.ExecuteAsync("""
                DELETE FROM rota_ask a USING rota_team t WHERE a.team_id = t.id AND t.id = @teamId AND t.user_id = @userId;
                DELETE FROM rota_member m USING rota_team t WHERE m.team_id = t.id AND t.id = @teamId AND t.user_id = @userId;
                DELETE FROM rota_team WHERE id = @teamId AND user_id = @userId;
                """, new { teamId, userId }, deleting).WaitAsync(LongestRead);
            await deleting.CommitAsync();
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Team {Stored.Short(teamId)} could not be deleted: {e.GetType().Name}");
            throw new Refused("The team could not be deleted right now. Nothing was removed. Try again in a moment.");
        }

        HearDeleted(new Deleted(teamId));

        try
        {
            await TeamDeleted.PublishAsync(new Deleted(teamId));
        }
        catch (Exception e)
        {
            // The rows are gone. An instance that still shows the team finds out at its next save, which then updates no row
            Log.Instance.Warning($"The other instances were not told that team {Stored.Short(teamId)} was deleted: {e.GetType().Name}");
        }
    }

    /// <summary>A team was deleted. Its own instance lets go of it; every page that lists it lists it no more.</summary>
    private void HearDeleted(Deleted deleted)
    {
        lock (_gate)
        {
            if (deleted.TeamId == TeamId && TeamId.Length > 0)
            {
                // Nothing waiting to be written is written: every write is for a team that is gone, and none of them can bring it back
                (_board, _boardState) = (null, "gone");
                _pending.Clear();
            }

            foreach (var seat in _seats.Values.Where(s => s.Teams.Any(t => t.Id == deleted.TeamId)))
            {
                seat.Teams = [.. seat.Teams.Where(t => t.Id != deleted.TeamId)];
            }
        }

        ShowAll();
    }

    /// <summary>The manager deletes this team, from its own menu.</summary>
    private async Task DeleteTeamAsync()
    {
        var (userId, client) = (ReactiveScope.UserId, ReactiveScope.ClientId);
        _isMenu.Value = false;

        lock (_gate)
        {
            if (IsFront || _board is not { } board || board.OwnerId != userId || userId.Length == 0)
            {
                throw new UserException("Only the team's manager can delete it.");
            }
        }

        await DeleteRowsAsync(TeamId, userId);
        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { }), client);
    }

    private async Task DeleteMineAsync()
    {
        _isMenu.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);

        if (!IsFront)
        {
            bool isGone;

            lock (_gate)
            {
                isGone = _boardState == "gone";
            }

            if (isGone)
            {
                await ClientFunctions.NavigateToAsync(app.JoinUrl(new { }));
            }
        }
    }

    /// <summary>The platform has deleted the rows with the person's id. An instance that still has their team or their wishes open would save them again.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        if (userId.Length == 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;

        try
        {
            // The rows go first. Until they are gone, nothing is taken off any page, so a failure leaves the page as it was and says so
            await _keeping.ForgetAsync(userId, now, () => DeletePersonAsync(userId, now));
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The data of user {userId} could not be deleted: {e.GetType().Name}");
            throw new UserException("Your data could not be deleted right now. Nothing was removed. Try again in a moment.");
        }

        LetGo(userId, now);

        try
        {
            await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
        }
        catch (Exception e)
        {
            // The rows are deleted, and the mark in the database keeps every instance from saving anything that began before
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    /// <summary>Another instance deleted somebody's rows. This one writes nothing: it lets go of what it holds of them, so that no page shows it and no later save brings it back.</summary>
    private void HearForgotten(Forgotten somebody)
    {
        var at = DateTimeOffset.FromUnixTimeMilliseconds(somebody.At);
        _keeping.ForgetAsync(somebody.UserId, at, () => Task.CompletedTask).ObserveInBackground();
        LetGo(somebody.UserId, at);
    }

    private void LetGo(string userId, DateTimeOffset at)
    {
        List<int> again = [];

        lock (_gate)
        {
            if (IsFront)
            {
                // Their example starts over, with whatever they typed into it gone
                foreach (var (client, seat) in _seats.Where(s => s.Value.UserId == userId).ToList())
                {
                    _examples.Remove(client);
                    (seat.Open, seat.Draft, seat.ViewAs, seat.Listening, seat.Asked, seat.Teams) = (null, null, null, null, seat.Asked + 1, []);
                    again.Add(client);
                }
            }
            else if (_board is { } board)
            {
                if (board.Without(userId, at))
                {
                    (_board, _boardState) = (null, "gone");
                    _pending.Clear();
                }
                else
                {
                    After(board);
                }

                foreach (var seat in _seats.Values.Where(s => s.UserId == userId))
                {
                    (seat.Open, seat.Draft, seat.Listening, seat.Asked, seat.Teams) = (null, null, null, seat.Asked + 1, []);
                }
            }
        }

        ShowAll();

        foreach (var client in again)
        {
            Start(client, () => PutExampleAsync(client, userId));
        }
    }
}
