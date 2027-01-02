/// <summary>What C# draws: the node that is the whole screen, and the two dialogs over it. The screen itself is frontend-node/src/lib/rota. Every press on it arrives here as a small message.</summary>
public partial class RotaApp
{
    private readonly ClientReactive<bool> _isMenu = new(false);
    private readonly ClientReactive<bool> _isInvite = new(false);

    private void Render(UIView view) =>
        // rota.css lets this box grow when the plan is printed, so that a large team is not cut off at one screen
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (_view.Value is not { Length: > 0 } state)
            {
                return;
            }

            view.Rota(state, _targets.Value, _problem.Value, _isMenu.Value || _isInvite.Value, Summary(ReactiveScope.ClientId), ActAsync);
            MenuDialog(view);
            InviteDialog(view);
        });

    /// <summary>What a page's message is, as it was sent.</summary>
    /// <param name="V">The plan the page showed when the press was made (<see cref="Board.Epoch"/>), for a press that names cells by their place.</param>
    private sealed record Act(string? T, int P = -1, int D = -1, int Q = -1, int E = -1, long V = -1, string? Id = null, string? What = null, string? Words = null, string? Sound = null, string? Person = null, bool[]? Musts = null, TeamForm? Form = null);

    /// <summary>
    /// Every press of a page. One page's presses run one after another, so nothing here waits for an AI, a check of names or the database: what does is started
    /// beside (<see cref="Start"/>) and tells the page itself when it is refused.
    /// </summary>
    private async Task ActAsync(string message)
    {
        var client = ReactiveScope.ClientId;
        Act? act;

        try
        {
            act = JsonSerializer.Deserialize<Act>(message, ViewFormat);
        }
        catch (JsonException)
        {
            return;
        }

        if (act?.T is not { } what)
        {
            return;
        }

        _problem.Value = null;

        switch (what)
        {
            case "open":
                Open(client, act.P, act.D, act.V);
                break;
            case "grab":
                Grab(client, act.P, act.D, act.V);
                break;
            case "release":
                _targets.Value = "";
                break;
            case "drop":
                Drop(client, act.P, act.D, act.Q, act.E, act.V);
                break;
            case "undo":
                UndoMove(client);
                break;
            case "solve":
                SolveNow(client);
                break;
            case "ask":
                Start(client, () => AskAsync(client, act.Words ?? ""));
                break;
            case "confirm":
                Start(client, () => ConfirmAsync(client, act.Musts ?? []));
                break;
            case "discard":
                Discard(client);
                break;
            case "decide":
                Decide(client, act.Id ?? "", act.What ?? "");
                break;
            case "fix":
                Fix(client, act.Id ?? "");
                break;
            case "mic":
                Start(client, () => MicAsync(client));
                break;
            case "mic-off":
                MicOff(client);
                break;
            case "hear":
                Start(client, () => HearAsync(client, act.Sound ?? ""));
                break;
            case "trade":
                TradeStep(client, act.What ?? "", act.Id ?? "", act.D, act.Q, act.E, act.V);
                break;
            case "team":
                Start(client, () => SaveTeamAsync(client, act.Form ?? throw new Refused("The team form didn't arrive. Save it again.")));
                break;
            case "start":
                Start(client, () => StartTeamAsync(client));
                break;
            case "claim":
                Claim(client, act.Person, isRelease: false);
                break;
            case "unclaim":
                Claim(client, act.Person, isRelease: true);
                break;
            case "as":
                ViewAs(client, act.Person);
                break;
            case "menu":
                _isMenu.Value = true;
                break;
            case "invite":
                _isInvite.Value = true;
                break;
            case "reload":
                LoadAsync().ObserveInBackground();
                break;
            case "example":
                await ClientFunctions.NavigateToAsync(app.JoinUrl(new { }));
                break;
            case "go":
                // Only to a team of the person's own list: the page sends an id, never an address
                if (TeamsOf(client).FirstOrDefault(t => t.Id == act.Id) is { } team)
                {
                    await ClientFunctions.NavigateToAsync(team.Url);
                }

                break;
            case "delete-team":
                Start(client, () => DeleteListedAsync(client, act.Id ?? ""));
                break;
            case "sign-in":
                Start(client, async () => await ClientFunctions.LoginShowAsync("Sign in to save new teams with your account and open them on any device. A team you saved as a guest stays with this browser.", client));
                break;
            case "ok":
                break;
        }
    }

    /// <summary>Opens the "why me?" of a cell, or closes it. A team member can open their own cells; the manager any.</summary>
    private void Open(int client, int person, int day, long epoch)
    {
        lock (_gate)
        {
            if (!_seats.TryGetValue(client, out var seat) || BoardOf(client) is not { } board)
            {
                return;
            }

            // A press on a plan that has changed since would open another shift than the one that was pressed: the page is shown the plan as it is instead
            var isCell = (person < 0 || epoch == board.Epoch) && person >= 0 && person < board.Model.People && day >= 0 && day < board.Model.Days && board.Rows[person][day] >= 0;
            seat.Open = isCell && seat.Open != (person, day) ? (person, day) : null;
        }

        Show(client);
    }

    /// <summary>The manager looks at the plan as one of the team sees it, or goes back to their own view.</summary>
    private void ViewAs(int client, string? personId)
    {
        lock (_gate)
        {
            var (_, seat) = AsManager(client);
            (seat.ViewAs, seat.Open, seat.Draft, seat.Asked) = (personId, null, null, seat.Asked + 1);
        }

        Show(client);
    }

    private IReadOnlyList<TeamLink> TeamsOf(int client)
    {
        lock (_gate)
        {
            return _seats.TryGetValue(client, out var seat) ? seat.Teams : [];
        }
    }

    /// <summary>Whether the page that is drawn belongs to the manager of this instance's team. Read on the way to drawing the menu, which the page's own state redraws.</summary>
    private bool IsOwnerHere()
    {
        lock (_gate)
        {
            return !IsFront && _board is { } board && board.OwnerId.Length > 0 && board.OwnerId == ReactiveScope.UserId;
        }
    }

    private void InviteDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "The team's link", description: "", open: _isInvite.Value, onOpenChange: async open => _isInvite.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                if (IsFront)
                {
                    return;
                }

                var link = app.JoinUrl(new { team = TeamId });
                view.CopyField(link, label: "Whoever opens this link sees the plan, the names in it, who can take charge, and how many hours, nights and weekend shifts the plan gives each person. They can pick a name, and can then send you wishes and ask for trades. Nothing checks that the name they pick is theirs: send the link only to the team, and free a name in the team form when the wrong person picked it.", style: ["default", "w-full"]);
                view.Box(["self-center rounded-md bg-white p-3"], content: view => view.QR(["size-44"], value: link, size: 176, alt: "Link to this team's plan"));
                view.Text(["text-sm text-muted-foreground"], "Of the people in the team, only you and the person who made a wish can read its words. A team member sees everybody's shifts and who can take charge, and only their own wishes, contract hours and fair shares.");
            }));

    private void MenuDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md max-h-[88dvh] overflow-y-auto"], title: "Rota", description: "", open: _isMenu.Value, onOpenChange: async open => _isMenu.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "An AI only translates. It turns what somebody says into one of nine kinds of rule and nothing else. The app's own code writes the sentence you confirm, builds the plan, checks every rule and answers every \"why me?\". The AI can still misunderstand a wish: read the sentence before you confirm it.");
                    view.Text(["block"], FormattableString.Invariant($"The working-time rules are this app's own example rules ({Labour.RestHours:0} hours of rest between shifts, {Labour.MostHoursAWeek:0} paid hours a week, a break of {Labour.BreakHours * 60:0} minutes in a shift over {Labour.BreakAfterHours:0} hours, {Labour.MostDaysInARow} days and {Labour.MostNightsInARow} nights in a row at most). They are not any country's law. Check a plan against your own contract and law before you use it."));
                    view.Text(["block"], FormattableString.Invariant($"The app knows nothing of the days before the plan: everybody starts it rested, and weeks are counted from its first day. The solver tries a fixed number of changes and stops after {Solver.LongestMilliseconds / 1000:0} seconds at the latest, so the same team, wishes and plan before give the same plan unless it ran out of time. \"Every rule holds\" is a check of the whole plan, cell by cell, after every change. When a rule stays broken the page says whether counting proves that no plan exists, or only that the solver found none."));
                    view.Text(["block"], FormattableString.Invariant($"A wish you type or say goes to an AI from Anthropic that runs at Amazon in the EU or the United States, with the names in the team and the plan's days. What you say into the microphone goes to Deepgram first, for at most {Clip.Longest.TotalSeconds:0} seconds a press: a longer recording is cut there. Names, and a team member's words before their manager reads them, go to OpenAI to be checked. None of the three keeps what it is sent or trains on it."));
                    view.Text(["block"], FormattableString.Invariant($"The example ward is invented and is not saved. A team you save is kept in this app's database with its plan and wishes until its owner deletes it or their data, or nobody has opened it for {KeptDays} days. A day gives you {DailyLimit.Most(Costly.Wish)} wishes read by the AI and {DailyLimit.Most(Costly.Talk)} presses of the microphone, and everybody together {DailyLimit.MostForAll(Costly.Wish)} wishes and {DailyLimit.MostForAll(Costly.Talk)} presses. You can solve {Busy.SolvesAMinute} times a minute. The example holds {Busy.MostPeopleOnExample} people, a saved team {Team.MostPeople}. How much you used each day is kept for two days, also when you delete your data."));
                    view.Text(["block"], "Fonts: IBM Plex Sans and IBM Plex Mono by IBM, SIL Open Font License.");
                });

                var teams = TeamsOf(ReactiveScope.ClientId).Where(t => t.Id != TeamId).ToList();

                if (teams.Count > 0)
                {
                    view.Column(["gap-1"], content: view =>
                    {
                        view.Text(["text-sm font-medium"], "Your teams");

                        foreach (var team in teams)
                        {
                            view.Link(["block text-sm underline"], team.Name, href: team.Url, key: $"team-{team.Id}");
                        }
                    });
                }

                if (IsOwnerHere())
                {
                    view.AlertDialog(title: "Delete this team?", description: "The app deletes the plan, everybody's wishes and trades in it, and the link stops working. This can't be undone.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                        onAction: DeleteTeamAsync, key: "erase-team", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete this team"));
                }

                view.AlertDialog(title: "Delete your data?", description: "The app deletes every team you own with its plan and everybody's wishes in it, and in other teams your wishes, your trades and which name you said is yours. This can't be undone.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
