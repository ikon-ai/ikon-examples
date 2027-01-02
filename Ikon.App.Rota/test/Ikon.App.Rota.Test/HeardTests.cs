public class HeardTests
{
    private static readonly Team Ward = Sample.Ward(Some.Monday);

    private static HeardRule Rule(string kind, string person = "me", string other = "", string weekday = "", string shift = "", string from = "", string to = "", int count = 0, bool isMust = true) =>
        new(kind, person, other, weekday, shift, from, to, count, isMust);

    [Fact]
    public void ATeamMembersMeIsThemselvesAndTheManagersMeIsNobody()
    {
        Assert.Equal("ben", Heard.ToWish(Rule("NoWeekday", weekday: "Tuesday"), Ward, "ben", "x").Wish?.Person);
        var (wish, whyNot) = Heard.ToWish(Rule("NoWeekday", weekday: "Tuesday"), Ward, null, "x");
        Assert.Null(wish);
        Assert.NotNull(whyNot);
    }

    [Fact]
    public void ATeamMemberCanAskOnlyForThemselves()
    {
        Assert.Null(Heard.ToWish(Rule("NoWeekday", person: "Lena Virtanen", weekday: "Monday"), Ward, "ben", "x").Wish);
        Assert.Equal("lena", Heard.ToWish(Rule("NoWeekday", person: "Lena Virtanen", weekday: "Monday"), Ward, null, "x").Wish?.Person);
    }

    [Fact]
    public void DontPutJonWithMeIsTheSpeakersOwnWish()
    {
        var wish = Heard.ToWish(Rule("NotTogether", person: "Marcus Dunn", other: "me", shift: "night"), Ward, "julia", "x").Wish;
        Assert.Equal(("julia", "marcus", Shift.Night), (wish?.Person, wish?.Other, wish?.Shift));
    }

    [Theory]
    [InlineData("lena virtanen", "lena")] // Whatever the letters' case
    [InlineData("Lena", "lena")] // A first name that only one person has
    [InlineData("Lena V", null)]
    [InlineData("Zoe", null)]
    [InlineData("", null)]
    public void ANameIsSomebodyInTheTeamOrNobody(string name, string? id) => Assert.Equal(id, Heard.ToWish(Rule("NoShift", person: name, shift: "night"), Ward, null, "x").Wish?.Person);

    [Fact]
    public void AFirstNameThatTwoPeopleShareIsNobody()
    {
        var team = Ward with { People = [.. Ward.People, new Person("lena2", "Lena Holm", [], 40)] };
        Assert.Null(Heard.ToWish(Rule("NoShift", person: "Lena", shift: "night"), team, null, "x").Wish);
        Assert.Equal("lena2", Heard.ToWish(Rule("NoShift", person: "Lena Holm", shift: "night"), team, null, "x").Wish?.Person);
    }

    [Theory]
    [InlineData("Holiday")] // No such kind
    [InlineData("3")] // A number is not a kind, though the enum has a third
    [InlineData("")]
    public void AKindThatIsNotOneOfTheNineIsRefused(string kind) => Assert.Null(Heard.ToWish(Rule(kind, weekday: "Monday", shift: "night", count: 2), Ward, "ben", "x").Wish);

    [Theory]
    [InlineData("DaysOff", "", "", "", 0)] // No day
    [InlineData("DaysOff", "", "", "2027-02-01", 0)] // A day after the plan
    [InlineData("DaysOff", "", "", "14.1.2027", 0)] // Not year-month-day
    [InlineData("NoWeekday", "Someday", "", "", 0)]
    [InlineData("NoWeekday", "2", "", "", 0)] // A number is not a weekday
    [InlineData("NoShift", "", "evening", "", 0)]
    [InlineData("MaxInARow", "", "", "", 0)]
    [InlineData("MaxAWeek", "", "", "", 8)]
    [InlineData("WantShift", "", "", "2027-01-05", 0)] // No kind of shift
    [InlineData("NotTogether", "", "", "", 0)] // No second person
    public void ARuleWithABlankItNeedsIsRefusedWithAReason(string kind, string weekday, string shift, string from, int count)
    {
        var (wish, whyNot) = Heard.ToWish(Rule(kind, weekday: weekday, shift: shift, from: from, count: count), Ward, "ben", "x");
        Assert.Null(wish);
        Assert.False(string.IsNullOrWhiteSpace(whyNot));
    }

    [Fact]
    public void WhatAKindCannotHaveIsDroppedSoTheSameWishIsTheSameWish()
    {
        var plain = Heard.ToWish(Rule("NoShift", shift: "night"), Ward, "ben", "x").Wish;
        var cluttered = Heard.ToWish(Rule("NoShift", other: "Lena Virtanen", weekday: "Monday", shift: "night", from: "2027-01-05", count: 3), Ward, "ben", "x").Wish;
        Assert.Equal(plain, cluttered);
        Assert.False(Heard.ToWish(Rule("Together", other: "Lena"), Ward, "ben", "x").Wish?.IsMust);
    }

    [Fact]
    public void OneDayOffRunsFromThatDayToThatDay()
    {
        var wish = Heard.ToWish(Rule("DaysOff", from: "2027-01-14"), Ward, "hannah", "x").Wish;
        Assert.Equal((new DateOnly(2027, 1, 14), new DateOnly(2027, 1, 14)), (wish?.From, wish?.To));
        Assert.Null(Heard.ToWish(Rule("DaysOff", from: "2027-01-14", to: "2027-01-12"), Ward, "hannah", "x").Wish);
    }

    [Fact]
    public void WordsGoToTheModelAsOneLineOfBoundedLength()
    {
        Assert.Equal("no nights please", Heard.Tidy("  no\n nights\t please "));
        Assert.Equal(Heard.LongestWords, Heard.Tidy(new string('a', 900)).Length);
        // A null character can't be saved in the database, and a wish that holds one would never be saved
        Assert.Equal("no nights", Heard.Tidy("no\0 nights\u200b"));
    }

    [Fact]
    public void ABlankThatIsFilledAndCantBeReadRefusesTheRuleInsteadOfWideningIt()
    {
        // "No evening shifts on Tuesdays" must not become "no shifts on Tuesdays", and a range with an unreadable last day must not become one day
        Assert.Null(Heard.ToWish(Rule("NoWeekday", weekday: "Tuesday", shift: "evening"), Ward, "hannah", "x").Wish);
        Assert.Null(Heard.ToWish(Rule("DaysOff", from: "2027-01-14", to: "the week after"), Ward, "hannah", "x").Wish);
        Assert.Null(Heard.ToWish(Rule("PreferShift", shift: "early", weekday: "Tuesdays and Fridays"), Ward, "hannah", "x").Wish);
        // What the kind does not use is still dropped, and an empty blank is still empty
        Assert.NotNull(Heard.ToWish(Rule("NoWeekday", weekday: "Tuesday"), Ward, "hannah", "x").Wish);
        Assert.NotNull(Heard.ToWish(Rule("DaysOff", from: "2027-01-14", shift: "all day"), Ward, "hannah", "x").Wish);
    }

    [Fact]
    public void DaysOffThatRunPastThePlanCountForTheDaysInIt()
    {
        // The ward's plan ends on 17 January
        var wish = Heard.ToWish(Rule("DaysOff", from: "2027-01-15", to: "2027-01-22"), Ward, "hannah", "x").Wish;
        Assert.Equal((new DateOnly(2027, 1, 15), new DateOnly(2027, 1, 17)), (wish?.From, wish?.To));
        Assert.Equal((Some.Monday, Some.Monday.AddDays(1)), Heard.ToWish(Rule("DaysOff", from: "2026-12-30", to: "2027-01-05"), Ward, "hannah", "x").Wish is { } early ? (early.From!.Value, early.To!.Value) : default);
        // Days that miss the plan altogether are still refused
        Assert.Null(Heard.ToWish(Rule("DaysOff", from: "2027-02-01", to: "2027-02-03"), Ward, "hannah", "x").Wish);
    }

    [Fact]
    public void TodayIsTheDayWhereThePersonIs()
    {
        // Tuesday 01:00 in UTC is still Monday afternoon in Los Angeles
        var now = new DateTimeOffset(2027, 1, 5, 1, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2027, 1, 4), Heard.Today(now, "America/Los_Angeles"));
        Assert.Equal(new DateOnly(2027, 1, 5), Heard.Today(now, "Europe/Helsinki"));
        Assert.Equal(new DateOnly(2027, 1, 5), Heard.Today(now, ""));
        Assert.Equal(new DateOnly(2027, 1, 5), Heard.Today(now, "Not/AZone"));
    }

    public static TheoryData<Wish, string> Sentences => new()
    {
        { Some.Wish(WishKind.DaysOff, "hannah", from: 10), "Hannah Weiss is off on Thu 14 Jan, and the night before" },
        { Some.Wish(WishKind.DaysOff, "lena", isMust: false, from: 12, to: 13), "Lena Virtanen would rather be off from Sat 16 Jan to Sun 17 Jan, and the night before" },
        // A plan that begins on the day off has no night before it
        { Some.Wish(WishKind.DaysOff, "hannah", from: 0), "Hannah Weiss is off on Mon 4 Jan" },
        { Some.Wish(WishKind.NoWeekday, "ben", weekday: DayOfWeek.Tuesday), "Ben Lindqvist works no shifts on Tuesdays" },
        { Some.Wish(WishKind.NoWeekday, "julia", isMust: false, weekday: DayOfWeek.Sunday, shift: Shift.Early), "Julia Costa would rather work no early shifts on Sundays" },
        { Some.Wish(WishKind.MaxInARow, "chloe", shift: Shift.Night, count: 2), "Chloe Tanaka works at most 2 nights in a row" },
        { Some.Wish(WishKind.MaxInARow, "chloe", count: 1), "Chloe Tanaka works at most 1 day in a row" },
        { Some.Wish(WishKind.NotTogether, "marcus", other: "julia", shift: Shift.Night), "Marcus Dunn and Julia Costa are never on the same night" },
        { Some.Wish(WishKind.PreferShift, "imran", shift: Shift.Early), "Imran Sheikh works only earlies" },
        { Some.Wish(WishKind.WantShift, "daniel", isMust: false, from: 4, shift: Shift.Night), "Daniel Reyes would like the night on Fri 8 Jan" },
    };

    // What is read here is the contract: the person confirms this sentence and nothing else, so it must say the rule the solver will keep
    [Theory]
    [MemberData(nameof(Sentences))]
    public void TheSentenceSaysTheRule(Wish wish, string sentence) => Assert.Equal(sentence, wish.Say(Ward)); // wording: the sentence is what a person agrees to
}
