/// <summary>Who may do what on a board, and what each page is sent: the decisions that used to be reachable only through a running app.</summary>
public class BoardTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private const string Boss = "boss";

    /// <summary>A saved team of people a, b, c and so on with one early a day, where user "u-a" picked A, "u-b" picked B and so on for the first <paramref name="picked"/>.</summary>
    private static Board Team(int people, int days, string[] lines, int picked = 0, Cover? cover = null, params Ask[] asks)
    {
        var team = Some.Team(people, days, cover ?? new Cover(1, 0, 0));
        var board = new Board(team, Some.Rows(new Model(team, []), lines), asks) { Id = "team", OwnerId = Boss, Since = Now };

        for (var p = 0; p < picked; p++)
        {
            board.Claims[team.People[p].Id] = $"u-{team.People[p].Id}";
        }

        return board;
    }

    private static Ask Taken(Wish wish, string? by = null) => new(wish, "taken", by, by == null ? Boss : $"u-{by}", null, Now);

    private static Reader As(Board board, string userId) => board.ReaderOf(userId, null);

    private static JsonElement View(Board board, string userId, (int Person, int Day)? open = null) =>
        JsonSerializer.SerializeToElement(Views.Build(board, new Seat { UserId = userId, Open = open }, false, false, Some.Monday), Web);

    private static string Refusal(Action act) => Assert.Throws<Refused>(act).Message;

    // ---- What a page is sent ----

    [Fact]
    public void ATeamMemberIsSentTheirOwnHoursAndFairSharesAndNobodyElses()
    {
        // B must not work nights, so B's fair share of nights is none: that number would tell everybody
        var board = Team(3, 7, ["E------", "-E-----", "--E----"], picked: 2, cover: new Cover(1, 0, 1), Taken(Some.Wish(WishKind.NoShift, "b", shift: Shift.Night)));
        var people = View(board, "u-a").GetProperty("people");
        Assert.Equal(40, people[0].GetProperty("hours").GetDouble());
        Assert.Equal(JsonValueKind.Number, people[0].GetProperty("fairNights").ValueKind);

        foreach (var other in new[] { people[1], people[2] })
        {
            Assert.Equal(JsonValueKind.Null, other.GetProperty("hours").ValueKind);
            Assert.Equal(JsonValueKind.Null, other.GetProperty("fairNights").ValueKind);
            Assert.Equal(JsonValueKind.Null, other.GetProperty("fairWeekends").ValueKind);
        }

        // Somebody with the link who picked no name gets nobody's
        Assert.All(View(board, "stranger").GetProperty("people").EnumerateArray(), p => Assert.Equal(JsonValueKind.Null, p.GetProperty("hours").ValueKind));
        // The manager gets everybody's, and B's share of nights is 0
        var all = View(board, Boss).GetProperty("people");
        Assert.Equal(0, all[1].GetProperty("fairNights").GetDouble());
        Assert.Equal(40, all[2].GetProperty("hours").GetDouble());
        // The range of nights on a member's page counts everybody, so nobody is seen to be left out of it
        Assert.Equal(View(board, Boss).GetProperty("fair").GetProperty("hours").ToString(), View(board, "u-a").GetProperty("fair").GetProperty("hours").ToString());
    }

    [Fact]
    public void ARuleYourManagerSetIsSaidOnlyOfTheManagersRuleAndAColleaguesWishIsLeftOut()
    {
        // A and B share Monday's early. The manager would rather have A on lates, and B would like A's shifts
        var managers = Some.Wish(WishKind.PreferShift, "a", isMust: false, shift: Shift.Late, id: "managers");
        var colleagues = Some.Wish(WishKind.Together, "b", isMust: false, other: "a", id: "colleagues");
        var board = Team(3, 2, ["E-", "E-", "--"], picked: 2, cover: new Cover(2, 0, 0), Taken(managers), Taken(colleagues, by: "b"));
        var sent = View(board, "u-a", (0, 0)).GetProperty("open").GetProperty("reasons").EnumerateArray().ToList();
        var reasons = sent.Select(r => r.GetProperty("text").GetString()!).ToList();
        var hidden = Assert.Single(sent, r => r.GetProperty("text").GetString() == "A rule your manager set"); // wording: the claim under test is who the sentence is said of
        // Its points are the manager's rule alone: B's wish is in no line and in no sum
        Assert.Equal(Weights.Prefer, hidden.GetProperty("points").GetDouble());
        Assert.DoesNotContain(reasons, r => r.Contains("same shifts", StringComparison.Ordinal));
        // The manager reads both, in full
        var all = View(board, Boss, (0, 0)).GetProperty("open").GetProperty("reasons").EnumerateArray().Select(r => r.GetProperty("text").GetString()!).ToList();
        Assert.Contains(all, r => r.StartsWith(managers.Say(board.Team), StringComparison.Ordinal));
        Assert.Contains(all, r => r.StartsWith(colleagues.Say(board.Team), StringComparison.Ordinal));
    }

    [Fact]
    public void ATeamMemberGetsTheOthersInOrderWithoutPointsOrReasons()
    {
        // C would rather be off on Monday, which is what makes C cost more; B is over their hours with it
        var board = Team(3, 7, ["E------", "-EEEEEE", "-------"], picked: 1, cover: new Cover(1, 0, 0), Taken(Some.Wish(WishKind.DaysOff, "c", isMust: false, from: 0), by: "c"));
        var others = View(board, "u-a", (0, 0)).GetProperty("open").GetProperty("others").EnumerateArray().ToList();
        Assert.Equal(2, others.Count);
        var (allowed, blocked) = (others.Single(o => o.GetProperty("ok").GetBoolean()), others.Single(o => !o.GetProperty("ok").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, allowed.GetProperty("points").ValueKind);
        Assert.Equal(0, allowed.GetProperty("why").GetArrayLength());
        // Why B can't is said without B's contract hours
        Assert.DoesNotContain("40", blocked.GetProperty("why")[0].GetString(), StringComparison.Ordinal);
        // The manager gets the points and the reason
        var forManager = View(board, Boss, (0, 0)).GetProperty("open").GetProperty("others").EnumerateArray().Single(o => o.GetProperty("ok").GetBoolean());
        Assert.Equal(Weights.DayOff, forManager.GetProperty("points").GetDouble(), 6);
        Assert.NotEqual(0, forManager.GetProperty("why").GetArrayLength());
    }

    // ---- Names ----

    [Fact]
    public void TheManagerFreesANameAndItsTradesGoWithIt()
    {
        var board = Team(3, 2, ["E-", "-E", "--"], picked: 2);
        board.TradeAsk(As(board, "u-a"), "u-a", 0, 1, 1, Now);
        Assert.Single(board.Trades);
        Refusal(() => board.Claim("someone", "a"));
        // A team member can let go only of their own name, whatever name they send
        Assert.True(board.Release("u-b", "a"));
        Assert.True(board.Claims.ContainsKey("a"));
        Assert.False(board.Claims.ContainsKey("b"));
        Assert.Empty(board.Trades);
        Assert.True(board.Release(Boss, "a"));
        board.Claim("someone", "a");
        Assert.Equal("someone", board.Claims["a"]);
        Assert.Contains(board.Out, s => s is Save.OfClaim { PersonId: "a", UserId: null });
    }

    [Fact]
    public void AWishIsTakenOnlyFromTheNameItWasWrittenFor()
    {
        var board = Team(3, 7, ["E------", "-E-----", "--E----"], picked: 2);
        var asA = As(board, "u-a");
        var draft = board.ToDraft(asA, "no tuesdays", [new HeardRule("NoWeekday", "me", "", "Tuesday", "", "", "", 0, true)], false, "no rule");
        Assert.Equal("ready", draft.State);
        // The same user lets go of A and picks C before confirming: the sentence about A is not theirs to send
        board.Release("u-a", null);
        board.Claim("u-a", "c");
        Refusal(() => board.Confirm(As(board, "u-a"), "u-a", draft, [true], null, Now));
        Assert.Empty(board.Asks);
        // As the name it was written for, it is taken, and waits for the manager
        board.Release("u-a", null);
        board.Claim("u-a", "a");
        Assert.False(board.Confirm(As(board, "u-a"), "u-a", draft, [true], null, Now));
        Assert.Single(board.Asks, a => a.State == "waiting" && a.By == "a" && a.Wish.Person == "a");
    }

    [Fact]
    public void ARuleTheManagerSetDoesNotShowThroughThatIsAWishAlready()
    {
        var hidden = Some.Wish(WishKind.NoShift, "a", shift: Shift.Night, id: "hidden");
        var board = Team(3, 7, ["E------", "-E-----", "--E----"], picked: 1, null, Taken(hidden));
        HeardRule[] same = [new("NoShift", "me", "", "", "night", "", "", 0, true)];
        // A asks for what the manager already set about them. A can't read that rule, so A's own wish is taken like any other
        var draft = board.ToDraft(As(board, "u-a"), "no nights", same, false, "no rule");
        Assert.Equal("ready", draft.State);
        Assert.Null(draft.WhyNot);
        board.Confirm(As(board, "u-a"), "u-a", draft, [true], "no nights", Now);
        // A second time it is their own wish that is there already. The manager is told of a wish they can read
        Assert.Equal("refused", board.ToDraft(As(board, "u-a"), "no nights", same, false, "no rule").State);
        Assert.Equal("refused", board.ToDraft(As(board, Boss), "a no nights", [same[0] with { Person = "A" }], false, "no rule").State);
    }

    [Fact]
    public void TheSameWishIsNotInThePlanTwice()
    {
        var must = Some.Wish(WishKind.NoShift, "a", shift: Shift.Night, id: "must");
        var board = Team(3, 7, ["E------", "-E-----", "--E----"], 0, null, Taken(must));
        var manager = As(board, Boss);
        // Written as a wish it is another wish. Switched to must before confirming, it is the one that is there
        var draft = board.ToDraft(manager, "a rather no nights", [new HeardRule("NoShift", "A", "", "", "night", "", "", 0, false)], false, "no rule");
        Assert.Equal("ready", draft.State);
        Refusal(() => board.Confirm(manager, Boss, draft, [true], null, Now));
        Assert.Single(board.Asks);
        // Taken as a wish, it can't be switched into the must either
        Assert.True(board.Confirm(manager, Boss, draft, [false], null, Now));
        Refusal(() => board.Decide(manager, Boss, draft.Wishes[0].Id, "must"));
        Assert.Single(board.Asks, a => a.Wish.IsMust);
    }

    // ---- Trades ----

    [Fact]
    public void AnAgreedTradeIsForTheShiftsItNamesAndIsVoidWhenEitherChanged()
    {
        // A's early on Monday for B's early on Tuesday; C is free
        var board = Team(3, 3, ["E--", "-E-", "---"], picked: 2, cover: new Cover(1, 1, 0));
        board.TradeAsk(As(board, "u-a"), "u-a", 0, 1, 1, Now);
        var trade = board.Trades.Single();
        Assert.Equal((Some.Monday, Shift.Early, Some.Monday.AddDays(1), Shift.Early), (trade.FromDate, trade.FromShift, trade.ToDate, trade.ToShift));
        board.TradeStep(As(board, "u-b"), "u-b", "agree", trade.Id, Now.AddMinutes(1));
        Assert.Equal(("agreed", Now.AddMinutes(1)), (board.Trades.Single().State, board.Trades.Single().AgreedAt));
        // The plan changes under it: A's Monday is now a late. Both agreed to trade an early
        var late = Some.Rows(board.Model, "L--", "-E-", "---");
        board.Put(new Solved(late, [], 0, 1, 1, false, 1), null);
        Assert.Empty(board.Trades);
        Assert.Contains(board.Out, s => s is Save.Gone gone && gone.Id == trade.Id);
    }

    [Fact]
    public void ATradeThatAMoveMadeImpossibleIsHiddenAndComesBackWithUndo()
    {
        var board = Team(3, 3, ["E--", "-E-", "---"], picked: 2, cover: new Cover(1, 1, 0));
        board.TradeAsk(As(board, "u-a"), "u-a", 0, 1, 1, Now);
        var id = board.Trades.Single().Id;
        board.TradeStep(As(board, "u-b"), "u-b", "agree", id, Now);
        // The manager moves A's Monday early to C by mistake
        Assert.True(board.Drop(0, 0, 2, 0));
        Assert.False(board.IsPossible(board.Trades.Single()));
        Assert.Equal(0, View(board, Boss).GetProperty("trades").GetArrayLength());
        Refusal(() => board.TradeStep(As(board, Boss), Boss, "approve", id, Now));
        Assert.True(board.UndoLast());
        Assert.Equal(1, View(board, Boss).GetProperty("trades").GetArrayLength());
        Assert.True(board.TradeStep(As(board, Boss), Boss, "approve", id, Now));
        Assert.Equal(((sbyte)Shift.Early, (sbyte)Shift.Early), (board.Rows[0][1], board.Rows[1][0]));
        Assert.Empty(board.Trades);
    }

    [Fact]
    public void ATradeIsAskedOnlyOfSomebodyWhoCanAnswerAndOnlyOnThePlanThePageShowed()
    {
        var board = Team(3, 3, ["E--", "-E-", "--E"], picked: 2, cover: new Cover(1, 1, 0));
        // C has not picked their name
        Refusal(() => board.TradeAsk(As(board, "u-a"), "u-a", 0, 2, 2, Now));
        var offered = View(board, "u-a", (0, 0)).GetProperty("open").GetProperty("trades").EnumerateArray().Select(t => t.GetProperty("p").GetInt32()).ToList();
        Assert.Equal([1], offered.Distinct());
        // Nobody else can agree for B, and a team member can't approve
        board.TradeAsk(As(board, "u-a"), "u-a", 0, 1, 1, Now);
        var id = board.Trades.Single().Id;
        board.TradeStep(As(board, "u-a"), "u-a", "agree", id, Now);
        Assert.Equal("asked", board.Trades.Single().State);
        board.TradeStep(As(board, "u-b"), "u-b", "agree", id, Now);
        board.TradeStep(As(board, "u-b"), "u-b", "approve", id, Now);
        Assert.Single(board.Trades);
        // A press made on an earlier plan is refused
        var epoch = board.Epoch;
        board.Drop(2, 2, 2, 0);
        Refusal(() => board.Current(epoch));
        board.Current(board.Epoch);
    }

    // ---- The team ----

    private static TeamForm Form(Board board, Func<Person, string>? name = null, int[]? weekday = null, string? start = null, string? v = null) =>
        new(board.Team.Name, [.. board.Team.People.Select(p => new PersonForm(p.Id, name?.Invoke(p) ?? p.Name, p.WeeklyHours, p.Skills.Length > 0))],
            weekday ?? [board.Team.Weekday.Early, board.Team.Weekday.Late, board.Team.Weekday.Night], [board.Team.Weekend.Early, board.Team.Weekend.Late, board.Team.Weekend.Night],
            board.Team.Needs.Count > 0, start ?? board.Team.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), board.Team.Days / 7, v ?? board.TeamVersion);

    [Fact]
    public void ACorrectedNameKeepsThePlanUndoTheWishesAndTheNotes()
    {
        var must = Some.Wish(WishKind.NoShift, "a", shift: Shift.Night, id: "must");
        var board = Team(3, 7, ["E------", "-E-----", "--E----"], picked: 1, null, Taken(must));
        board.Drop(0, 0, 0, 3);
        board.Notes.Add(new Note("A day that could not be filled.", "must"));
        var (rows, epoch) = (board.Rows, board.Epoch);
        var corrected = board.FromForm(Form(board, p => p.Id == "a" ? "Ann" : p.Name), Some.Monday);
        Assert.False(board.ChangeTeam(corrected));
        Assert.Same(rows, board.Rows);
        Assert.Single(board.Undo);
        Assert.Single(board.Asks);
        Assert.False(board.IsStale);
        Assert.True(board.Claims.ContainsKey("a"));
        // What the page shows is written with the name as it is now
        Assert.StartsWith("Ann ", View(board, Boss).GetProperty("notes")[0].GetProperty("fix").GetString(), StringComparison.Ordinal);
        Assert.True(board.Epoch > epoch);
        // A form that changes nothing changes nothing
        var again = board.Epoch;
        Assert.False(board.ChangeTeam(board.FromForm(Form(board), Some.Monday)));
        Assert.Equal(again, board.Epoch);
    }

    [Fact]
    public void AnyOtherChangeCarriesThePlanAndUndoAndAsksForASolve()
    {
        var board = Team(3, 7, ["E------", "-E-----", "--E----"], picked: 3);
        board.Drop(0, 0, 0, 3);
        board.Notes.Add(new Note("About the team before.", "gone"));
        var form = Form(board, weekday: [1, 1, 0]);
        form.People!.RemoveAt(1);
        Assert.True(board.ChangeTeam(board.FromForm(form, Some.Monday)));
        Assert.True(board.IsStale);
        // A keeps the row with the moved shift, C theirs, and B is gone with their name's claim
        Assert.Equal(["---E---", "--E----"], board.Rows.Select(r => string.Concat(r.Select(k => k < 0 ? '-' : "ELN"[k]))));
        Assert.Equal(["a", "c"], board.Claims.Keys.Order(StringComparer.Ordinal));
        Assert.Empty(board.Notes);
        // Undo still takes the move back, on the team as it is now
        Assert.True(board.UndoLast());
        Assert.Equal(["E------", "--E----"], board.Rows.Select(r => string.Concat(r.Select(k => k < 0 ? '-' : "ELN"[k]))));
    }

    [Fact]
    public void AFormOpenedOnATeamThatHasChangedSinceIsRefused()
    {
        var board = Team(3, 7, ["E------", "-E-----", "--E----"]);
        var opened = Form(board, p => p.Id == "a" ? "Ann" : p.Name);
        // Another page adds a person and saves first
        var other = Form(board);
        other.People!.Add(new PersonForm(null, "Dee", 40, false));
        board.ChangeTeam(board.FromForm(other, Some.Monday));
        Refusal(() => board.FromForm(opened, Some.Monday));
        Assert.Equal(4, board.Team.People.Count);
    }

    private static Board Example() => Board.Example("visitor", Some.Ward().Model.Team, Some.Ward().Solved, "The second Saturday could not be filled.", Now);

    [Fact]
    public void ANameTypedOverAnInventedNurseIsANewPersonWithoutTheNursesWishes()
    {
        var board = Example();
        Assert.Contains(board.Asks, a => a.Wish.Person == "hannah");
        board.ChangeTeam(board.FromForm(Form(board, p => p.Id == "hannah" ? "Pia Salo" : p.Name), Some.Monday));
        var pia = board.Team.People.Single(p => p.Name == "Pia Salo");
        Assert.NotEqual("hannah", pia.Id);
        Assert.DoesNotContain(board.Asks, a => a.Wish.Person is "hannah" || a.Wish.Person == pia.Id);
        // The example's own note is about the ward as it was
        Assert.Empty(board.Notes);
    }

    [Fact]
    public void TheExampleRefusesADayItDoesNotTakeAndMorePeopleThanItHolds()
    {
        var board = Example();
        var (first, last) = Board.StartRange(Some.Monday);
        Assert.Contains(Words.Day(last), Refusal(() => board.FromForm(Form(board, start: "2028-06-01"), Some.Monday)), StringComparison.Ordinal);
        Assert.Equal(first, board.FromForm(Form(board, start: first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), Some.Monday).Start);
        var crowd = Form(board);
        crowd.People!.AddRange(Enumerable.Range(0, Busy.MostPeopleOnExample).Select(i => new PersonForm(null, $"Extra {i}", 40, false)));
        Refusal(() => board.FromForm(crowd, Some.Monday));
    }

    [Fact]
    public void ATeamOfOnesOwnStartsWithoutTheExamplesNoteIdsOrWords()
    {
        var board = Example();
        var softened = board.AskOf(Sample.Softened)!.Wish;
        board.Conflict = new Conflict(true, "Open.", [Sample.Softened, "w10"], 12, [new Fix("w10", "softer", 1)], "");
        var saved = board.ForSaving("newteam", "visitor", Now.AddHours(1));
        Assert.Equal(("newteam", "visitor", false), (saved.Id, saved.OwnerId, saved.IsExample));
        Assert.Empty(saved.Notes);
        Assert.Equal(board.Asks.Count, saved.Asks.Count);
        Assert.Empty(saved.Asks.Select(a => a.Wish.Id).Intersect(board.Asks.Select(a => a.Wish.Id)));
        Assert.All(saved.Asks, a => Assert.Equal((null, null, "visitor", "taken"), (a.Words, a.By, a.ByUser, a.State)));
        // The same rules, and an open conflict names them by their new ids
        Assert.Contains(saved.Asks, a => a.Wish with { Id = "" } == softened with { Id = "" });
        Assert.All(saved.Conflict!.WishIds.Concat(saved.Conflict.Fixes.Select(f => f.WishId)), id => Assert.NotNull(saved.AskOf(id)));
        Assert.Equal(board.Rows.SelectMany(r => r), saved.Rows.SelectMany(r => r));
        // A note the visitor made by settling a conflict of their own goes along, for the wish under its new id
        board.Notes.Add(new Note("Their own.", "w10"));
        Assert.Equal("Their own.", Assert.Single(board.ForSaving("t2", "visitor", Now).Notes).Text);
    }

    // ---- The plan ----

    [Fact]
    public void ASolveIsOneStepOfUndoAndAChangedWishClearsTheConflict()
    {
        var must = Some.Wish(WishKind.NoShift, "a", shift: Shift.Night, id: "must");
        var board = Team(3, 3, ["E--", "-E-", "--E"], picked: 1, null, Taken(must), new Ask(Some.Wish(WishKind.DaysOff, "a", from: 2, id: "mine"), "taken", "a", "u-a", null, Now));
        board.Drop(0, 0, 2, 0);
        var moved = board.Rows;
        var solved = Some.Rows(board.Model, "-E-", "E--", "--E");
        board.Put(new Solved(solved, [], 0, 10, 1, false, 1), new Conflict(false, "Nothing complete.", [], 0, [new Fix("must", "softer", 1)], ""));
        Assert.False(board.IsMoved);
        Assert.False(board.IsStale);
        Assert.NotNull(board.Conflict);
        // A team member takes their wish back: what the conflict said was counted with it
        Assert.False(board.Decide(As(board, "u-a"), "u-a", "mine", "remove"));
        Assert.Null(board.Conflict);
        Assert.True(board.IsStale);
        // Undo puts back the plan from before the solve, hand-made move and all, and one more takes the move back
        Assert.True(board.UndoLast());
        Assert.Same(moved, board.Rows);
        Assert.True(board.IsMoved);
        Assert.True(board.UndoLast());
        Assert.Equal((sbyte)Shift.Early, board.Rows[0][0]);
        Assert.False(board.UndoLast());
    }

    [Fact]
    public void EveryRuleHoldsOnlyWhileACheckOfTheWholePlanFindsNothing()
    {
        var board = Team(3, 3, ["E--", "-E-", "--E"]);
        Assert.Equal(0, View(board, Boss).GetProperty("broken").GetInt32());
        // A drop is done whatever it breaks, and the board counts what the whole plan breaks afterwards
        board.Drop(0, 0, 0, 1);
        Assert.Equal(board.Model.Check(board.Rows).Count, View(board, Boss).GetProperty("broken").GetInt32());
        Assert.NotEmpty(board.Breaks);
        board.UndoLast();
        Assert.Empty(board.Breaks);
    }

    [Fact]
    public void WhoDeletedTheirDataLeavesWithTheirNameWishesNotesAndTrades()
    {
        var mine = new Ask(Some.Wish(WishKind.NoShift, "a", shift: Shift.Night, id: "mine"), "taken", "a", "u-a", "no nights", Now);
        var board = Team(3, 3, ["E--", "-E-", "--E"], picked: 2, new Cover(1, 1, 0), mine);
        board.Notes.Add(new Note("Settled.", "mine"));
        // B asked A for a trade: it is B's row, and it goes with A's name
        board.TradeAsk(As(board, "u-b"), "u-b", 1, 0, 0, Now);
        var rows = board.Rows;
        board.Out.Clear();
        Assert.False(board.Without("u-a", Now.AddMinutes(1)));
        Assert.Empty(board.Asks);
        Assert.Empty(board.Notes);
        Assert.Empty(board.Trades);
        Assert.Equal(["b"], board.Claims.Keys);
        Assert.Same(rows, board.Rows);
        Assert.True(board.IsStale);
        Assert.Equal(2, board.Out.Count(s => s is Save.Gone));
        // What began after the deletion stays, and the owner's deletion takes the whole team
        board.Claim("u-a", "a");
        var later = new Ask(Some.Wish(WishKind.NoShift, "a", shift: Shift.Late, id: "later"), "waiting", "a", "u-a", null, Now.AddMinutes(5));
        board.Asks.Add(later);
        board.Without("u-a", Now.AddMinutes(1));
        Assert.Contains(later, board.Asks);
        Assert.True(board.Without(Boss, Now.AddMinutes(1)));
    }
}
