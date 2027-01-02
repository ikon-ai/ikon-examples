public class SolverTests
{
    [Fact]
    public void TheWardGetsAPlanThatKeepsEveryRule()
    {
        var (model, solved) = Some.Ward();
        Assert.Empty(solved.Breaks.Select(b => b.Text));
        Assert.Empty(model.Check(solved.Rows));
        Assert.False(solved.HitTimeLimit);
    }

    [Fact]
    public void TheSameSeedGivesTheSamePlan()
    {
        var (model, _) = Some.Ward();
        var (first, second) = (Solver.Solve(model, seed: 3, Some.FewTries), Solver.Solve(model, seed: 3, Some.FewTries));
        Assert.Equal(first.Rows.SelectMany(r => r), second.Rows.SelectMany(r => r));
        Assert.Equal(Some.FewTries, second.Tries);
    }

    [Theory]
    [InlineData(null)]
    // With so few tries the search has hardly begun, and the last pass alone has to bring the plan there
    [InlineData(300)]
    public void NoSingleReplacementMakesAPlanBetter(int? tries)
    {
        var (model, solved) = Some.Ward();
        var rows = tries == null ? solved.Rows : Solver.Solve(model, tries: tries).Rows;

        for (var p = 0; p < model.People; p++)
        {
            for (var d = 0; d < model.Days; d++)
            {
                Assert.DoesNotContain(Explain.Cell(model, rows, p, d).Others, c => c.IsAllowed && c.Points < -1e-6);
            }
        }
    }

    [Fact]
    public void WhenThereAreTooFewPeopleItLeavesShiftsShortAndBreaksNoRuleAboutAPerson()
    {
        // Three places a day and three people who may each work five days a week
        var model = new Model(Some.Team(3, days: 7), []);
        var solved = Solver.Solve(model);
        Assert.NotEmpty(solved.Breaks);
        Assert.All(solved.Breaks, b => Assert.Equal(Rule.Cover, b.Rule));
        // Fifteen shifts are all that three people's hours allow, and it finds them all
        Assert.Equal(21 - 15, solved.Breaks.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AShiftGetsItsLeadEvenWhenLeadsAreScarce(int seed)
    {
        // Three shifts a day each need one of five leads, who may each work five days in seven: twenty-five lead shifts for twenty-one places
        var model = new Model(Some.Team(12, days: 7, cover: new Cover(3, 3, 2), leads: 5, leadsNeeded: 1), []);
        Assert.Empty(Solver.Solve(model, seed).Breaks.Select(b => b.Text));
    }

    [Fact]
    public void SolvingAgainAfterOneNewWishMovesFewPeople()
    {
        var (model, solved) = Some.Ward();
        var ben = model.PlaceOf("ben");
        var day = Enumerable.Range(0, model.Days).First(d => solved.Rows[ben][d] >= 0);
        var wishes = model.Wishes.Append(Some.Wish(WishKind.DaysOff, person: "ben", from: day, id: "new")).ToList();
        var again = Solver.Solve(new Model(model.Team, wishes, solved.Rows), tries: Some.FewTries);
        Assert.Empty(again.Breaks);
        Assert.Equal(Model.Off, again.Rows[ben][day]);
        var changed = Enumerable.Range(0, model.People).Sum(p => Enumerable.Range(0, model.Days).Count(d => again.Rows[p][d] != solved.Rows[p][d]));
        Assert.True(changed >= 1);
        // Without the plan before, the same wishes give a plan that differs from the old one in more cells
        var fresh = Solver.Solve(new Model(model.Team, wishes), tries: Some.FewTries);
        Assert.True(Enumerable.Range(0, model.People).Sum(p => Enumerable.Range(0, model.Days).Count(d => fresh.Rows[p][d] != solved.Rows[p][d])) > changed);
    }

    [Fact]
    public void NightsAndWeekendsAreSharedWithinOneOfTheFairShare()
    {
        var model = new Model(Some.Team(10, cover: new Cover(2, 2, 1)), []);
        var solved = Solver.Solve(model);
        Assert.Empty(solved.Breaks);

        for (var p = 0; p < model.People; p++)
        {
            var (nights, weekends, shifts, _) = model.Tally(solved.Rows[p]);
            Assert.InRange(nights - model.FairShare(p).Nights, -1, 1);
            Assert.InRange(weekends - model.FairShare(p).Weekends, -1, 1);
            Assert.InRange(shifts - model.FairShare(p).Shifts, -1, 1);
        }
    }

    [Fact]
    public void TwoShiftsOnePersonMustWorkAreBothGiven()
    {
        var (ward, _) = Some.Ward();
        // Wednesday, not Tuesday: Ben works no Tuesdays
        List<Wish> wishes = [.. ward.Wishes, Some.Wish(WishKind.WantShift, "ben", from: 0, shift: Shift.Early, id: "mon"), Some.Wish(WishKind.WantShift, "ben", from: 3, shift: Shift.Late, id: "thu")];
        var model = new Model(ward.Team, wishes);
        var solved = Solver.Solve(model, tries: Some.FewTries);
        Assert.Empty(solved.Breaks.Select(b => b.Text));
        var ben = model.PlaceOf("ben");
        Assert.Equal(((sbyte)Shift.Early, (sbyte)Shift.Late), (solved.Rows[ben][0], solved.Rows[ben][3]));
    }

    [Fact]
    public void AShiftSomebodyAlreadyHasBecomingAMustMovesNothing()
    {
        var (ward, solved) = Some.Ward();
        var daniel = ward.PlaceOf("daniel");
        var day = Enumerable.Range(0, ward.Days).Last(d => solved.Rows[daniel][d] >= 0);
        List<Wish> wishes = [.. ward.Wishes, Some.Wish(WishKind.WantShift, "daniel", from: day, shift: (Shift)solved.Rows[daniel][day], id: "keep")];
        var again = Solver.Solve(new Model(ward.Team, wishes, solved.Rows), tries: Some.FewTries);
        Assert.Empty(again.Breaks);
        Assert.Equal(solved.Rows.SelectMany(r => r), again.Rows.SelectMany(r => r));
    }

    [Fact]
    public void ACellTheManagerPlacedCostsMoreToChangeAndThePointsOnThePageAreWithoutThatPrice()
    {
        var team = Some.Team(2, days: 2, cover: new Cover(1, 0, 0));
        var before = Some.Rows(new Model(team, []), "E-", "-E");
        var model = new Model(team, [], before, held: [0]);
        var changed = Some.Rows(model, "-E", "E-");
        Assert.Equal(Weights.Held + Weights.Change, model.ChangeCost(0, changed[0]));
        Assert.Equal(2 * Weights.Change, model.ChangeCost(1, changed[1]));
        Assert.Equal(0, model.ChangeCost(0, before[0]));
        // What a plan pays on the page does not depend on the plan before, which is not kept when the team is opened again
        Assert.Equal(new Model(team, []).Cost(changed).Points, model.Cost(changed).Points);
    }

    [Fact]
    public void AtItsTimeLimitTheSolverStopsAndThePlanIsStillChecked()
    {
        var (model, _) = Some.Ward();
        // A clock that the test moves: 60 ms pass each time the solver looks at it
        var now = 0.0;
        var solved = Solver.Solve(model, tries: Some.FewTries, within: 100, elapsed: () => now += 60);
        Assert.True(solved.HitTimeLimit);
        Assert.True(solved.Tries < Some.FewTries);
        Assert.Equal(model.Check(solved.Rows).Select(b => b.Key), solved.Breaks.Select(b => b.Key));
        // Without a limit, no clock ends it
        Assert.False(Solver.Solve(model, tries: Some.FewTries, elapsed: () => now += 60_000).HitTimeLimit);
    }

    [Fact]
    public void AShiftSomebodyMustWorkAndCannotLeavesTheirOtherShiftsAlone()
    {
        var (ward, solved) = Some.Ward();
        // Ben works no Tuesdays, and now must work Tuesday's early: it can't be given
        List<Wish> wishes = [.. ward.Wishes, Some.Wish(WishKind.WantShift, "ben", from: 1, shift: Shift.Early, id: "cant")];
        var again = Solver.Solve(new Model(ward.Team, wishes, solved.Rows), tries: Some.FewTries);
        var ben = ward.PlaceOf("ben");
        Assert.Equal(solved.Rows[ben], again.Rows[ben]);
        Assert.Equal(["cant"], again.Breaks.Select(b => b.WishId));
    }
}
