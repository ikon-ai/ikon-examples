public class RulesTests
{
    [Fact]
    public void WhatIsCodeOrRowNumberIsNeverAddedUp()
    {
        var survey = Some.Sample("customer-survey.csv");
        var amounts = Desk.Amounts(survey);

        Assert.DoesNotContain(amounts, a => a.Name == "Response ID");
        Assert.DoesNotContain(Desk.Amounts(Some.Csv("Order no,Sales\n5012,10\n7300,30\n6111,20\n")), a => a.Name == "Order no");
        Assert.DoesNotContain(Desk.Amounts(Some.Csv("Week,Sales\n1,10\n2,30\n3,20\n4,25\n5,40\n")), a => a.Name == "Week");
        Assert.Equal("mean", amounts.First(a => a.Name == "Satisfaction").Op);
        Assert.True(amounts.First(a => a.Name == "Satisfaction").IsRating);
        Assert.Equal("mean", amounts.First(a => a.Name == "Delivery days").Op);
        Assert.Equal("sum", Desk.Amounts(Some.Sample("shop-sales.csv")).First(a => a.Name == "Revenue").Op);
        Assert.Equal("Revenue", Desk.Amounts(Some.Sample("shop-sales.csv"))[0].Name);
    }

    [Fact]
    public void AFileOfAnswersIsToldByCounting()
    {
        var sheet = Some.Csv("Answer\n" + string.Concat(Enumerable.Range(0, 20).Select(i => i % 4 == 0 ? "No\n" : "Yes\n")));
        var ranking = Some.Of(Desk.Read(sheet), "ranking");

        Assert.Equal(15, Some.Fact(ranking, "top").Value);
        Assert.Equal(0.75, Some.Fact(ranking, "share").Value);
        Assert.Equal(20, Some.Fact(ranking, "total").Value);
    }

    [Fact]
    public void AStoryIsNotAllOfOneKind()
    {
        var reading = Desk.Read(Some.Sample("shop-sales.csv"));

        Assert.InRange(reading.Findings.Count, 5, Desk.MostFindings);
        Assert.Equal(reading.Findings.Count, reading.Findings.Select(f => f.Id).Distinct().Count());
        Assert.True(reading.Findings.Take(5).Select(f => f.Kind).Distinct().Count() >= 4);
    }

    [Fact]
    public void TheLimitsSayWhatTheFileIsShortOf()
    {
        var budget = Desk.Read(Some.Sample("department-budget.csv")).Limits;
        var survey = Desk.Read(Some.Sample("customer-survey.csv")).Limits;
        var holes = Desk.Read(Some.Csv("Region,Sales\nNorth,10\nSouth,\nNorth,20\nSouth,5\n")).Limits;

        Assert.Contains(budget, l => l.Contains("12 rows", StringComparison.Ordinal));
        Assert.Contains(budget, l => l.Contains("no dates", StringComparison.Ordinal));
        Assert.Contains(survey, l => l.Contains("cause", StringComparison.Ordinal));
        Assert.Contains(survey, l => l.Contains("Response ID", StringComparison.Ordinal));
        Assert.Contains(holes, l => l.Contains("1 row of 4", StringComparison.Ordinal) && l.Contains("not as zero", StringComparison.Ordinal));

        // The shop's file is short of nothing: 72 rows are enough, and no channel is a small group
        var shop = Desk.Read(Some.Sample("shop-sales.csv")).Limits;
        Assert.DoesNotContain(shop, l => l.Contains("72 rows", StringComparison.Ordinal));
        Assert.DoesNotContain(shop, l => new[] { "Shop floor", "Online", "Trade" }.Any(channel => l.Contains(channel, StringComparison.Ordinal)));
    }

    [Fact]
    public void AnEmptyOrBrokenModerationAnswerIsNoCheck()
    {
        Assert.False(Decency.MayShow([]));
        Assert.False(Decency.MayShow([("hate", double.NaN)]));
        Assert.False(Decency.MayShow([("hate", 0.01), ("violence", 0.9)]));
        Assert.True(Decency.MayShow([("hate", 0.01), ("violence", 0.2)]));
    }

    [Theory]
    [InlineData("see bit.ly/abc")]
    [InlineData("discord.gg/x")]
    [InlineData("anna@example")]
    [InlineData("https://x")]
    [InlineData("www.shop")]
    [InlineData("anna at gmail dot com")]
    [InlineData("call +358 40 123 4567")]
    public void WhatCouldReachAPersonOrASiteIsFound(string text) => Assert.NotNull(Decency.Address(text));

    [Theory]
    [InlineData("Revenue rose 3.5 times. It then fell.")]
    [InlineData("Dec 2025")]
    [InlineData("13.64 million against 1,234,567")]
    [InlineData("Q1 2025 and 3 Mar 2025")]
    [InlineData("Shop floor")]
    public void OrdinaryLabelsAndFiguresAreNotTakenForAddresses(string text) => Assert.Null(Decency.Address(text));

    [Fact]
    public void EveryWordAReaderSeesIsInWhatIsChecked()
    {
        var sheet = Some.Csv("Region,Sales\nNorth,10\nbit.ly/x,30\nNorth,20\nbit.ly/x,5\n");
        var story = Editor.Edit(sheet, Desk.Read(sheet), null);

        Assert.Contains(story.Words(), word => Decency.Address(word) != null);

        // A story with a different word in every place that the page prints: each of them has to be among the words that are checked
        var term = new Term("TERMNAME", 1, "1", new Measure("sum", 0, []));
        var fact = new Fact("a.x", "FACTNAME", 1, "FACTTEXT", Shape.Number, Says.Plain, [], new Working("is", [term]));
        var chart = new Chart("columns", "CHARTTITLE", ["CHARTLABEL"], [new Series("SERIESNAME", [1], ["1"])], null, "XNAME", "YNAME", "CHARTNOTE", [new Level("LEVELLABEL", 1, "1")]);
        var line = new Line([new Piece("LINEWORDS "), new Piece("FACTTEXT", "a.x")], [], false);
        var made = new Story(new Line([new Piece("HEADLINE")], [], false), new Line([new Piece("STANDFIRST")], [], false), [new Part("a", "HEADING", chart, [line])], [fact], ["LIMIT"], [], false, 1, 1);
        var words = made.Words().ToList();

        Assert.All(new[] { "HEADLINE", "STANDFIRST", "HEADING", "CHARTTITLE", "CHARTLABEL", "SERIESNAME", "XNAME", "YNAME", "CHARTNOTE", "LEVELLABEL", "FACTNAME", "TERMNAME", "LIMIT", "LINEWORDS FACTTEXT" }, word => Assert.Contains(word, words));
    }

    [Fact]
    public void ADayHasALimitForEverythingThatCostsMoney()
    {
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
            Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
            Assert.NotEqual(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1), DailyLimit.WhyNotCounted(what));
        }
    }

    [Fact]
    public async Task NothingThatBeganBeforeADeletionIsWrittenAfterIt()
    {
        var keeping = new Keeping();
        var start = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var deleted = 0;
        await keeping.ForgetAsync("u", start.AddSeconds(10), async () => deleted++);

        Assert.Equal(1, deleted);
        Assert.Null(await keeping.KeepAsync<string>("u", start, async () => "written"));
        Assert.Null(await keeping.KeepAsync<string>("u", start.AddSeconds(10), async () => "written"));
        Assert.Equal("written", await keeping.KeepAsync<string>("u", start.AddSeconds(11), async () => "written"));
        Assert.Equal("written", await keeping.KeepAsync<string>("other", start, async () => "written"));
        Assert.True(keeping.IsForgottenSince("u", start));
    }

    [Fact]
    public async Task ADeletionWaitsForAWriteThatIsUnderWayAndTheNextWriteFindsIt()
    {
        var keeping = new Keeping();
        var start = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var writing = new TaskCompletionSource<string?>();
        var began = new TaskCompletionSource();
        var deleted = false;

        var write = keeping.KeepAsync("u", start, () =>
        {
            began.SetResult();
            return writing.Task;
        });
        await began.Task;
        var forget = keeping.ForgetAsync("u", start.AddSeconds(5), async () => deleted = true);

        // The write holds the person's turn, so the deletion has not run: it would otherwise delete first and leave what the write then saves
        Assert.False(deleted);
        Assert.False(forget.IsCompleted);

        writing.SetResult("written");
        Assert.Equal("written", await write);
        await forget;
        Assert.True(deleted);
    }

    [Fact]
    public async Task OnlyWhoeverHoldsTheDeskGivesItBackAndAFileCountsFromWhenItBeganToArrive()
    {
        var desks = new Desks();
        var began = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var first = desks.TryTake(began)!;

        Assert.Equal(began, first.Since);
        Assert.Null(desks.TryTake(began.AddSeconds(1)));
        Assert.True(desks.GiveBack(first));

        // The first page's upload fails late, after another page has begun a story: that does not free the other page's desk
        var second = desks.TryTake(began.AddSeconds(2))!;
        Assert.False(desks.GiveBack(first));
        Assert.False(desks.GiveBack(null));
        Assert.True(desks.IsTaken);
        Assert.Null(desks.TryTake(began.AddSeconds(3)));
        Assert.True(desks.GiveBack(second));
        Assert.False(desks.IsTaken);

        // A file that began to arrive before a deletion is not kept, however late it is done arriving
        var keeping = new Keeping();
        await keeping.ForgetAsync("u", began.AddSeconds(30), () => Task.CompletedTask);
        Assert.True(keeping.IsForgottenSince("u", first.Since));
    }

    [Theory]
    [InlineData("Number of orders", true)]
    [InlineData("# of visits", true)]
    [InlineData("No. of returns", true)]
    [InlineData("Number sold", true)]
    [InlineData("Order no", false)]
    [InlineData("Invoice number", false)]
    [InlineData("Order #", false)]
    [InlineData("customer_id", false)]
    [InlineData("Zip code", false)]
    public void ACountIsAnAmountAndACodeIsNot(string name, bool isAmount) =>
        Assert.Equal(isAmount, Desk.Amounts(Some.Csv($"Region,{name}\nNorth,5012\nSouth,7300\nEast,6111\n")).Any(a => a.Name == name));

    [Fact]
    public void WhatANameSaysDecidesWhetherAColumnIsAddedUpOrAveraged()
    {
        var lines = string.Concat(Enumerable.Range(0, 12).Select(i => $"{(i % 2 == 0 ? "North" : "South")},{1 + i % 5},{1 + i % 5},{(i % 3 == 0 ? "0.1" : "0.12")},{20 + i * 3 % 7},{2020 + i % 3}\n"));
        var amounts = Desk.Amounts(Some.Csv("Region,Quantity,Stars,conversion_rate,customer_age,fiscal_year\n" + lines));

        // Five units sold are added up, although 1 to 5 looks like a score
        Assert.Equal("sum", amounts.First(a => a.Name == "Quantity").Op);
        Assert.False(amounts.First(a => a.Name == "Quantity").IsRating);
        Assert.True(amounts.First(a => a.Name == "Stars").IsRating);

        // An underscore is a space: a rate and an age are averaged, and a year is no amount
        Assert.Equal("mean", amounts.First(a => a.Name == "conversion_rate").Op);
        Assert.Equal("mean", amounts.First(a => a.Name == "customer_age").Op);
        Assert.DoesNotContain(amounts, a => a.Name == "fiscal_year");
    }

    [Theory]
    [InlineData("Plants sold,Revenue", false)]
    [InlineData("Budget,Headcount", false)]
    [InlineData("Goals scored,Sales", false)]
    [InlineData("Priority,Sales", false)]
    [InlineData("Budget,Actual", true)]
    [InlineData("Sales target,Sales", true)]
    [InlineData("Forecast units,Units", true)]
    [InlineData("planned_spend,spent", true)]
    public void APlanIsSetOnlyAgainstWhatCameOfIt(string names, bool hasGap) =>
        Assert.Equal(hasGap, Desk.Read(Some.Csv($"Region,{names}\nNorth,100,130\nSouth,300,280\nEast,250,210\nWest,90,150\n")).Findings.Any(f => f.Kind == "gap"));

    [Fact]
    public void IdsAreNotWrittenWhereTheyCouldOpenAPage()
    {
        Assert.True(Stored.MayBeId("abc23xyz"));
        Assert.False(Stored.MayBeId("abc-23"));
        Assert.False(Stored.MayBeId(new string('a', 41)));
        Assert.False(Stored.MayBeId(""));
        Assert.DoesNotContain("abc23xyz", Stored.Short("abc23xyz"), StringComparison.Ordinal);
        Assert.DoesNotContain("user-1", Stored.Mark("user-1"), StringComparison.Ordinal);
        Assert.NotEqual(Stored.Mark("user-1"), Stored.Mark("user-2"));
    }
}
