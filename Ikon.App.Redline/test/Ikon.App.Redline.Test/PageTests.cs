public class PageTests
{
    private const string Before = "1. Price\n\n1.1 The zanzibar price is fixed and the Buyer pays within 30 days.\n\n1.2 The quokka clause stays exactly as it was before.\n\n1.3 The old clause about pallets is taken out.";
    private const string After = "1. Price\n\n1.1 The zanzibar price is fixed and the Buyer pays within 60 days.\n\n1.2 The quokka clause stays exactly as it was before.";

    private static readonly Comparison Compared = Some.Compared(Before, After);
    private static readonly IReadOnlyList<Change> Changes = Sheet.Changes(Compared);

    private static Explanations Explained()
    {
        var explainer = new Explainer(Changes, []);
        explainer.Take(new Claim(1, "The Buyer gets 60 days to pay, up from 30 days.", "money", "", "low"));
        return explainer.Result(true);
    }

    [Fact]
    public void AReaderWithALinkGetsTheChangedWordsAndNoWordThatStayed()
    {
        var shared = Sheet.Shared(Compared, Changes, Explained());
        Assert.Contains("\"30\"", shared, StringComparison.Ordinal);
        Assert.Contains("\"60\"", shared, StringComparison.Ordinal);
        Assert.Contains("pallets", shared, StringComparison.Ordinal);
        Assert.Contains("up from 30 days", shared, StringComparison.Ordinal);
        Assert.DoesNotContain("zanzibar", shared, StringComparison.Ordinal);
        Assert.DoesNotContain("quokka", shared, StringComparison.Ordinal);
        Assert.DoesNotContain("Price", shared, StringComparison.Ordinal);
        Assert.DoesNotContain("Contract", shared, StringComparison.Ordinal);
        Assert.Contains("zanzibar", Sheet.View(Compared, Changes, "Contract", "Contract"), StringComparison.Ordinal);
    }

    private static Explanations Said(IReadOnlyList<Change> changes, int id, string text)
    {
        var explainer = new Explainer(changes, ["Supplier", "Buyer"]);
        Assert.Null(explainer.Take(new Claim(id, text, "money", "Buyer", "low"))!.Refused);
        return explainer.Result(true);
    }

    [Fact]
    public void AnExplanationThatNamesWordsThatDidNotChangeIsLeftOutOfALink()
    {
        var compared = Some.Compared(
            "1. Fees\n\n1.1 The yearly fee of EUR 2,000,000 is due within 30 days, and Halvard (the \"Supplier\") sends the invoice to Tamsin (the \"Buyer\").\n\n1.2 The Supplier shall invoice the Buyer and the Buyer shall pay the Supplier.",
            "1. Fees\n\n1.1 The yearly fee of EUR 2,000,000 is due within 14 days, and Halvard (the \"Supplier\") sends the invoice to Tamsin (the \"Buyer\").\n\n1.2 The Supplier shall invoice the Buyer and the Buyer shall pay the Supplier.");
        var changes = Sheet.Changes(compared);

        // The fee did not change, and the company's name is no word that changed
        foreach (var unchanged in (string[])["The yearly fee of EUR 2,000,000 is now due within 14 days.", "Halvard now has to be paid within 14 days, down from 30 days."])
        {
            var held = Sheet.Shared(compared, changes, Said(changes, 1, unchanged));
            Assert.DoesNotContain("2,000,000", held, StringComparison.Ordinal);
            Assert.DoesNotContain("Halvard", held, StringComparison.Ordinal);
            Assert.Equal((0, 1), Sheet.HeldBack(held));
        }

        var shared = Sheet.Shared(compared, changes, Said(changes, 1, "The Buyer has to pay within 14 days, down from 30 days."));
        Assert.Contains("down from 30 days", shared, StringComparison.Ordinal);
        Assert.Contains("\"favours\":\"Buyer\"", shared, StringComparison.Ordinal);
        Assert.Equal((0, 0), Sheet.HeldBack(shared));
    }

    [Fact]
    public void ALinkNamesOnlyPartiesThatAreOrdinaryRoles()
    {
        const string Text = "This agreement is between Halvard Bearings Oy (\"Halvard\") and Tamsin Robotics Ltd (\"Tamsin\").\n\n1. Sale\n\n1.1 Halvard shall deliver and Tamsin shall pay within 30 days.\n\n1.2 Halvard shall pack the goods and Tamsin shall collect them.";
        var compared = Some.Compared(Text, Text.Replace("30 days", "60 days", StringComparison.Ordinal));
        Assert.Equal(["Halvard", "Tamsin"], Parties.Of(compared.New));
        var shared = Sheet.Shared(compared, Sheet.Changes(compared), Explanations.None);
        Assert.DoesNotContain("Halvard", shared, StringComparison.Ordinal);
        Assert.Contains("\"parties\":[]", shared, StringComparison.Ordinal);
        Assert.Contains("Halvard", Sheet.View(compared, Sheet.Changes(compared), "a", "b"), StringComparison.Ordinal);
    }

    [Fact]
    public void WordsThatWentAndCameInOneStretchWithWordsThatStayedAreNotInALink()
    {
        // Too long to compare word by word: everything between the first and the last difference counts as changed, and most of it stayed
        var body = string.Join(" ", Enumerable.Range(0, 2100).Select(i => $"word{i}"));
        var coarse = Some.Compared($"1. Definitions\n\n1.1 first {body} last.\n\n1.2 The same in both versions.", $"1. Definitions\n\n1.1 opening {body} closing.\n\n1.2 The same in both versions.");
        var change = Sheet.Changes(coarse).Single();
        Assert.True(change.IsWithheld);
        var shared = Sheet.Shared(coarse, [change], Explanations.None);
        Assert.DoesNotContain("word1000", shared, StringComparison.Ordinal);
        Assert.Equal((1, 0), Sheet.HeldBack(shared));
        Assert.Contains("word1000", Sheet.View(coarse, [change], "a", "b"), StringComparison.Ordinal);

        // A clause that was moved and cut in two is "gone and new", and nearly all of its words stayed
        const string Long = "The Supplier keeps the tooling insured against fire and theft at its own cost and shows the policy to the Buyer on request";
        var recast = Some.Compared($"1. Tools\n\n1.1 {Long} every year.\n\n1.2 Second clause stays here.\n\n1.3 Third clause stays here.\n\n1.4 Fourth clause stays here.",
            "1. Tools\n\n1.1 Second clause stays here.\n\n1.2 Third clause stays here.\n\n1.3 Fourth clause stays here.\n\n1.4 The Supplier keeps the tooling insured against fire and theft.\n\n1.5 It does so at its own cost and shows the policy to the Buyer on request every second year.");
        var all = Sheet.Changes(recast);
        Assert.Contains(all, c => c.IsWithheld);
        Assert.DoesNotContain("tooling", Sheet.Shared(recast, all, Explanations.None), StringComparison.Ordinal);

        // A clause that is really new is given whole
        Assert.Contains("pallets", Sheet.Shared(Compared, Changes, Explanations.None), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWordOfALinkIsReadOutOfWhatTheReaderGets()
    {
        var shared = Sheet.Shared(Compared, Changes, Explained());
        var words = Sheet.SharedWords(shared);
        Assert.Contains("30", words);
        Assert.Contains("The old clause about pallets is taken out.", words);
        Assert.Contains("The Buyer gets 60 days to pay, up from 30 days.", words);
        Assert.DoesNotContain(words, w => w.Contains("zanzibar", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("write to ann@example.com", true)]
    [InlineData("see www.example.com", true)]
    [InlineData("call +358 40 123 4567", true)]
    [InlineData("the file example.nl", true)]
    [InlineData("sold at net invoice value", false)]
    [InlineData("limited to EUR 100.000.000 in total", false)]
    [InlineData("at least 500 000 000 units a year", false)]
    [InlineData("from 01.01.2026-31.12.2026", false)]
    [InlineData("limited to EUR 500,000 in clause 7.2", false)]
    public void WhatCouldReachAPersonOrASiteStopsALinkAndOrdinaryContractWordsDoNot(string text, bool isAddress) => Assert.Equal(isAddress, Decency.Address(text) != null);

    [Fact]
    public void AWordTooLongToBeAnAddressIsRefusedWithoutBeingSearched() => Assert.NotNull(Decency.Address(new string('a', 300_000)));

    [Fact]
    public void OnePieceOfWorkAtATimeHasAComparisonAndADeletionIsRemembered()
    {
        var works = new Works();
        var hold = works.Take("abc");
        Assert.NotNull(hold);
        Assert.Null(works.Take("abc"));
        Assert.NotNull(works.Take("other"));

        // Giving back a hold that is not the one that has the comparison frees nothing
        works.Release("abc", new object());
        Assert.True(works.IsTaken("abc"));
        works.Release("abc", hold);
        Assert.False(works.IsTaken("abc"));

        var at = DateTimeOffset.UnixEpoch.AddMinutes(1);
        works.Delete("abc", at);
        Assert.True(works.IsDeletedSince("abc", at.AddSeconds(-1)));
        Assert.False(works.IsDeletedSince("abc", at.AddSeconds(1)));
        Assert.False(works.IsDeletedSince("other", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void ASoftVoiceInALongPressIsHeardAndSilenceIsNot()
    {
        // A few soft words in a press of thirty seconds: on the whole it is quieter than the limit, and its loudest half second is not
        const int Rate = 16_000;
        var press = new float[Rate * 30];
        Array.Fill(press, 0.01f, Rate * 9, Rate / 2);
        Assert.True(Math.Sqrt(press.Sum(s => (double)s * s) / press.Length) < Hearing.Quietest);
        Assert.False(Hearing.IsSilent(press, Rate));

        var hiss = new float[Rate * 5];
        Array.Fill(hiss, 0.0005f);
        Assert.True(Hearing.IsSilent(hiss, Rate));
        Assert.True(Hearing.IsSilent([], Rate));
    }

    [Fact]
    public void WhatBeganInAnEarlierTurnOfAPageIsDropped()
    {
        var turns = new Turns();
        var slow = turns.Begin(1);
        Assert.True(turns.IsStill(1, slow));
        var next = turns.Begin(1);
        Assert.False(turns.IsStill(1, slow));
        Assert.True(turns.IsStill(1, next));
        Assert.False(turns.IsStill(2, next));
        turns.Leave(1);
        Assert.False(turns.IsStill(1, next));
    }

    private static Explanations SampleExplained()
    {
        var explainer = new Explainer(Sheet.Changes(Some.Sample), Parties.Of(Some.Sample.New));

        foreach (var claim in Draft.Read(Some.SampleText("supply-notes.txt"), isEnded: true))
        {
            explainer.Take(claim);
        }

        return explainer.Result(true);
    }

    [Fact]
    public void AnExplanationIsShownOnlyWithTheWordsItWasCheckedFor()
    {
        var explained = Explained();
        Assert.Contains("up from 30 days", Sheet.Notes(Changes, explained), StringComparison.Ordinal);
        var stale = new Explanations([.. explained.All.Select(e => e with { Mark = "another" })], true);
        Assert.DoesNotContain("up from 30 days", Sheet.Notes(Changes, stale), StringComparison.Ordinal);
        Assert.DoesNotContain("up from 30 days", Sheet.Shared(Compared, Changes, stale), StringComparison.Ordinal);
    }

    [Fact]
    public void ClausesThatWentOneAfterTheOtherAreOneChangeAndAHeadingAloneIsOneToo()
    {
        var changes = Sheet.Changes(Some.Sample);
        var gone = changes.Single(c => c.Kind == "removed");
        Assert.Equal(("6", "Most favoured customer", 2), (gone.OldLabel, gone.Heading, gone.Pairs.Count));
        Assert.Equal(Enumerable.Range(1, changes.Count), changes.Select(c => c.Id));

        var compared = Some.Compared(
            "1. Scope\n\n1.1 The first clause stays as it is.\n\n2. Audit\n\n2.1 The Buyer may visit the plant.\n\n2.2 Visits are announced a week ahead.\n\n3. Fees\n\n3.1 Fees are paid monthly in arrears.\n\n4. End\n\n4.1 The last clause stays as it is.",
            "1. Scope\n\n1.1 The first clause stays as it is.\n\n2. End\n\n2.1 The last clause stays as it is.");
        Assert.Equal([("2", 3), ("3", 2)], Sheet.Changes(compared).Select(c => (c.OldLabel, c.Pairs.Count)));

        // A part that went with the headed clauses under it is one change
        var part = Some.Compared("A. Scope\n\n1. The first clause stays as it is.\n\nB. Advertising\n\n1. Pages\n\nPages may carry a sponsor's logo.\n\n2. Repositories\n\nRepositories may carry static images.\n\nC. End\n\n1. The last clause stays as it is.",
            "A. Scope\n\n1. The first clause stays as it is.\n\nB. End\n\n1. The last clause stays as it is.");
        Assert.Equal(("B", 5), (Sheet.Changes(part).Single().OldLabel, Sheet.Changes(part).Single().Pairs.Count));

        // Only the heading went, and its clause stayed under the heading before it. That is shown too: nothing that is gone is left out
        var heading = Some.Compared("1. Scope\n\n1.1 The first clause stays.\n\nAudit\n\n1.2 The second clause stays.", "1. Scope\n\n1.1 The first clause stays.\n\n1.2 The second clause stays.");
        Assert.Equal(("removed", new Hunk("Audit", "")), (Sheet.Changes(heading).Single().Kind, Sheet.Changes(heading).Single().Hunks.Single()));

        // "3.10" does not stand under "3.1"
        var run = Some.Compared("3. Fees\n\n3.1 The first fee clause is taken out.\n\n" + string.Join("\n\n", Enumerable.Range(2, 9).Select(i => $"3.{i} Fee clause number {i} is taken out as well.")) + "\n\n4. End\n\n4.1 The last clause stays as it is.", "3. Fees\n\n4. End\n\n4.1 The last clause stays as it is.");
        Assert.Equal("3.1 to 3.10", Sheet.Changes(run).Single().OldLabel);
    }

    [Fact]
    public void AMovedClauseThatAlsoChangedCountsOnceWhereItStandsNow()
    {
        var compared = Some.Compared(
            "1. A\n\n1.1 The audit right of the Buyer may be used twice a year at the plant.\n\n1.2 Second clause that stays.\n\n1.3 Third clause that pays within 30 days.\n\n1.4 Fourth clause that stays.",
            "1. A\n\n1.1 Second clause that stays.\n\n1.2 Third clause that pays within 60 days.\n\n1.3 Fourth clause that stays.\n\n1.4 The audit right of the Buyer may be used once a year at the plant.");
        var changes = Sheet.Changes(compared);
        Assert.Equal([("changed", false, "1.3", "1.2"), ("changed", true, "1.1", "1.4")], changes.Select(c => (c.Kind, c.IsMoved, c.OldLabel, c.NewLabel)));
    }

    [Fact]
    public void RulesOfUseAndOfKeeping()
    {
        Assert.Null(DailyLimit.WhyNot(Costly.Comparison, DailyLimit.Most(Costly.Comparison)));
        Assert.NotNull(DailyLimit.WhyNot(Costly.Comparison, DailyLimit.Most(Costly.Comparison) + 1));

        // Each kind has its limit, and a day that is used up is told apart from a count that could not be saved
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
            Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
            Assert.NotEqual(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1), DailyLimit.WhyNotCounted(what));
        }

        Assert.True(Stored.MayBeId("abc123"));
        Assert.False(Stored.MayBeId("abc-123"));
        Assert.False(Stored.MayBeId(""));
        Assert.False(Decency.MayShow([]));
        Assert.False(Decency.MayShow([("hate", double.NaN)]));
        Assert.False(Decency.MayShow([("hate", 0.9), ("violence", 0.0)]));
        Assert.True(Decency.MayShow([("hate", 0.01)]));
    }

    [Fact]
    public async Task NothingThatBeganBeforeADeletionIsWrittenAfterIt()
    {
        var keeping = new Keeping();
        var (before, at) = (DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1));
        await keeping.ForgetAsync("ann", at, () => Task.CompletedTask);
        Assert.Null(await keeping.KeepAsync<string>("ann", before, () => Task.FromResult<string?>("written")));
        Assert.Null(await keeping.KeepAsync<string>("ann", at, () => Task.FromResult<string?>("written")));
        Assert.Equal("written", await keeping.KeepAsync<string>("ann", at.AddSeconds(1), () => Task.FromResult<string?>("written")));
        Assert.Equal("written", await keeping.KeepAsync<string>("ben", before, () => Task.FromResult<string?>("written")));
    }
}
