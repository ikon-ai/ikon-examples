public class BoardTests
{
    private static Cell Cell(Table table, string offer, string requirement) =>
        table.Cells[table.Offers.ToList().FindIndex(o => o.Id == offer)][table.Requirements.ToList().FindIndex(r => r.Text.StartsWith(requirement, StringComparison.Ordinal))];

    [Fact]
    public void EveryCellOfTheReadyComparisonIsProvenByTheReadyOffers()
    {
        var table = Some.SampleTable();
        var count = table.Count();
        Assert.Equal(17, count[State.Stated]);
        Assert.Equal(1, count[State.NotStated]);
        Assert.Equal(2, count.Count);
        Assert.DoesNotContain(table.Cells.SelectMany(c => c), c => c.Caution.Length > 0);
    }

    [Fact]
    public void TheReadyComparisonShowsWhatItIsThereToShow()
    {
        var table = Some.SampleTable();

        // The yearly fee in Kestrel's terms is in its sum: 43,560.00 + 3,600.00 + 240.00 + 38.00 x 40 x 3
        Assert.Equal(51_960.00m, Cell(table, "sample-kestrel", "Total cost").Value);
        Assert.Equal(4, Cell(table, "sample-kestrel", "Total cost").Evidence.Count);
        Assert.Contains(Cell(table, "sample-kestrel", "Total cost").Evidence, e => e.Page == 2);

        // Pounds with VAT become euros without: (46,080.00 + 3,960.00 + 360.00) / 1.20 / 0.85, each line rounded
        Assert.Equal(45_176.47m + 3_882.35m + 352.94m, Cell(table, "sample-bramhall", "Total cost").Value);

        // A decimal comma and a dot for thousands: 1.049,00 x 40 + 59,00 x 40 x 3
        Assert.Equal(49_040.00m, Cell(table, "sample-sandvall", "Total cost").Value);

        Assert.Equal(State.NotStated, Cell(table, "sample-sandvall", "Delivery date").State);
        Assert.Equal(36m, Cell(table, "sample-bramhall", "Warranty").Value);
        Assert.Equal(0m, Cell(table, "sample-bramhall", "On-site").Value);
        Assert.All(table.Ranking.Standings, s => Assert.False(s.IsOut));
        Assert.NotEqual("", table.Ranking.Verdict.Winner);
        Assert.NotNull(table.Ranking.Flip);
    }

    [Fact]
    public void WithoutTheYearlyFeeTheOfferThatHidesItWouldBeTheCheapest()
    {
        var table = Some.SampleTable();
        var kestrel = Cell(table, "sample-kestrel", "Total cost");
        var others = new[] { Cell(table, "sample-bramhall", "Total cost").Value, Cell(table, "sample-sandvall", "Total cost").Value };
        Assert.True(kestrel.Value > others.Max());
        Assert.True(kestrel.Value - 4_560.00m < others.Min());
    }

    [Fact]
    public void AnotherTermOrQuantityChangesThePricesAndNothingIsReadAgain()
    {
        var year = Some.SampleTable(Samples.Terms with { Months = 12 });

        // One year of the yearly fee instead of three
        Assert.Equal(51_960.00m - 2 * 1_520.00m, Cell(year, "sample-kestrel", "Total cost").Value);
    }

    [Fact]
    public void OtherWeightsGiveAnotherRankingFromTheSameCells()
    {
        var table = Some.SampleTable();
        var flip = table.Ranking.Flip!;
        var weighed = table.Weighed([.. table.Requirements.Select(r => r.Id == flip.Req ? flip.To : r.Weight)]);
        Assert.Equal(flip.Winner, weighed.Ranking.Verdict.Winner);
        Assert.NotEqual(table.Ranking.Verdict.Winner, weighed.Ranking.Verdict.Winner);
        Assert.Same(table.Cells, weighed.Cells);

        // A list of weights of another length changes nothing
        Assert.Same(table, table.Weighed([1, 2, 3]));
    }

    [Fact]
    public void AReaderOfALinkGetsNoIdOfAnOfferNoPlaceInItsTextAndTheSameRanking()
    {
        var table = Some.SampleTable();
        var reader = table.ForReader(isNamed: true);
        Assert.Equal(["a", "b", "c"], reader.Offers.Select(o => o.Id));
        Assert.Equal(table.Offers.Select(o => o.Name), reader.Offers.Select(o => o.Name));
        Assert.All(reader.Cells.SelectMany(c => c).SelectMany(c => c.Evidence), e => Assert.Empty(e.Spans));
        Assert.All(reader.Cells.SelectMany(c => c).SelectMany(c => c.Evidence), e => Assert.Empty(e.BesideSpans));
        Assert.Equal(table.Ranking.Standings.Select(s => s.Total), reader.Ranking.Standings.Select(s => s.Total));
        Assert.Equal("abc"[table.Offers.ToList().FindIndex(o => o.Id == table.Ranking.Verdict.Winner)].ToString(), reader.Ranking.Verdict.Winner);

        var json = JsonSerializer.Serialize(reader, Stored.Json);
        Assert.DoesNotContain("sample-", json, StringComparison.Ordinal);

        // Names that did not pass their check are left out
        Assert.Equal(["Offer A", "Offer B", "Offer C"], table.ForReader(isNamed: false).Offers.Select(o => o.Name));
    }

    [Fact]
    public void TheWordsThatAreCheckedBeforeALinkAreTheWordsThatAReaderSees()
    {
        var table = Some.SampleTable();
        var words = table.Words().ToList();
        var reader = table.ForReader(isNamed: true);
        Assert.All(reader.Requirements, r => Assert.Contains(r.Text, words));
        Assert.All(reader.Cells.SelectMany(c => c).SelectMany(c => c.Evidence), e => Assert.Contains(e.Quote, words));
        Assert.All(reader.Cells.SelectMany(c => c).SelectMany(c => c.Evidence).Where(e => e.Beside.Length > 0), e => Assert.Contains(e.Beside, words));
    }

    [Fact]
    public void WhatAModelSaysOfARequirementThatIsGoneIsDroppedAndAReplyReadTwiceIsCountedOnce()
    {
        var (cost, warranty, days) = (Some.Req("Total cost", Kind.Price), Some.Req("Warranty", Kind.Higher, unit: "months"), Some.Req("Payment term", Kind.Higher, unit: "days"));
        var asked = new[] { cost, warranty, days };
        var board = Board.Empty.WithRequirements(asked).With("o1", [warranty], [new Claim(1, "none")]);
        Assert.Equal([cost.Id, days.Id], board.Missing("o1").Select(r => r.Id));

        // The reply for the other two is read while it is written: first one block, then all of them. What was found earlier for "Warranty" stays
        var rest = new[] { cost, days };
        board = board.With("o1", rest, [new Claim(1, "value", "10")]).With("o1", rest, [new Claim(1, "value", "10"), new Claim(1, "value", "20"), new Claim(2, "none")]);
        Assert.Equal([warranty.Id, cost.Id, cost.Id, days.Id], board.Findings["o1"].Select(f => f.Req));

        // While the model read, the buyer took "Payment term" off the list. Its answer for it, and an answer with a number that was never asked, are dropped
        board = board.WithRequirements([cost, warranty]).With("o1", rest, [new Claim(1, "none"), new Claim(2, "none"), new Claim(9, "none"), new Claim(0, "none")]);
        Assert.Equal([warranty.Id, cost.Id], board.Findings["o1"].Select(f => f.Req));
        Assert.Empty(board.Missing("o1"));
    }

    [Fact]
    public void ARequirementThatIsRewordedLosesWhatWasFoundForTheOldWordingAndAWeightKeepsIt()
    {
        var warranty = Some.Req("Warranty", Kind.Higher, 2, unit: "months");
        var board = Board.Empty.WithRequirements([warranty]).With("o1", [warranty], [new Claim(1, "none")]).WithPick("o1", Prover.PickKey(warranty.Id, 0), 1);

        var weighed = board.WithRequirements([warranty with { Weight = 9, IsMust = true }]);
        Assert.Single(weighed.Findings["o1"]);
        Assert.Single(weighed.Picks["o1"]);

        var reworded = board.WithRequirements([Some.Req("Warranty on the battery", Kind.Higher, 2, unit: "months")]);
        Assert.Empty(reworded.Findings["o1"]);
        Assert.Empty(reworded.Picks["o1"]);
        Assert.Empty(board.WithRequirements([Some.Req("Warranty", Kind.Higher, 2, unit: "years")]).Findings["o1"]);

        // An offer that is gone takes its findings with it
        Assert.Empty(board.Pruned([]).Findings);
    }

    [Fact]
    public void TheListOfRequirementsHasNoDoublesNoEmptyLinesAndFitsATable()
    {
        var many = Enumerable.Range(0, 40).Select(i => Requirements.Tidy($"Requirement {i}", Kind.YesNo, 99, false, "", null)).Append(Requirements.Tidy("Requirement 1", Kind.YesNo, 1, false, "", null)).ToList();
        var tidy = Requirements.Tidy(many);
        Assert.Equal(Requirements.Most, tidy.Count);
        Assert.Single(Requirements.Tidy([many[1], many[1], many[^1]]));
        Assert.All(tidy, r => Assert.Equal(Requirements.MostWeight, r.Weight));
        Assert.Null(Requirements.Tidy(" \t\n ", Kind.YesNo, 1, false, "", null));
        Assert.Null(Requirements.Tidy("?", Kind.YesNo, 1, false, "", null));

        var long_ = Requirements.Tidy(new string('x', 5000) + "\n<b>|", Kind.Lower, -4, true, "days per <week>", -1m)!;
        Assert.Equal(Requirements.LongestText, long_.Text.Length);
        Assert.Equal((0, null), (long_.Weight, long_.Limit));
        Assert.DoesNotContain('<', long_.Unit);

        // A limit belongs to a must-have number. A unit belongs to a number
        Assert.Null(Requirements.Tidy("Warranty", Kind.Higher, 1, false, "months", 24m)!.Limit);
        Assert.Equal(24m, Requirements.Tidy("Warranty", Kind.Higher, 1, true, "months", 24m)!.Limit);
        Assert.Equal("", Requirements.Tidy("On-site", Kind.YesNo, 1, true, "months", 24m)!.Unit);
    }

    [Fact]
    public void TheTermsStayInsideWhatCanBeCounted()
    {
        var tidy = new Terms(-5, 100_000, "ZZZ", 99m).Tidy();
        Assert.Equal((1, Terms.MostMonths, "EUR", 50m), (tidy.Quantity, tidy.Months, tidy.Currency, tidy.VatPercent));
        Assert.Null(new Terms().Tidy().VatPercent);
    }

    [Fact]
    public void NotStatedIsSaidOnlyOfAnOfferThatWasReadToItsEnd()
    {
        var (cost, repair) = (Some.Req("Total cost", Kind.Price, 5), Some.Req("On-site repair", Kind.YesNo, 3, isMust: true));
        var offer = Some.Offer("Laptops EUR 40,000.00 in total.\n\nAn engineer visits your premises.", id: "a");
        var other = Some.Offer("Laptops EUR 41,000.00 in total.\n\nOn-site repair is included.", id: "b");
        Claim[] full = [new Claim(1, "value", "41,000.00", "Laptops EUR 41,000.00 in total"), new Claim(2, "yes", "", "On-site repair is included")];
        var board = Board.Empty.WithRequirements([cost, repair]).Asking("b", [cost, repair], 1).With("b", [cost, repair], full).Asking("a", [cost, repair], 3);

        // Nobody has looked yet: not looked for, not ranked, and not out
        var before = Table.Of(board, [offer, other]);
        Assert.All(before.Cells[0], c => Assert.Equal(State.Pending, c.State));
        Assert.Equal((OutWhy.Unread, 0), (before.Ranking.Standings[0].Out, before.Ranking.Standings[0].Rank));
        Assert.False(before.IsRead);

        // The first of three parts says nothing of the repair. That is not "not stated", and the must-have does not put the offer out. The price from one part is no price to rank by either
        board = board.With("a", [cost, repair], [new Claim(1, "value", "40,000.00", "Laptops EUR 40,000.00 in total"), new Claim(2, "none")], part: 0);
        var part = Table.Of(board, [offer, other]);
        Assert.Equal((State.Stated, true), (part.Cells[0][0].State, part.Cells[0][0].IsPartRead));
        Assert.Equal(State.PartRead, part.Cells[0][1].State);
        Assert.Equal(OutWhy.Unread, part.Ranking.Standings[0].Out);
        Assert.Equal("b", part.Ranking.Verdict.Winner);
        Assert.Equal([1, 2], board.ToRead("a", 3).Keys);
        Assert.Equal([cost.Id, repair.Id], board.Missing("a").Select(r => r.Id));

        // A reply that is still being written does not make its part read
        board = board.With("a", [cost, repair], [new Claim(2, "none")], part: 1, isEnded: false);
        Assert.Equal([0, 1, 2], board.UnreadOf("a", repair.Id).Count == 2 ? [0, .. board.UnreadOf("a", repair.Id)] : []);

        // The other parts are read: now the offer was read to its end, "not stated" is said, and the must-have counts
        board = board.With("a", [cost, repair], [new Claim(1, "none"), new Claim(2, "none")], part: 1).With("a", [cost, repair], [new Claim(1, "none"), new Claim(2, "none")], part: 2);
        var whole = Table.Of(board, [offer, other]);
        Assert.Equal((State.Stated, false, 40_000.00m), (whole.Cells[0][0].State, whole.Cells[0][0].IsPartRead, whole.Cells[0][0].Value));
        Assert.Equal(State.NotStated, whole.Cells[0][1].State);
        Assert.Equal(OutWhy.NotStated, whole.Ranking.Standings[0].Out);
        Assert.True(whole.IsRead);
        Assert.Empty(board.Missing("a"));
    }

    [Fact]
    public void APartThatDoesNotAnswerARequirementIsAskedAgainAndFindingsOfOtherPartsStay()
    {
        var (cost, warranty) = (Some.Req("Total cost", Kind.Price), Some.Req("Warranty", Kind.Higher, unit: "months"));
        var board = Board.Empty.WithRequirements([cost, warranty]).Asking("a", [cost, warranty], 2)
            .With("a", [cost, warranty], [new Claim(1, "value", "10")], part: 0)
            .With("a", [cost, warranty], [new Claim(1, "value", "20"), new Claim(2, "none")], part: 1);

        // The first part's reply left the warranty out, so that part is read again for it, and only for it
        Assert.Equal([0], board.UnreadOf("a", warranty.Id));
        Assert.Empty(board.UnreadOf("a", cost.Id));
        Assert.Equal([warranty.Id], board.ToRead("a", 2)[0].Select(r => r.Id));
        Assert.Equal(["10", "20"], board.Findings["a"].Where(f => f.Req == cost.Id).Select(f => f.Claim.Value));

        // An offer or a requirement that is gone takes its unread parts with it, and a board saved before parts were kept has none
        Assert.Empty(board.Pruned([]).Unread);
        Assert.Empty(board.WithRequirements([cost]).UnreadOf("a", warranty.Id));
        Assert.Empty(JsonSerializer.Deserialize<Board>("""{"requirements":[],"terms":{},"findings":{},"picks":{}}""", Stored.Json)!.Unread);
    }

    [Fact]
    public void APriceSummedFromAPartOfAnOfferIsNoPriceToRankBy()
    {
        // The second part may hold a fee. Until it is read, the offer with the lower sum so far does not win on it
        var cost = Some.Req("Total cost", Kind.Price, 5);
        var (long_, short_) = (Some.Offer("Laptops EUR 40,000.00 in total.", id: "a"), Some.Offer("Laptops EUR 41,000.00 in total.", id: "b"));
        var board = Board.Empty.WithRequirements([cost]).With("b", [cost], [new Claim(1, "value", "41,000.00", "Laptops EUR 41,000.00 in total")])
            .Asking("a", [cost], 2).With("a", [cost], [new Claim(1, "value", "40,000.00", "Laptops EUR 40,000.00 in total")], part: 0);
        var table = Table.Of(board, [long_, short_]);
        Assert.Equal((State.Stated, 40_000.00m), (table.Cells[0][0].State, table.Cells[0][0].Value));
        Assert.Equal(OutWhy.Unread, table.Ranking.Standings[0].Out);
        Assert.Equal("b", table.Ranking.Verdict.Winner);
    }
}
