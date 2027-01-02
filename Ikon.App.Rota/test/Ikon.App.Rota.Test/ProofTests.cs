public class ProofTests
{
    private static readonly Team Ward = Sample.Ward(Some.Monday);

    /// <summary>The conflict in the example's wishes as they were asked, found once for the tests that read it.</summary>
    private static readonly Lazy<Conflict?> AsAsked = new(() => Proof.Impossible(Ward, [.. Sample.AsAsked(Ward).Select(a => a.Wish)], tries: Some.FewTries));

    [Fact]
    public void TheWardsWishesAsAskedCannotHoldAndTheFourThatCauseItAreNamed()
    {
        var conflict = AsAsked.Value;
        Assert.NotNull(conflict);
        Assert.True(conflict.IsProven);
        Assert.Equal(12, conflict.Day);
        Assert.Equal(["w10", "w11", "w12", "w13"], conflict.WishIds.Order(StringComparer.Ordinal));
        // Hannah's day off and Ben's Tuesdays have nothing to do with that Saturday
        Assert.DoesNotContain("w4", conflict.WishIds);
    }

    [Fact]
    public void EveryFixOfferedWasSolvedAndKeepsEveryRule()
    {
        var asked = Sample.AsAsked(Ward).Select(a => a.Wish).ToList();
        var conflict = AsAsked.Value!;
        Assert.NotEmpty(conflict.Fixes);
        Assert.Contains(conflict.Fixes, f => f.WishId == Sample.Softened);
        Assert.Equal(conflict.Fixes.OrderBy(f => f.Points).Select(f => f.WishId), conflict.Fixes.Select(f => f.WishId));

        foreach (var fix in conflict.Fixes)
        {
            Assert.Contains(fix.WishId, conflict.WishIds);
        }

        // The first is solved here once more, by the test itself: an offer must not rest on the word of the code that made it
        var first = conflict.Fixes[0];
        Assert.Empty(Solver.Solve(new Model(Ward, [.. asked.Select(w => w.Id == first.WishId ? w with { IsMust = false } : w)]), tries: Some.FewTries).Breaks);
    }

    [Fact]
    public void WithTheSoftenedWishNothingIsImpossible() => Assert.Null(Proof.Impossible(Ward, Sample.Wishes(Ward)));

    [Fact]
    public void ADayWithMorePlacesThanPeopleWhoMayWorkItIsImpossible()
    {
        // Three places on the one day, three people, and one of them is off
        var conflict = Proof.Impossible(Some.Team(3, days: 1), [Some.Wish(WishKind.DaysOff, from: 0), Some.Wish(WishKind.NoShift, person: "b", shift: Shift.Late, id: "late")]);
        Assert.NotNull(conflict);
        Assert.Equal(0, conflict.Day);
        // With A off, two people are left for three places whatever B will not work: only A's day off is the cause
        Assert.Equal(["w"], conflict.WishIds);
        Assert.Null(Proof.Impossible(Some.Team(3, days: 1), [Some.Wish(WishKind.NoShift, person: "b", shift: Shift.Late, id: "late")]));
    }

    [Fact]
    public void AChangeThatDoesNotGiveACompletePlanIsNotOffered()
    {
        // Monday is impossible because A is off. But with A back, Tuesday's early still has nobody: B and C take no earlies, and A none on Tuesdays.
        // Making A's day off a preference would not give a plan, so it is not offered as a fix
        List<Wish> wishes =
        [
            Some.Wish(WishKind.DaysOff, from: 0), Some.Wish(WishKind.NoShift, person: "b", shift: Shift.Early, id: "b"), Some.Wish(WishKind.NoShift, person: "c", shift: Shift.Early, id: "c"),
            Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Tuesday, shift: Shift.Early, id: "tue"),
        ];
        var conflict = Proof.Impossible(Some.Team(3, days: 2), wishes);
        Assert.NotNull(conflict);
        Assert.Equal(0, conflict.Day);
        Assert.Equal(["w"], conflict.WishIds);
        Assert.Empty(conflict.Fixes);
    }

    [Fact]
    public void AWeekWithMorePlacesThanTheTeamsHoursAllowIsImpossibleWithoutAnyWish()
    {
        var conflict = Proof.Impossible(Some.Team(4, days: 7), []);
        Assert.NotNull(conflict);
        Assert.True(conflict.IsProven);
        Assert.Empty(conflict.WishIds);
        Assert.Null(Proof.Impossible(Some.Team(5, days: 7), []));
    }

    [Fact]
    public void AShortfallThatCountingDoesNotProveSaysSoAndStillOffersATriedFix()
    {
        // Two people, an early and a late each day. A takes no early on Monday and no late on Tuesday, so A would have a late and then an early, with eight hours between.
        // Each day on its own has enough people, so counting proves nothing: it is the rest rule that makes it impossible
        var team = Some.Team(2, days: 2, cover: new Cover(1, 1, 0));
        List<Wish> wishes = [Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Monday, shift: Shift.Early, id: "mon"), Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Tuesday, shift: Shift.Late, id: "tue")];
        Assert.Null(Proof.Impossible(team, wishes));
        var solved = Solver.Solve(new Model(team, wishes));
        Assert.Single(solved.Breaks);
        var conflict = Proof.Shortfall(team, wishes, solved);
        Assert.False(conflict.IsProven);
        Assert.Equal(["mon", "tue"], conflict.Fixes.Select(f => f.WishId).Order(StringComparer.Ordinal));

        foreach (var fix in conflict.Fixes)
        {
            Assert.Empty(Solver.Solve(new Model(team, [.. wishes.Select(w => w.Id == fix.WishId ? w with { IsMust = false } : w)])).Breaks);
        }
    }

    [Fact]
    public void WhenFiveLeadsAreOffAllFiveAreNamedAndNoSingleChangeIsOffered()
    {
        // The example with a fifth nurse who can take charge off on the second Saturday: one of six is left for three shifts
        List<Wish> wishes = [.. Sample.AsAsked(Ward).Select(a => a.Wish), new Wish("w16", WishKind.DaysOff, "elena", true, From: Ward.Date(12), To: Ward.Date(12))];
        var conflict = Proof.Impossible(Ward, wishes, tries: Some.FewTries);
        Assert.NotNull(conflict);
        Assert.Equal(["w10", "w11", "w12", "w13", "w16"], conflict.WishIds.Order(StringComparer.Ordinal));
        // Softening one of them still leaves four off: nothing is offered, and the advice says how many must change
        Assert.Empty(conflict.Fixes);
        Assert.Equal(0, conflict.Tried);
        Assert.Contains("at least 2", conflict.Advice, StringComparison.Ordinal); // wording: how many must change is the fact the manager needs
    }

    [Fact]
    public void SomebodyWithTwoMustsForTheDayIsNamedWithBoth()
    {
        // A is off on Monday and also works no Mondays: either alone changes nothing
        List<Wish> wishes = [Some.Wish(WishKind.DaysOff, from: 0, id: "off"), Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Monday, id: "mondays")];
        var conflict = Proof.Impossible(Some.Team(3, days: 1), wishes);
        Assert.NotNull(conflict);
        Assert.Equal(["mondays", "off"], conflict.WishIds.Order(StringComparer.Ordinal));
        Assert.Empty(conflict.Fixes);
    }

    [Fact]
    public void AShiftThatMorePeopleMustWorkThanItNeedsIsAConflictThatNamesThem()
    {
        // Five people for a team with people to spare, and three of them must work a night that needs one
        var team = Some.Team(8, days: 7);
        List<Wish> wishes = [.. "abc".Select(c => Some.Wish(WishKind.WantShift, c.ToString(), from: 4, shift: Shift.Night, id: $"want-{c}"))];
        var conflict = Proof.Impossible(team, wishes);
        Assert.NotNull(conflict);
        Assert.True(conflict.IsProven);
        Assert.Equal(4, conflict.Day);
        Assert.Equal(["want-a", "want-b", "want-c"], conflict.WishIds.Order(StringComparer.Ordinal));
        // Two too many, so no one change is offered
        Assert.Empty(conflict.Fixes);
    }

    [Fact]
    public void AShiftSomebodyMustWorkOnADayTheyMustBeOffNamesBothAndEachFixWorks()
    {
        var team = Some.Team(8, days: 7);
        List<Wish> wishes = [Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Tuesday, id: "tuesdays"), Some.Wish(WishKind.WantShift, from: 1, shift: Shift.Early, id: "want")];
        var conflict = Proof.Impossible(team, wishes);
        Assert.NotNull(conflict);
        Assert.Equal(["tuesdays", "want"], conflict.WishIds.Order(StringComparer.Ordinal));
        Assert.Equal(["tuesdays", "want"], conflict.Fixes.Select(f => f.WishId).Order(StringComparer.Ordinal));

        foreach (var fix in conflict.Fixes)
        {
            Assert.Empty(Solver.Solve(new Model(team, [.. wishes.Select(w => w.Id == fix.WishId ? w with { IsMust = false } : w)])).Breaks);
        }
    }

    [Fact]
    public void AMustThatTheSolverCouldNotGiveIsToldWithoutAShortShift()
    {
        // A must work Monday's late and Tuesday's early, with eight hours between: counting proves nothing, every shift is full, and only a wish is broken
        var team = Some.Team(6, days: 2, cover: new Cover(1, 1, 0));
        List<Wish> wishes = [Some.Wish(WishKind.WantShift, from: 0, shift: Shift.Late, id: "late"), Some.Wish(WishKind.WantShift, from: 1, shift: Shift.Early, id: "early")];
        Assert.Null(Proof.Impossible(team, wishes));
        var solved = Solver.Solve(new Model(team, wishes));
        Assert.All(solved.Breaks, b => Assert.Equal(Rule.Wish, b.Rule));
        Assert.Single(solved.Breaks);
        var conflict = Proof.Shortfall(team, wishes, solved);
        Assert.False(conflict.IsProven);
        Assert.Equal(["early", "late"], conflict.Fixes.Select(f => f.WishId).Order(StringComparer.Ordinal));
        Assert.Equal(2, conflict.Tried);
    }

    [Fact]
    public void AFixIsTriedFromThePlanItWouldBeSolvedFrom()
    {
        var team = Some.Team(2, days: 2, cover: new Cover(1, 1, 0));
        List<Wish> wishes = [Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Monday, shift: Shift.Early, id: "mon"), Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Tuesday, shift: Shift.Late, id: "tue")];
        var solved = Solver.Solve(new Model(team, wishes));
        var conflict = Proof.Shortfall(team, wishes, solved, before: solved.Rows);

        // Taking a fix solves from the plan on the board. What that gives is what was tried: it keeps every rule and costs what the fix said
        foreach (var fix in conflict.Fixes)
        {
            var taken = Solver.Solve(new Model(team, [.. wishes.Select(w => w.Id == fix.WishId ? w with { IsMust = false } : w)], solved.Rows));
            Assert.Empty(taken.Breaks);
            Assert.Equal(fix.Points, taken.Points, 6);
        }

        Assert.NotEmpty(conflict.Fixes);
    }
}
