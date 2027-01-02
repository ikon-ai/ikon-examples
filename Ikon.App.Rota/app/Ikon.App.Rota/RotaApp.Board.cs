/// <summary>The boards this instance holds, and what the manager does to a plan: solve it, drag a shift, take a move back. What each of these may do is decided in Rules/Board.cs, and whether a plan is allowed in Rules/Model.cs.</summary>
public partial class RotaApp
{
    /// <summary>The team's board, in a team's instance. Null until it is read, and when there is none.</summary>
    private Board? _board;

    /// <summary>"loading", "here", "gone" (no such team, or deleted) or "unread" (the database did not answer).</summary>
    private string _boardState = "loading";

    /// <summary>In the instance without a team: each page's own example ward. Never saved.</summary>
    private readonly Dictionary<int, Board> _examples = [];

    /// <summary>The example ward, solved once for the week it starts in.</summary>
    private sealed record Ward(Team Team, Solved Solved, string Settled);

    private Task<Ward>? _ward;
    private DateOnly _wardStart;

    // One solve at a time for the instance: every visitor of the example shares its processor
    private readonly SemaphoreSlim _solving = new(1, 1);
    private readonly Allowance _solves = new(Busy.SolvesAMinute, TimeSpan.FromMinutes(1));

    private static DateOnly ExampleStart() => Sample.MondayFrom(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2));

    /// <summary>The example for a week, solved off the app's lock. Asked for again when the week has passed, so the example is never in the past. Called with the gate held.</summary>
    private Task<Ward> WardFor(DateOnly start)
    {
        if (_ward == null || _wardStart != start || _ward.IsFaulted)
        {
            _wardStart = start;
            _ward = Task.Run(() =>
            {
                var team = Sample.Ward(start);
                // Only what the wishes as they were asked make impossible is told. No fix is tried: the example's manager settled it already
                var conflict = Proof.Impossible(team, [.. Sample.AsAsked(team).Select(a => a.Wish)], within: 0)!;
                return new Ward(team, Solver.Solve(new Model(team, Sample.Wishes(team)), within: Solver.LongestMilliseconds), conflict.Text);
            });
        }

        return _ward;
    }

    /// <summary>Gives a page of the example instance its own fresh example ward.</summary>
    private async Task PutExampleAsync(int client, string userId)
    {
        Task<Ward> solving;

        lock (_gate)
        {
            solving = WardFor(ExampleStart());
        }

        var ward = await solving;

        lock (_gate)
        {
            if (!_seats.TryGetValue(client, out var seat) || seat.UserId != userId)
            {
                return;
            }

            _examples[client] = Board.Example(userId, ward.Team, ward.Solved, ward.Settled, DateTimeOffset.UtcNow);
        }

        Show(client);
    }

    /// <summary>The board a page works on. Called with the gate held.</summary>
    private Board? BoardOf(int client) => IsFront ? _examples.GetValueOrDefault(client) : _boardState == "here" ? _board : null;

    /// <summary>The board and the seat of the page that pressed something. Called with the gate held.</summary>
    private (Board Board, Seat Seat) Here(int client) =>
        _seats.TryGetValue(client, out var seat) && BoardOf(client) is { } board ? (board, seat) : throw new Refused("That page is no longer open.");

    /// <summary>The same, for a press that only the manager may make. Called with the gate held.</summary>
    private (Board Board, Seat Seat) AsManager(int client)
    {
        var (board, seat) = Here(client);
        return board.IsManager(seat.UserId) ? (board, seat) : throw new Refused("Only the team's manager can do that.");
    }

    /// <summary>Hands the database what a change left to save. Called with the gate held, after everything that changes a board.</summary>
    private void After(Board board)
    {
        if (!board.IsExample)
        {
            foreach (var save in board.Out)
            {
                switch (save)
                {
                    case Save.OfAsk kept:
                        KeepAsk(board, kept.Ask);
                        break;
                    case Save.OfTrade kept:
                        KeepTrade(board, kept.Trade);
                        break;
                    case Save.Gone gone:
                        DropAsk(board, gone.Id);
                        break;
                    case Save.OfClaim claim:
                        KeepClaim(board, claim.PersonId, claim.UserId);
                        break;
                }
            }

            if (board.IsDirty)
            {
                KeepBoard(board);
            }
        }

        board.Out.Clear();
        board.IsDirty = false;
    }

    /// <summary>Starts a solve for somebody, unless they have started too many in the last minute: then the plan stays as it is, and the page says that it is out of date.</summary>
    private void Solve(Board board, string userId)
    {
        if (!_solves.Take(userId, DateTimeOffset.UtcNow))
        {
            lock (_gate)
            {
                board.IsStale = true;
            }

            ShowAll(board);
            throw new Refused(string.Create(CultureInfo.InvariantCulture, $"That was {Busy.SolvesAMinute} solves in a minute. Press Solve again in a moment."));
        }

        SolveAsync(board).ObserveInBackground();
    }

    /// <summary>Solves the board's plan again, off the page's thread and one plan at a time, and puts the answer on the board when the board is still as it was asked about.</summary>
    private async Task SolveAsync(Board board)
    {
        while (true)
        {
            Team team;
            IReadOnlyList<Wish> wishes;
            sbyte[][] before;
            int[] held;
            long epoch;

            lock (_gate)
            {
                if (board.IsSolving)
                {
                    board.IsAskedAgain = true;
                    return;
                }

                (board.IsSolving, board.IsAskedAgain) = (true, false);
                (team, wishes, before, held, epoch) = (board.Team, board.Taken, Model.Copy(board.Rows), [.. board.Held], board.Epoch);
            }

            ShowAll(board);
            Solved? solved = null;
            Conflict? conflict = null;

            try
            {
                await _solving.WaitAsync(app.StoppingToken);

                try
                {
                    await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(1), "solving a plan");

                    (solved, conflict) = await Task.Run(() =>
                    {
                        var plan = Solver.Solve(new Model(team, wishes, before, held), within: Solver.LongestMilliseconds);

                        // A plan that keeps every rule shows that nothing is impossible. Otherwise each fix is tried from the plan that will be on the board, so that taking one gives the plan that was tried
                        if (plan.IsProven)
                        {
                            return (plan, (Conflict?)null);
                        }

                        int[] kept = [.. held.Where(c => plan.Rows[c / team.Days][c % team.Days] == before[c / team.Days][c % team.Days])];
                        var trials = IsFront ? Busy.TrialsOnExample : Solver.LongestMilliseconds;
                        return (plan, Proof.Impossible(team, wishes, before: plan.Rows, held: kept, within: trials) ?? Proof.Shortfall(team, wishes, plan, before: plan.Rows, held: kept, within: trials));
                    });
                }
                finally
                {
                    _solving.Release();
                }
            }
            catch (Exception e)
            {
                Log.Instance.Error($"The plan of team {Stored.Short(board.Id)} could not be solved: {e.GetType().Name}");
            }

            bool isAgain;

            lock (_gate)
            {
                board.IsSolving = false;
                isAgain = board.IsAskedAgain;

                if (solved == null || board.Epoch != epoch)
                {
                    // The solver failed, or the board moved on while it worked: its answer is for a plan that is no longer there
                    board.IsStale = true;
                }
                else
                {
                    board.Put(solved, conflict);
                    After(board);
                    Log.Instance.Info(FormattableString.Invariant($"A plan for {team.People.Count} people and {team.Days} days was solved in {solved.Milliseconds:0} ms with {solved.Breaks.Count} rules broken"));
                }
            }

            ShowAll(board);

            if (!isAgain)
            {
                return;
            }
        }
    }

    /// <summary>"Solve again" on the manager's page.</summary>
    private void SolveNow(int client)
    {
        Board board;
        Seat seat;

        lock (_gate)
        {
            (board, seat) = AsManager(client);
        }

        Solve(board, seat.UserId);
    }

    /// <summary>The manager picked a shift up: every cell is checked for what dropping it there would do, and the page gets the answers before the drag has gone anywhere.</summary>
    private void Grab(int client, int person, int day, long epoch)
    {
        string targets;

        lock (_gate)
        {
            var (board, _) = AsManager(client);
            var model = board.Model;
            board.Current(epoch);

            if (person < 0 || person >= model.People || day < 0 || day >= model.Days || board.Rows[person][day] < 0)
            {
                return;
            }

            var cells = new Dictionary<string, object>(StringComparer.Ordinal);

            for (var q = 0; q < model.People; q++)
            {
                for (var d = 0; d < model.Days; d++)
                {
                    if (Explain.Move(model, board.Rows, person, day, q, d, board.Breaks.Count) is { } moved)
                    {
                        // n: rules it would break, or break more. left: rules the whole plan would break after it. Only at left 0 does the page say that every rule holds
                        cells[string.Create(CultureInfo.InvariantCulture, $"{q}:{d}")] = new { n = moved.Broken.Count, t = moved.Broken.Count > 0 ? moved.Broken[0].Text : "", p = Math.Round(moved.Points, 1), left = moved.Left };
                    }
                }
            }

            targets = JsonSerializer.Serialize(new { from = string.Create(CultureInfo.InvariantCulture, $"{person}:{day}"), cells }, ViewFormat);
        }

        _targets.SetFor(client, targets);
    }

    /// <summary>The manager dropped a shift on another cell.</summary>
    private void Drop(int client, int person, int day, int toPerson, int toDay, long epoch)
    {
        Board board;
        _targets.SetFor(client, "");

        lock (_gate)
        {
            (board, _) = AsManager(client);
            board.Current(epoch);

            if (!board.Drop(person, day, toPerson, toDay))
            {
                return;
            }

            After(board);
        }

        ShowAll(board);
    }

    private void UndoMove(int client)
    {
        Board board;

        lock (_gate)
        {
            (board, _) = AsManager(client);

            if (!board.UndoLast())
            {
                return;
            }

            After(board);
        }

        ShowAll(board);
    }
}
