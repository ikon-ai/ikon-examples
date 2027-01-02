public class ModelTests
{
    private static readonly Model Plain = new(Some.Team(3), []);

    [Theory]
    [InlineData("LE", true)] // 8 hours between a late and the next early
    [InlineData("NE", true)]
    [InlineData("NL", true)]
    [InlineData("LL", false)]
    [InlineData("EN", false)]
    [InlineData("NN", false)]
    [InlineData("N-E", false)]
    public void ElevenHoursOfRestBetweenShifts(string line, bool isBroken) => Assert.Equal(isBroken, Some.Of(Plain, 0, line).Any(b => b.Rule == Rule.Rest));

    [Fact]
    public void ABreakIsNotPaidSoFiveShiftsFitFortyHoursAndSixDoNot()
    {
        Assert.Equal(7.5, Labour.PaidHours(Shift.Early));
        Assert.DoesNotContain(Some.Of(Plain, 0, "EEEEE"), b => b.Rule == Rule.WeekHours);
        Assert.Contains(Some.Of(Plain, 0, "EEEEEE"), b => b.Rule == Rule.WeekHours && b.Day == 5);
    }

    [Fact]
    public void AContractCapsTheWeekBelowTheLabourRuleAndNeverAboveIt()
    {
        var team = Some.Team(2) with { People = [new Person("a", "A", [], 30), new Person("b", "B", [], 60)] };
        var model = new Model(team, []);
        Assert.Contains(Some.Of(model, 0, "EEEEE"), b => b.Rule == Rule.WeekHours && b.Day == 4);
        Assert.DoesNotContain(Some.Of(model, 0, "EEEE"), b => b.Rule == Rule.WeekHours);
        Assert.Contains(Some.Of(model, 1, "EEEEEE"), b => b.Rule == Rule.WeekHours);
    }

    [Fact]
    public void HoursAreCountedForEachWeekOfThePlanOnItsOwn()
    {
        // Five at the end of one week and two at the start of the next: no week is over, but it is seven days in a row
        var breaks = Some.Of(Plain, 0, "--EEEEEEE");
        Assert.DoesNotContain(breaks, b => b.Rule == Rule.WeekHours);
        Assert.Contains(breaks, b => b.Rule == Rule.DaysInARow && b.Day == 8);
        Assert.DoesNotContain(Some.Of(Plain, 0, "--EEEEEE"), b => b.Rule == Rule.DaysInARow);
    }

    [Fact]
    public void FiveNightsInARowAreOneTooMany()
    {
        Assert.Contains(Some.Of(Plain, 0, "---NNNNN"), b => b.Rule == Rule.NightsInARow && b.Day == 7);
        Assert.DoesNotContain(Some.Of(Plain, 0, "---NNNN"), b => b.Rule == Rule.NightsInARow);
    }

    public static TheoryData<Wish, string, string> Musts => new()
    {
        { Some.Wish(WishKind.DaysOff, from: 2, to: 3), "--E", "-E--E" },
        { Some.Wish(WishKind.DaysOff, from: 2, to: 3), "---L", "E---L" },
        // The night before a day off ends on its morning
        { Some.Wish(WishKind.DaysOff, from: 2), "-N", "-L" },
        { Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Tuesday), "-E", "E-E" },
        { Some.Wish(WishKind.NoWeekday, weekday: DayOfWeek.Tuesday, shift: Shift.Night), "-N", "-E" },
        { Some.Wish(WishKind.NoShift, shift: Shift.Night), "--N", "EEL" },
        { Some.Wish(WishKind.PreferShift, shift: Shift.Early), "EL", "EEE" },
        { Some.Wish(WishKind.PreferShift, shift: Shift.Early, weekday: DayOfWeek.Monday), "L", "EL" },
        { Some.Wish(WishKind.MaxInARow, count: 2), "EEE", "EE-EE" },
        { Some.Wish(WishKind.MaxInARow, count: 2, shift: Shift.Night), "LNNN", "NN-NN" },
        { Some.Wish(WishKind.MaxAWeek, count: 3), "E-E-E-E", "E-E-E--E" },
        { Some.Wish(WishKind.WantShift, from: 1, shift: Shift.Late), "EE", "EL" },
    };

    [Theory]
    [MemberData(nameof(Musts))]
    public void AMustIsBrokenByThePlanItForbidsAndByNoOther(Wish wish, string forbidden, string allowed)
    {
        var model = new Model(Some.Team(3), [wish]);
        Assert.Contains(Some.Of(model, 0, forbidden), b => b.Rule == Rule.Wish && b.WishId == "w");
        Assert.Empty(Some.Of(model, 0, allowed));
        // It is one person's wish, and nobody else's rule
        Assert.DoesNotContain(Some.Of(model, 1, forbidden), b => b.Rule == Rule.Wish);
    }

    [Fact]
    public void TwoPeopleKeptApartBreakTheRuleOnceWhicheverOfThemMoved()
    {
        var model = new Model(Some.Team(3), [Some.Wish(WishKind.NotTogether, other: "b", shift: Shift.Night)]);
        var rows = Some.Rows(model, "EN", "EN");
        Assert.Single(model.Check(rows), b => b.Rule == Rule.Wish);
        Assert.False(model.PersonOk(0, rows[0], rows));
        Assert.False(model.PersonOk(1, rows[1], rows));
        Assert.True(model.PersonOk(1, Some.Rows(model, "EN", "EL")[1], Some.Rows(model, "EN", "EL")));
    }

    [Fact]
    public void AShiftIsCheckedForItsPeopleAndForItsSkill()
    {
        var model = new Model(Some.Team(4, days: 1, cover: new Cover(2, 1, 0), leads: 2, leadsNeeded: 1), []);
        var breaks = model.Check(Some.Rows(model, "L", "L", "E", "-"));
        Assert.Contains(breaks, b => b.Rule == Rule.Cover && b.Shift == (int)Shift.Early);
        Assert.Contains(breaks, b => b.Rule == Rule.Cover && b.Shift == (int)Shift.Late);
        Assert.Contains(breaks, b => b.Rule == Rule.Skill && b.Shift == (int)Shift.Early);
        Assert.DoesNotContain(breaks, b => b.Rule == Rule.Skill && b.Shift == (int)Shift.Late);
        Assert.Empty(model.Check(Some.Rows(model, "E", "L", "E", "-")));
    }

    [Fact]
    public void APreferenceCostsItsPriceAndBreaksNoRule()
    {
        var wish = Some.Wish(WishKind.NoWeekday, isMust: false, weekday: DayOfWeek.Tuesday);
        var (with, without) = (new Model(Some.Team(3), [wish]), new Model(Some.Team(3), []));
        Assert.Empty(Some.Of(with, 0, "-E"));
        var rows = Some.Rows(with, "-E------E");
        Assert.Equal(2 * Weights.Weekday, with.PersonCost(0, rows[0], rows) - without.PersonCost(0, rows[0], rows), 6);
    }

    [Fact]
    public void WorkingTogetherIsOnlyEverAPreferenceAndTakesPointsOff()
    {
        var wish = Some.Wish(WishKind.Together, other: "b").Tidy();
        Assert.False(wish.IsMust);
        var model = new Model(Some.Team(3), [wish]);
        var (shared, apart) = (Some.Rows(model, "EE", "EE"), Some.Rows(model, "EE", "LL"));
        Assert.Equal(-2 * Weights.Together, model.PersonCost(0, shared[0], shared) - model.PersonCost(0, apart[0], apart), 6);
        // The other person's row moves the owner's points, so the solver must count the owner again
        Assert.Contains(0, model.Linked[1]);
    }

    [Fact]
    public void AFairShareFollowsTheContractAndLeavesOutWhoMustNotWorkNights()
    {
        var team = Some.Team(3, cover: new Cover(1, 0, 1)) with { People = [new Person("a", "A", [], 40), new Person("b", "B", [], 20), new Person("c", "C", [], 40)] };
        var model = new Model(team, [Some.Wish(WishKind.NoShift, person: "c", shift: Shift.Night)]);
        Assert.Equal(14 * 2 / 3.0, model.FairShare(0).Nights, 6);
        Assert.Equal(14 / 3.0, model.FairShare(1).Nights, 6);
        Assert.Equal(0, model.FairShare(2).Nights, 6);
        Assert.Equal(28 * 0.4, model.FairShare(2).Shifts, 6);
    }

    [Fact]
    public void AWishAboutSomebodyWhoLeftIsNotJudged()
    {
        var model = new Model(Some.Team(2), [Some.Wish(WishKind.NoShift, person: "z", shift: Shift.Night), Some.Wish(WishKind.NotTogether, other: "z")]);
        Assert.Empty(model.Wishes);
    }
}
