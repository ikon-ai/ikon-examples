/// <summary>A press that is refused, with the words the page shows the person.</summary>
public sealed class Refused(string message) : Exception(message);

/// <summary>A wish somebody asked for, and what became of it.</summary>
/// <param name="State">"waiting" for the manager, or "taken" into the plan.</param>
/// <param name="By">The id of the team member who asked, or null when the manager did.</param>
/// <param name="ByUser">The user who asked. Their own words are theirs: they go when that user deletes their data.</param>
/// <param name="Words">What they said or typed, for themselves and the manager only. Null when there are none, or when a safety model did not pass them, so that the manager never reads unchecked words.</param>
public sealed record Ask(Wish Wish, string State, string? By, string ByUser, string? Words, DateTimeOffset At);

/// <summary>
/// Two people's request to trade shifts. It names the two shifts as they were when it was asked: each person's date and kind. When either cell no longer holds that kind, or the trade
/// would break a rule, it is not shown and nobody can act on it; a solve that is put on the board deletes it then. So the manager approves only what both people agreed to.
/// </summary>
/// <param name="State">"asked" of the other person, or "agreed" and waiting for the manager.</param>
/// <param name="AgreedAt">When the other person said yes. What belongs to them began then.</param>
public sealed record Trade(string Id, string From, DateOnly FromDate, Shift FromShift, string To, DateOnly ToDate, Shift ToShift, string State, string ByUser, string? OtherUser, DateTimeOffset At, DateTimeOffset? AgreedAt = null);

/// <summary>A conflict that the manager settled, kept so that the plan can say why a must became a preference.</summary>
/// <param name="WishId">The wish that was made a preference. The note goes when that wish does, and is written with the wish as it is now.</param>
/// <param name="IsInvented">It came with the example ward. A team of somebody's own starts without it.</param>
public sealed record Note(string Text, string WishId, bool IsInvented = false);

/// <summary>How the plan on the board was made.</summary>
public sealed record Made(int Tries, double Milliseconds, int Seed, bool HitTimeLimit);

/// <summary>What a page is asking the person to confirm: the rules a model made of their words.</summary>
/// <param name="State">"hearing" a recording, "reading" the words, "ready" or "refused".</param>
/// <param name="For">The team member the rules were written for, or null for the manager. A wish is only taken from the name it was written for.</param>
public sealed record Draft(string State, string Words, IReadOnlyList<Wish> Wishes, string? WhyNot, bool IsPartly, string? For);

/// <summary>The plan as it was before a move, a trade or a solve, for Undo.</summary>
public sealed record Step(sbyte[][] Rows, int[] Held, bool IsMoved, Made? Made, bool WasSolve);

/// <summary>Something of a board that the database should have, or no longer have.</summary>
public abstract record Save
{
    public sealed record OfAsk(Ask Ask) : Save;

    public sealed record OfTrade(Trade Trade) : Save;

    /// <summary>A wish or a trade is gone.</summary>
    public sealed record Gone(string Id) : Save;

    /// <param name="UserId">Null when the name was let go.</param>
    public sealed record OfClaim(string PersonId, string? UserId) : Save;
}

/// <summary>Who a page's reader is on a board: the manager, a team member, or somebody with the link who has not said who they are.</summary>
/// <param name="Role">"manager", "staff" or "guest".</param>
/// <param name="Me">The team member's id, for a member and for a manager who looks at the plan as one.</param>
/// <param name="ReaderUser">The user whose own words the page may show.</param>
public sealed record Reader(string Role, string? Me, string ReaderUser, bool IsPreview);

/// <summary>What the manager's form sends.</summary>
/// <param name="V">The team the form was opened on (<see cref="Board.TeamVersion"/>). A form opened on a team that has changed since is refused, so that it can't undo what another page saved.</param>
public sealed record TeamForm(string? Name, List<PersonForm>? People, int[]? Weekday, int[]? Weekend, bool NeedsSkill, string? Start, int Weeks, string? V = null);

public sealed record PersonForm(string? Id, string? Name, double Hours, bool HasSkill);

/// <summary>
/// A team's plan in memory and everything that may change it: the solver's answer, a drag, Undo, wishes, trades, who picked which name, and the team itself.
/// Whether a plan is allowed is decided in <see cref="Model"/>; who may do what is decided here. Nothing here reads a clock, a database or a page.
/// Every method is called under the app's lock. What has to be saved afterwards is in <see cref="Out"/> and <see cref="IsDirty"/>.
/// </summary>
public sealed class Board
{
    public const int MostAsks = 240;
    public const int MostWaitingEach = 8;
    public const int MostUndo = 20;
    public const int MostTradesEach = 5;
    public const int MostNotes = 12;

    public static readonly double[] HoursOffered = [15, 20, 22.5, 30, 37.5, 40];

    public Board(Team team, sbyte[][] rows, IEnumerable<Ask>? asks = null)
    {
        (Team, Rows) = (team, rows);
        Asks.AddRange(asks ?? []);
        Model = new Model(team, Taken);
        TeamVersion = Stored.Fingerprint(JsonSerializer.Serialize(team));
        Breaks = Model.Check(rows);
        Points = Model.Cost(rows).Points;
    }

    public required string Id { get; init; }
    public required string OwnerId { get; init; }
    public required DateTimeOffset Since { get; init; }
    public bool IsExample { get; init; }
    public Team Team { get; private set; }

    /// <summary>The same letters for the same team: its people, hours, skills, cover and days.</summary>
    public string TeamVersion { get; private set; }

    public List<Ask> Asks { get; } = [];
    public sbyte[][] Rows { get; private set; }
    public Model Model { get; private set; }

    /// <summary>Every rule the plan breaks, from a check of the whole plan after every change. "Every rule holds" is said only while this is empty.</summary>
    public List<Break> Breaks { get; private set; }

    public double Points { get; private set; }
    public Made? Made { get; set; }
    public Conflict? Conflict { get; set; }
    public List<Note> Notes { get; } = [];

    /// <summary>Which user is which team member.</summary>
    public Dictionary<string, string> Claims { get; } = new(StringComparer.Ordinal);

    public List<Trade> Trades { get; } = [];

    /// <summary>The cells that the last solve or move changed, as person * days + day.</summary>
    public HashSet<int> Recent { get; } = [];

    /// <summary>The cells the manager placed by hand, as person * days + day. Solving again pays more to change one.</summary>
    public HashSet<int> Held { get; } = [];

    /// <summary>Cells were moved by hand since the plan was solved.</summary>
    public bool IsMoved { get; set; }

    public List<Step> Undo { get; } = [];

    /// <summary>Counts up with every change to the team, the wishes or the plan. A solver's answer for an earlier state is not put over a later one, and a press that was made on an earlier plan is refused.</summary>
    public long Epoch { get; set; }

    public bool IsSolving { get; set; }

    /// <summary>Somebody asked for a solve while one was running.</summary>
    public bool IsAskedAgain { get; set; }

    /// <summary>The wishes or the team changed since the last solve, and nobody has solved again.</summary>
    public bool IsStale { get; set; }

    /// <summary>The team's document differs from what was last handed to the database.</summary>
    public bool IsDirty { get; set; }

    /// <summary>The wishes, trades and claims that changed and are not yet handed to the database.</summary>
    public List<Save> Out { get; } = [];

    /// <summary>The id this example gets as a team, chosen at the first "Save as my team", so that a second press saves the same team and not another.</summary>
    public string? SaveId { get; set; }

    public IReadOnlyList<Wish> Taken => [.. Asks.Where(a => a.State == "taken").Select(a => a.Wish)];

    public bool IsManager(string userId) => IsExample || (userId.Length > 0 && userId == OwnerId);

    /// <summary>The team member a user is, or null.</summary>
    public string? MemberOf(string userId) => userId.Length == 0 ? null : Claims.FirstOrDefault(c => c.Value == userId).Key;

    /// <param name="viewAs">The team member a manager looks at the plan as, or null.</param>
    public Reader ReaderOf(string userId, string? viewAs)
    {
        var isManager = IsManager(userId);

        if (isManager && viewAs != null && Team.People.Any(p => p.Id == viewAs))
        {
            return new Reader("staff", viewAs, Claims.GetValueOrDefault(viewAs, ""), true);
        }

        return isManager ? new Reader("manager", null, userId, false) : MemberOf(userId) is { } me ? new Reader("staff", me, userId, false) : new Reader("guest", null, userId, false);
    }

    /// <summary>Whether a reader may know that a wish exists at all. A team member knows their own; a rule the manager set about them is the manager's.</summary>
    public bool MayRead(Reader reader, Ask ask) => reader.Role == "manager" || (reader.Me != null && ask.By == reader.Me && (IsExample || ask.ByUser == reader.ReaderUser));

    public Ask? AskOf(string? wishId) => wishId == null ? null : Asks.FirstOrDefault(a => a.Wish.Id == wishId);

    /// <summary>The plan or what it is judged by changed: every rule is checked again on the whole plan.</summary>
    /// <param name="isPlanOnly">Only cells moved. The team and the wishes are as they were, so the model and a conflict about them stand.</param>
    public void Touch(bool isPlanOnly = false, bool keepsConflict = false)
    {
        Epoch++;

        if (!isPlanOnly)
        {
            Model = new Model(Team, Taken);

            // A conflict was counted for the wishes as they were. With one of them changed it may say what is no longer so
            if (!keepsConflict)
            {
                Conflict = null;
            }
        }

        Breaks = Model.Check(Rows);
        Points = Model.Cost(Rows).Points;
        IsDirty = true;
    }

    /// <summary>A press names cells by their place, so it is taken only for the plan it was made on.</summary>
    public void Current(long epoch)
    {
        if (epoch != Epoch)
        {
            throw new Refused("The plan changed meanwhile. Look at it again.");
        }
    }

    private bool IsCell(int person, int day) => person >= 0 && person < Model.People && day >= 0 && day < Model.Days;

    private void Remember(bool wasSolve)
    {
        Undo.Add(new Step(Rows, [.. Held], IsMoved, Made, wasSolve));

        if (Undo.Count > MostUndo)
        {
            Undo.RemoveAt(0);
        }
    }

    /// <summary>The manager dropped a shift on another cell. It is done whatever it breaks: the manager decides, and the page shows every rule that no longer holds.</summary>
    /// <returns>False when there was nothing to move.</returns>
    public bool Drop(int person, int day, int toPerson, int toDay)
    {
        if (IsSolving)
        {
            throw new Refused("The plan is being solved. Move it in a moment.");
        }

        if (!IsCell(person, day) || !IsCell(toPerson, toDay) || Explain.Move(Model, Rows, person, day, toPerson, toDay, Breaks.Count) is not { } moved)
        {
            return false;
        }

        Remember(wasSolve: false);
        Rows = moved.Rows;
        Recent.Clear();

        foreach (var cell in new[] { person * Model.Days + day, toPerson * Model.Days + toDay })
        {
            Recent.Add(cell);
            Held.Add(cell);
        }

        IsMoved = true;
        Touch(isPlanOnly: true);
        return true;
    }

    /// <summary>Takes back the last move, trade or solve.</summary>
    public bool UndoLast()
    {
        if (Undo.Count == 0 || IsSolving)
        {
            return false;
        }

        var step = Undo[^1];
        Undo.RemoveAt(Undo.Count - 1);
        (Rows, IsMoved, Made) = (step.Rows, step.IsMoved, step.Made);
        Held.Clear();
        Held.UnionWith(step.Held);
        Recent.Clear();

        if (step.WasSolve)
        {
            // The plan from before the solve was not made for the wishes as they are now
            (IsStale, Conflict) = (true, null);
        }

        Touch(isPlanOnly: true);
        return true;
    }

    /// <summary>Puts a solver's answer on the board. The plan before it is one step of Undo.</summary>
    /// <param name="model">What the plan was solved for: the team and wishes that the board still has.</param>
    public void Put(Solved solved, Conflict? conflict)
    {
        var before = Rows;
        Remember(wasSolve: true);
        Recent.Clear();

        for (var p = 0; p < Model.People; p++)
        {
            for (var d = 0; d < Model.Days; d++)
            {
                if (solved.Rows[p][d] != before[p][d])
                {
                    Recent.Add(p * Model.Days + d);
                }
            }
        }

        // A cell the manager placed and the solver changed all the same is no longer the manager's
        Held.ExceptWith(Recent);
        (Rows, IsStale, IsMoved) = (solved.Rows, false, false);
        Made = new Made(solved.Tries, solved.Milliseconds, solved.Seed, solved.HitTimeLimit);
        Touch(isPlanOnly: true);
        Conflict = conflict;

        // A trade that the new plan made impossible is gone for good. Until a solve, one that a move made impossible is only hidden, so that Undo brings it back
        foreach (var trade in Trades.Where(t => !IsPossible(t)).ToList())
        {
            Forget(trade);
        }
    }

    private void Forget(Trade trade)
    {
        Trades.Remove(trade);
        Out.Add(new Save.Gone(trade.Id));
    }

    // ---- Trades ----

    public string TradeText(Trade trade)
    {
        string Name(string id) => Team.People.FirstOrDefault(p => p.Id == id)?.Name ?? "Somebody";
        return $"{Name(trade.From)}'s {Words.Of(trade.FromShift)} on {Words.Day(trade.FromDate)} for {Name(trade.To)}'s {Words.Of(trade.ToShift)} on {Words.Day(trade.ToDate)}";
    }

    /// <summary>Whether a trade can be made on the plan as it is now: both people are in the team, each still has the shift the trade names, and trading breaks no rule that holds now.</summary>
    public bool IsPossible(Trade trade) => Traded(trade) is { Broken.Count: 0 };

    private Moved? Traded(Trade trade)
    {
        var (from, to) = (Model.PlaceOf(trade.From), Model.PlaceOf(trade.To));
        var (day, toDay) = (Team.DayOf(trade.FromDate), Team.DayOf(trade.ToDate));

        if (from < 0 || to < 0 || day < 0 || toDay < 0 || Rows[from][day] != (sbyte)trade.FromShift || Rows[to][toDay] != (sbyte)trade.ToShift)
        {
            return null;
        }

        return Explain.Trade(Model, Rows, from, day, to, toDay, Breaks.Count);
    }

    /// <summary>A team member asks somebody for a trade of one of their own shifts. Only somebody who picked their name can be asked: nobody else could answer.</summary>
    public void TradeAsk(Reader reader, string userId, int day, int toPerson, int toDay, DateTimeOffset now)
    {
        if (reader.IsPreview)
        {
            throw new Refused("You are looking at the plan as a team member sees it. Only the team member can ask for a trade.");
        }

        var mine = reader.Role == "staff" ? Model.PlaceOf(reader.Me!) : -1;

        if (mine < 0)
        {
            throw new Refused("Only a team member who has picked their name can ask for a trade.");
        }

        if (!IsCell(mine, day) || !IsCell(toPerson, toDay) || Rows[mine][day] < 0 || Rows[toPerson][toDay] < 0)
        {
            throw new Refused("That trade is no longer possible.");
        }

        var other = Team.People[toPerson].Id;

        if (!Claims.ContainsKey(other))
        {
            throw new Refused($"{Team.People[toPerson].Name} has not opened the team's link yet, so they can't answer.");
        }

        var trade = new Trade(Stored.NewId(), reader.Me!, Team.Date(day), (Shift)Rows[mine][day], other, Team.Date(toDay), (Shift)Rows[toPerson][toDay], "asked", userId, null, now);

        if (!IsPossible(trade))
        {
            throw new Refused("That trade would break a rule now.");
        }

        var waiting = Trades.Where(t => t.From == reader.Me).ToList();

        // Asking again for the same shift takes the place of the earlier request
        foreach (var earlier in waiting.Where(t => t.FromDate == trade.FromDate).ToList())
        {
            Forget(earlier);
            waiting.Remove(earlier);
        }

        if (waiting.Count >= MostTradesEach)
        {
            throw new Refused("You have five trades waiting. Drop one first.");
        }

        Trades.Add(trade);
        Out.Add(new Save.OfTrade(trade));
    }

    /// <summary>What happens to a trade that was asked: the other person "agree"s, the manager "approve"s, and any of the three can "drop" it. Each step is only for the trade as it was asked, on the plan as it is then.</summary>
    /// <returns>Whether the plan changed.</returns>
    public bool TradeStep(Reader reader, string userId, string what, string id, DateTimeOffset now)
    {
        if (reader.IsPreview)
        {
            throw new Refused("You are looking at the plan as a team member sees it. Only the team member can ask for a trade.");
        }

        if (Trades.FirstOrDefault(t => t.Id == id) is not { } trade)
        {
            return false;
        }

        switch (what)
        {
            case "agree" when trade.State == "asked" && trade.To == reader.Me && reader.Role == "staff":
                if (!IsPossible(trade))
                {
                    throw new Refused("That trade is no longer possible.");
                }

                var agreed = trade with { State = "agreed", OtherUser = userId, AgreedAt = now };
                Trades[Trades.IndexOf(trade)] = agreed;
                Out.Add(new Save.OfTrade(agreed));
                return false;
            case "approve" when trade.State == "agreed" && reader.Role == "manager":
                if (IsSolving)
                {
                    throw new Refused("The plan is being solved. Approve it in a moment.");
                }

                if (Traded(trade) is not { Broken.Count: 0 } traded)
                {
                    throw new Refused("That trade is no longer possible.");
                }

                Remember(wasSolve: false);
                Rows = traded.Rows;
                Recent.Clear();

                foreach (var p in new[] { Model.PlaceOf(trade.From), Model.PlaceOf(trade.To) })
                {
                    foreach (var d in new[] { Team.DayOf(trade.FromDate), Team.DayOf(trade.ToDate) })
                    {
                        Recent.Add(p * Model.Days + d);
                        Held.Add(p * Model.Days + d);
                    }
                }

                IsMoved = true;
                Forget(trade);
                Touch(isPlanOnly: true);
                return true;
            case "drop" when reader.Role == "manager" || (reader.Me != null && (trade.From == reader.Me || trade.To == reader.Me)):
                Forget(trade);
                return false;
            default:
                return false;
        }
    }

    // ---- Names ----

    /// <summary>Somebody who opened the team's link says which team member they are. A name can be picked once.</summary>
    public void Claim(string userId, string? personId)
    {
        if (IsExample)
        {
            throw new Refused("That page is no longer open.");
        }

        if (userId.Length == 0 || IsManager(userId))
        {
            throw new Refused("You are this team's manager.");
        }

        if (personId == null || Team.People.All(p => p.Id != personId) || MemberOf(userId) != null)
        {
            return;
        }

        if (Claims.ContainsKey(personId))
        {
            throw new Refused("Somebody has already picked this name. If it is yours, ask your manager to free it.");
        }

        Claims[personId] = userId;
        Out.Add(new Save.OfClaim(personId, userId));
    }

    /// <summary>A team member lets go of their name, or the manager frees a name that somebody picked. The trades of that name go with it: a trade is between two people who said who they are.</summary>
    /// <param name="personId">The name the manager frees. A team member can only let go of their own.</param>
    /// <returns>Whether a name was freed.</returns>
    public bool Release(string userId, string? personId)
    {
        var released = IsManager(userId) ? personId : MemberOf(userId);

        if (IsExample || released == null || !Claims.Remove(released))
        {
            return false;
        }

        Out.Add(new Save.OfClaim(released, null));

        foreach (var trade in Trades.Where(t => t.From == released || t.To == released).ToList())
        {
            Forget(trade);
        }

        return true;
    }

    // ---- Wishes ----

    /// <summary>Why this reader can't ask for anything now, or null.</summary>
    public string? WhyNotAsk(Reader reader) =>
        reader.IsPreview ? "You are looking at the plan as a team member sees it. Go back to your own view to add a wish."
        : reader.Role == "guest" ? "Pick your name first."
        : Asks.Count >= MostAsks ? "This team has all the wishes it can hold. Remove some first."
        : reader.Role == "staff" && Asks.Count(a => a.State == "waiting" && a.By == reader.Me) >= MostWaitingEach ? "You have a lot of wishes waiting. Give your manager a moment."
        : null;

    private bool IsThere(Reader reader, Wish wish, string? exceptId = null) => Asks.Any(a => a.Wish.Id != exceptId && MayRead(reader, a) && a.Wish with { Id = "" } == wish with { Id = "" });

    /// <summary>Checks what a model gave against the team as it is now. Only what passes becomes a rule to confirm.</summary>
    /// <param name="hasMore">The model said that something fits no kind of rule.</param>
    public Draft ToDraft(Reader reader, string words, IReadOnlyList<HeardRule> rules, bool hasMore, string noRule)
    {
        var wishes = new List<Wish>();
        string? whyNot = null;
        var speaker = reader.Role == "manager" ? null : reader.Me;

        foreach (var rule in rules.Take(Heard.MostRules))
        {
            var (wish, reason) = Heard.ToWish(rule, Team, speaker, Stored.NewId());

            if (wish == null)
            {
                whyNot ??= reason;
            }
            // Only against what the asker may read: a rule the manager set about them must not show through a refusal
            else if (IsThere(reader, wish) || wishes.Any(w => w with { Id = "" } == wish with { Id = "" }))
            {
                whyNot ??= "This wish is already there.";
            }
            else
            {
                wishes.Add(wish);
            }
        }

        return wishes.Count == 0 ? new Draft("refused", words, [], whyNot ?? noRule, false, speaker) : new Draft("ready", words, wishes, whyNot, hasMore || whyNot != null || rules.Count > Heard.MostRules, speaker);
    }

    /// <summary>The person read the sentences and said yes. The manager's rules go into the plan; a team member's wait for the manager. A team member's wish is taken only from the name it was written for, about that name.</summary>
    /// <param name="musts">For each rule on the page, whether it is a must.</param>
    /// <param name="words">The person's words when they may be kept, or null.</param>
    /// <returns>Whether the plan has to be solved again.</returns>
    public bool Confirm(Reader reader, string userId, Draft draft, bool[] musts, string? words, DateTimeOffset now)
    {
        if (WhyNotAsk(reader) is { } reason)
        {
            throw new Refused(reason);
        }

        var speaker = reader.Role == "manager" ? null : reader.Me;

        if (draft.State != "ready" || draft.For != speaker)
        {
            throw new Refused("That sentence was written for another name. Say the wish again.");
        }

        var (isSolve, taken, isThere) = (false, 0, false);

        for (var i = 0; i < draft.Wishes.Count; i++)
        {
            var wish = (draft.Wishes[i] with { IsMust = i < musts.Length ? musts[i] : draft.Wishes[i].IsMust }).Tidy();

            // The team may have lost the person since the sentence was written
            if (wish.WhyNot(Team) != null || (speaker != null && wish.Person != speaker))
            {
                continue;
            }

            // The same wish may have come from another page meanwhile, or become the same when must was switched
            if (IsThere(reader, wish))
            {
                isThere = true;
                continue;
            }

            var ask = new Ask(wish, speaker == null ? "taken" : "waiting", speaker, userId, words, now);
            Asks.Add(ask);
            Out.Add(new Save.OfAsk(ask));
            taken++;
            isSolve |= ask.State == "taken";
        }

        if (taken == 0)
        {
            throw new Refused(isThere ? "This wish is already there." : "That wish no longer fits the team. Say it again.");
        }

        if (isSolve)
        {
            IsStale = true;
            Touch();
        }

        return isSolve;
    }

    /// <summary>What a manager does with a wish: "take" it into the plan, make it a "must" or a "wish", or "remove" it. A team member can remove their own.</summary>
    /// <returns>Whether the plan has to be solved again.</returns>
    public bool Decide(Reader reader, string userId, string id, string what)
    {
        var at = Asks.FindIndex(a => a.Wish.Id == id);

        if (at < 0)
        {
            return false;
        }

        var ask = Asks[at];

        if (reader.Role != "manager" && !(what == "remove" && !reader.IsPreview && reader.Me != null && ask.By == reader.Me && ask.ByUser == userId))
        {
            throw new Refused("Only the team's manager can do that.");
        }

        switch (what)
        {
            case "take" when ask.State == "waiting":
                Asks[at] = ask with { State = "taken" };
                break;
            case "must" or "wish" when ask.Wish.IsMust != (what == "must"):
                var changed = (ask.Wish with { IsMust = what == "must" }).Tidy();

                if (IsThere(reader, changed, exceptId: id))
                {
                    throw new Refused("That would be the same wish twice. Remove one of the two.");
                }

                Asks[at] = ask with { Wish = changed };

                if (ask.State != "taken")
                {
                    Out.Add(new Save.OfAsk(Asks[at]));
                    return false;
                }

                break;
            case "remove":
                Asks.RemoveAt(at);
                Out.Add(new Save.Gone(id));
                Notes.RemoveAll(n => n.WishId == id);

                if (ask.State != "taken")
                {
                    return false;
                }

                // The manager's own removal is solved at once. A team member taking a wish back leaves the plan as it is, and the manager's page says that the plan is out of date
                IsStale = true;
                Touch();
                return reader.Role == "manager";
            default:
                return false;
        }

        Out.Add(new Save.OfAsk(Asks[at]));
        IsStale = true;
        Touch();
        return true;
    }

    /// <summary>The manager takes a fix the solver offered: one must becomes a preference, and the board keeps a note of why.</summary>
    /// <returns>Whether there was such a fix.</returns>
    public bool TakeFix(string wishId)
    {
        var at = Asks.FindIndex(a => a.Wish.Id == wishId && a.Wish.IsMust && a.State == "taken");

        if (at < 0 || Conflict is not { } conflict || conflict.Fixes.All(f => f.WishId != wishId))
        {
            return false;
        }

        Asks[at] = Asks[at] with { Wish = Asks[at].Wish with { IsMust = false } };
        // Settling the same conflict the same way twice is one note
        Notes.RemoveAll(n => n.WishId == wishId && n.Text == conflict.Text);
        Notes.Add(new Note(conflict.Text, wishId));

        if (Notes.Count > MostNotes)
        {
            Notes.RemoveAt(0);
        }

        Out.Add(new Save.OfAsk(Asks[at]));
        IsStale = true;
        Touch();
        return true;
    }

    // ---- The team ----

    /// <summary>The team that a form describes, or a refusal that says what to change.</summary>
    /// <param name="today">The day for the person who sent the form: a plan starts near it.</param>
    public Team FromForm(TeamForm form, DateOnly today)
    {
        if (form.V != null && form.V != TeamVersion)
        {
            throw new Refused("The team was changed on another page meanwhile. Close the form and open it again.");
        }

        var name = OneLine(form.Name);
        var people = new List<Person>();

        foreach (var row in form.People ?? [])
        {
            var personName = OneLine(row.Name);

            if (personName.Length == 0)
            {
                continue;
            }

            var known = Team.People.FirstOrDefault(p => p.Id == row.Id);

            // On the example, a name typed over an invented nurse's is somebody new: the nurse's invented wishes are not theirs
            if (known != null && IsExample && Sample.IsInvented(known.Id) && known.Name != personName)
            {
                known = null;
            }

            var id = known != null && people.All(p => p.Id != known.Id) ? known.Id : Stored.NewId();
            var hours = HoursOffered.Contains(row.Hours) ? row.Hours : Labour.MostHoursAWeek;
            people.Add(new Person(id, personName, row.HasSkill ? [Sample.Charge] : [], hours));
        }

        var (weekday, weekend) = (ToCover(form.Weekday), ToCover(form.Weekend));
        var (start, days) = (Team.Start, Team.Days);

        // The days of a plan are chosen once, on the example, and stay with the team: wishes and trades name them
        if (IsExample)
        {
            days = form.Weeks == 4 ? 28 : 14;
            var (first, last) = StartRange(today);

            if (!DateOnly.TryParseExact(form.Start ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out start) || start < first || start > last)
            {
                throw new Refused($"A plan can start from {Words.Day(first)} to {Words.Day(last)}. Pick a day in between.");
            }
        }

        var most = IsExample ? Busy.MostPeopleOnExample : Team.MostPeople;

        return name.Length == 0 ? throw new Refused("The team needs a name.")
            : people.Count < 2 ? throw new Refused("A team needs at least two people.")
            : people.Count > most ? throw new Refused(IsExample
                ? string.Create(CultureInfo.InvariantCulture, $"The example holds {most} people. Save it as your team first: a saved team holds {Team.MostPeople}.")
                : string.Create(CultureInfo.InvariantCulture, $"A team holds {most} people."))
            : people.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() < people.Count ? throw new Refused("Two people have the same name. Add an initial to one.")
            : new[] { weekday, weekend }.Any(c => c.Early + c.Late + c.Night > people.Count) ? throw new Refused("A day needs more people than the team has. Lower the cover.")
            : weekday.Early + weekday.Late + weekday.Night == 0 ? throw new Refused("Weekdays need at least one person on a shift.")
            : new Team(name, start, days, people, weekday, weekend, form.NeedsSkill ? [new SkillNeed(Sample.Charge, 1)] : []);
    }

    /// <summary>The first and the last day a new plan can start on.</summary>
    public static (DateOnly First, DateOnly Last) StartRange(DateOnly today) => (today.AddDays(-7), today.AddDays(120));

    private static Cover ToCover(int[]? counts) => counts is { Length: 3 } ? new Cover(Math.Clamp(counts[0], 0, Team.MostPeople), Math.Clamp(counts[1], 0, Team.MostPeople), Math.Clamp(counts[2], 0, Team.MostPeople)) : new Cover(0, 0, 0);

    /// <summary>What somebody typed as a name: one line, without signs that are not part of a name, no longer than the longest.</summary>
    public static string OneLine(string? typed)
    {
        var line = Regex.Replace(typed ?? "", @"[\p{C}\s]+", " ").Trim();
        return line.Length <= Team.LongestName ? line : line[..Team.LongestName].Trim();
    }

    /// <summary>Whether two teams differ in nothing but names: the same people in the same order with the same hours and skills, the same cover and the same days.</summary>
    public static bool IsSameButNames(Team a, Team b) =>
        a.Start == b.Start && a.Days == b.Days && a.Weekday == b.Weekday && a.Weekend == b.Weekend && a.Needs.SequenceEqual(b.Needs) && a.People.Count == b.People.Count
        && a.People.Zip(b.People).All(pair => pair.First.Id == pair.Second.Id && pair.First.WeeklyHours == pair.Second.WeeklyHours && pair.First.Skills.SequenceEqual(pair.Second.Skills, StringComparer.Ordinal));

    /// <summary>
    /// The manager changed the team. A corrected name changes nothing else: the plan, Undo, the wishes and the notes stay, and nothing is solved.
    /// Any other change keeps each person's row by their id as far as the days go, keeps Undo the same way, and asks for a solve from that plan.
    /// </summary>
    /// <returns>Whether the plan has to be solved again.</returns>
    public bool ChangeTeam(Team team)
    {
        var before = Team;
        var isNamesOnly = IsSameButNames(before, team);

        if (isNamesOnly && before.Name == team.Name && before.People.Zip(team.People).All(pair => pair.First.Name == pair.Second.Name))
        {
            return false;
        }

        (Team, TeamVersion) = (team, Stored.Fingerprint(JsonSerializer.Serialize(team)));

        if (isNamesOnly)
        {
            Touch(keepsConflict: true);
            return false;
        }

        Rows = Carry(before, Rows, team);
        var steps = Undo.Select(s => s with { Rows = Carry(before, s.Rows, team), Held = Carry(before, s.Held, team) }).ToList();
        Undo.Clear();
        Undo.AddRange(steps);
        var held = Carry(before, [.. Held], team);
        Held.Clear();
        Held.UnionWith(held);
        Recent.Clear();
        // A note quotes a day and its numbers as they were for the team before
        Notes.Clear();

        foreach (var gone in Asks.Where(a => a.Wish.WhyNot(team) != null).ToList())
        {
            Asks.Remove(gone);
            Out.Add(new Save.Gone(gone.Wish.Id));
        }

        foreach (var left in Claims.Keys.Where(id => team.People.All(p => p.Id != id)).ToList())
        {
            Claims.Remove(left);
            Out.Add(new Save.OfClaim(left, null));
        }

        foreach (var trade in Trades.Where(t => team.People.All(p => p.Id != t.From) || team.People.All(p => p.Id != t.To)).ToList())
        {
            Forget(trade);
        }

        IsStale = true;
        Touch();
        return true;
    }

    /// <summary>A plan for a team whose people or days changed: each person keeps their row by their id, as far as the days go.</summary>
    public static sbyte[][] Carry(Team from, sbyte[][] rows, Team to)
    {
        var carried = new sbyte[to.People.Count][];

        for (var p = 0; p < to.People.Count; p++)
        {
            carried[p] = new sbyte[to.Days];
            Array.Fill(carried[p], Model.Off);
            var was = from.People.ToList().FindIndex(x => x.Id == to.People[p].Id);

            for (var d = 0; was >= 0 && d < to.Days; d++)
            {
                var day = from.DayOf(to.Date(d));
                carried[p][d] = day < 0 ? Model.Off : rows[was][day];
            }
        }

        return carried;
    }

    /// <summary>Cells of a plan, as person * days + day, for a team whose people or days changed.</summary>
    public static int[] Carry(Team from, int[] cells, Team to)
    {
        var carried = new List<int>();

        foreach (var cell in cells)
        {
            var (p, d) = (cell / from.Days, cell % from.Days);
            var person = p < from.People.Count ? to.People.ToList().FindIndex(x => x.Id == from.People[p].Id) : -1;
            var day = to.DayOf(from.Date(d));

            if (person >= 0 && day >= 0)
            {
                carried.Add(person * to.Days + day);
            }
        }

        return [.. carried];
    }

    // ---- Leaving ----

    /// <summary>Takes out what belongs to somebody who deleted their data at a moment: their name, their wishes and their trades from before then. The plan stays: it is the team's.</summary>
    /// <returns>True when the team was theirs, and so is gone whole. Otherwise false, with the board as it is without them.</returns>
    public bool Without(string userId, DateTimeOffset at)
    {
        if (OwnerId == userId && Since <= at)
        {
            return true;
        }

        var theirs = Asks.Where(a => a.ByUser == userId && a.At <= at).ToList();
        Asks.RemoveAll(theirs.Contains);
        Out.AddRange(theirs.Select(a => new Save.Gone(a.Wish.Id)));
        // A note about a settled conflict quotes a wish: with the wish gone, the note goes too
        Notes.RemoveAll(n => theirs.Any(a => a.Wish.Id == n.WishId));
        var names = Claims.Where(c => c.Value == userId).Select(c => c.Key).ToList();

        foreach (var personId in names)
        {
            Claims.Remove(personId);
        }

        // A trade is between two people who said who they are: it goes with either one's data, and with either one's name
        var trades = Trades.Where(t => ((t.ByUser == userId || t.OtherUser == userId) && t.At <= at) || names.Contains(t.From) || names.Contains(t.To)).ToList();

        foreach (var trade in trades)
        {
            Forget(trade);
        }

        if (theirs.Count + trades.Count + names.Count > 0)
        {
            // The manager's page says that the plan is out of date when a wish that was in it is gone
            IsStale |= theirs.Any(a => a.State == "taken");
            Touch();
        }

        return false;
    }

    /// <summary>A copy of this board for saving it as a team of somebody's own, with nothing of the example's in it: every wish has a new id and no words, a conflict and the notes name the new ids, and the example's own note is left out.</summary>
    public Board ForSaving(string teamId, string userId, DateTimeOffset now)
    {
        var ids = Asks.ToDictionary(a => a.Wish.Id, _ => Stored.NewId(), StringComparer.Ordinal);
        // The example's wishes become the new manager's own rules
        var asks = Asks.Where(a => a.State == "taken").Select(a => new Ask(a.Wish with { Id = ids[a.Wish.Id] }, "taken", null, userId, null, now));
        var saved = new Board(Team, Model.Copy(Rows), asks) { Id = teamId, OwnerId = userId, Since = now, Made = Made, IsStale = IsStale, IsMoved = IsMoved };
        saved.Held.UnionWith(Held);
        saved.Notes.AddRange(Notes.Where(n => !n.IsInvented && saved.AskOf(ids.GetValueOrDefault(n.WishId)) != null).Select(n => n with { WishId = ids[n.WishId] }));

        if (Conflict is { } conflict && conflict.WishIds.Concat(conflict.Fixes.Select(f => f.WishId)).All(id => saved.AskOf(ids.GetValueOrDefault(id)) != null))
        {
            saved.Conflict = conflict with { WishIds = [.. conflict.WishIds.Select(id => ids[id])], Fixes = [.. conflict.Fixes.Select(f => f with { WishId = ids[f.WishId] })] };
        }

        return saved;
    }

    /// <summary>The example ward as each visitor first meets it.</summary>
    /// <param name="settled">What the page says about the conflict that the ward's manager settled.</param>
    public static Board Example(string userId, Team team, Solved solved, string settled, DateTimeOffset now)
    {
        var wishes = Sample.Wishes(team);
        var asked = Sample.AsAsked(team);
        // Marcus and Julia's rule is the manager's own. Every other wish came from the person it is about
        var asks = asked.Select((a, i) => new Ask(wishes[i], "taken", a.Wish.Kind == WishKind.NotTogether ? null : a.Wish.Person, "", a.Words, now));
        var board = new Board(team, Model.Copy(solved.Rows), asks) { Id = "", OwnerId = userId, Since = now, IsExample = true, Made = new Made(solved.Tries, solved.Milliseconds, solved.Seed, solved.HitTimeLimit) };
        board.Notes.Add(new Note(settled, Sample.Softened, IsInvented: true));
        return board;
    }
}
