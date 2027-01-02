public class ScoringTests
{
    private static readonly Requirement Price = Some.Req("Total cost", Kind.Price, 5);
    private static readonly Requirement Days = Some.Req("Delivery time", Kind.Lower, 3, unit: "days");
    private static readonly Requirement Warranty = Some.Req("Warranty", Kind.Higher, 2, unit: "months");
    private static readonly Requirement OnSite = Some.Req("On-site repair", Kind.YesNo, 2);

    private static Ranking Rank(IReadOnlyList<Requirement> requirements, params (string Offer, decimal?[] Values)[] offers) =>
        Scoring.Rank(requirements, [.. offers.Select(o => o.Offer)], (r, o) => offers.First(x => x.Offer == o).Values[requirements.ToList().FindIndex(x => x.Id == r)]);

    [Fact]
    public void TheLowestPriceGetsAllPointsTheHighestNoneAndTheOthersLieOnTheLineBetween()
    {
        Assert.Equal([1000, 0, 750, 0], Scoring.Points(Kind.Price, [100m, 200m, 125m, null]));
        Assert.Equal([0, 1000, 250], Scoring.Points(Kind.Higher, [12m, 36m, 18m]));
        Assert.Equal([1000, 0, 0], Scoring.Points(Kind.YesNo, [1m, 0m, null]));
        Assert.Equal([1000, 0], Scoring.Points(Kind.Date, [739000m, 739014m]));
    }

    [Fact]
    public void OffersThatStateTheSameAllGetFullPointsAndOneThatStatesNothingGetsNone()
    {
        Assert.Equal([1000, 1000, 0], Scoring.Points(Kind.Lower, [10m, 10m, null]));
        Assert.Equal([0, 0], Scoring.Points(Kind.Price, [null, null]));
    }

    [Theory]
    [InlineData(new[] { 5, 3 }, new[] { 1000, 0 }, 625)]
    [InlineData(new[] { 1, 1, 1 }, new[] { 1000, 0, 0 }, 333)]
    [InlineData(new[] { 1, 1, 1 }, new[] { 1000, 1000, 0 }, 667)]
    [InlineData(new[] { 3, 1 }, new[] { 5, 0 }, 4)]
    [InlineData(new[] { 0, 0 }, new[] { 1000, 1000 }, 0)]
    public void TheTotalIsTheSumOfWeightTimesPointsOverTheSumOfWeightsRoundedHalfUp(int[] weights, int[] points, int total) => Assert.Equal(total, Scoring.Total(weights, points));

    [Fact]
    public void TheBrowsersSumIsTheSameWholeNumberArithmetic()
    {
        // frontend-node/src/lib/shortlist/board.tsx adds up while a weight is dragged: Math.floor((2 * sum + by) / (2 * by)). This test has a C# copy of that formula and compares it with Scoring.Total
        var random = new Random(11);

        for (var i = 0; i < 2000; i++)
        {
            int[] weights = [.. Enumerable.Range(0, 6).Select(_ => random.Next(0, 11))];
            int[] points = [.. Enumerable.Range(0, 6).Select(_ => random.Next(0, 1001))];
            var (sum, by) = (weights.Zip(points, (w, p) => (double)w * p).Sum(), (double)weights.Sum());
            Assert.Equal(by == 0 ? 0 : (int)Math.Floor((2 * sum + by) / (2 * by)), Scoring.Total(weights, points));
        }
    }

    [Fact]
    public void AMustHaveThatIsNotMetPutsAnOfferOutWithItsReason()
    {
        var memory = Some.Req("Memory", Kind.Higher, 1, isMust: true, unit: "GB", limit: 16m);
        var onSite = OnSite with { IsMust = true };
        var budget = Some.Req("Total cost", Kind.Price, 5, isMust: true, limit: 50_000m);
        var ranking = Rank([budget, memory, onSite], ("a", [40_000m, 16m, 1m]), ("b", [40_000m, 8m, 1m]), ("c", [40_000m, 32m, 0m]), ("d", [40_000m, null, 1m]), ("e", [60_000m, 16m, 1m]));

        Assert.Equal([OutWhy.None, OutWhy.UnderLimit, OutWhy.SaysNo, OutWhy.NotStated, OutWhy.OverLimit], ranking.Standings.Select(s => s.Out));
        Assert.Equal(memory.Id, ranking.Standings[1].OutReq);
        Assert.Equal(onSite.Id, ranking.Standings[2].OutReq);
        Assert.Equal([1, 0, 0, 0, 0], ranking.Standings.Select(s => s.Rank));
        Assert.Equal("a", ranking.Verdict.Winner);
    }

    [Fact]
    public void AnOfferThatIsOutDoesNotStretchTheScaleOfTheOthers()
    {
        var must = OnSite with { IsMust = true };

        // "c" is far cheaper and out. Between the two that are in, the cheaper gets all points and the dearer none
        var ranking = Rank([Price, must], ("a", [100m, 1m]), ("b", [200m, 1m]), ("c", [1m, 0m]));
        Assert.Equal(1000, ranking.Standings[0].Points[0]);
        Assert.Equal(0, ranking.Standings[1].Points[0]);
        Assert.Equal(0, ranking.Standings[2].Total);
    }

    [Fact]
    public void TheWinnerLeadsByTheDifferenceOfTheTotalsAndTheDeciderGivesMostOfIt()
    {
        // a: price 1000 x 5, days 0 x 3 = 625. b: price 0, days 1000 x 3 = 375
        var ranking = Rank([Price, Days], ("a", [100m, 20m]), ("b", [200m, 10m]));
        Assert.Equal(("a", "b", 250, Price.Id), (ranking.Verdict.Winner, ranking.Verdict.RunnerUp, ranking.Verdict.Margin, ranking.Verdict.Decider));
        Assert.Equal([625, 375], ranking.Standings.Select(s => s.Total));
        Assert.Equal([1, 2], ranking.Standings.Select(s => s.Rank));
    }

    [Fact]
    public void TwoOffersLevelAtTheTopHaveNoWinner()
    {
        var level = Rank([Price with { Weight = 3 }, Days], ("a", [100m, 20m]), ("b", [200m, 10m]));
        Assert.Equal("", level.Verdict.Winner);
        Assert.Equal([1, 1], level.Standings.Select(s => s.Rank));
        Assert.Null(level.Flip);

        Assert.Equal("", Rank([Price with { Weight = 0 }], ("a", [100m]), ("b", [200m])).Verdict.Winner);
    }

    [Fact]
    public void TheNearestSingleWeightChangeThatTakesTheLeadAwayIsFoundAndATieIsCalledATie()
    {
        // a leads 625 to 375 with weights 5 and 3. Price from 5 to 3 makes them level, two steps away: nobody wins then, and the page must not say that nothing would change. Another winner is three steps away
        var ranking = Rank([Price, Days], ("a", [100m, 20m]), ("b", [200m, 10m]));
        Assert.Equal(new Flip(Price.Id, 5, 3, ""), ranking.Flip);

        // A weight that leaves nothing scored is no tie
        Assert.Null(Rank([Price], ("a", [100m]), ("b", [200m])).Flip);

        // Three offers, so that the points are not all or nothing: a has 1000 and 0, b has 400 and 1000. With price at 4 and days at 2, a leads 4000 to 3600.
        // One step is enough: price at 3 gives b 3200 to 3000. Days at 3 does it too, and the first requirement in the list is named. No weight is nearer, and none makes them level
        var outright = Rank([Price with { Weight = 4 }, Days with { Weight = 2 }], ("a", [100m, 20m]), ("b", [160m, 10m]), ("c", [200m, 20m]));
        Assert.Equal("a", outright.Verdict.Winner);
        Assert.Equal(new Flip(Price.Id, 4, 3, "b"), outright.Flip);
    }

    [Fact]
    public void NoFlipIsNamedWhenNoSingleWeightChangesTheWinner()
    {
        // a is better or level in everything
        var ranking = Rank([Price, Days, OnSite], ("a", [100m, 10m, 1m]), ("b", [200m, 20m, 1m]));
        Assert.Equal("a", ranking.Verdict.Winner);
        Assert.Null(ranking.Flip);
    }

    [Fact]
    public void ARequirementOfWeightNoughtIsShownAndDoesNotCount()
    {
        var ranking = Rank([Price, Days with { Weight = 0 }], ("a", [100m, 20m]), ("b", [200m, 10m]));
        Assert.Equal([1000, 0], ranking.Standings.Select(s => s.Total));
        Assert.Equal(1000, ranking.Standings[1].Points[1]);
    }

    [Theory]
    [InlineData(918, "91.8")]
    [InlineData(1000, "100.0")]
    [InlineData(5, "0.5")]
    [InlineData(0, "0.0")]
    public void TenthsAreWrittenWithOneDecimal(int tenths, string shown) => Assert.Equal(shown, Scoring.Shown(tenths));

    [Fact]
    public void AMustHaveThatWasNotProvenOrHasTwoReadingsSaysSoAndNotThatTheOfferDoesNotStateIt()
    {
        var memory = Some.Req("Memory", Kind.Higher, 1, isMust: true, unit: "GB");
        Ranking Rank(Gap gap) => Scoring.Rank([memory], ["a", "b"], (_, o) => o == "a" ? new Said(null, gap) : new Said(16m));

        Assert.Equal(OutWhy.NotStated, Rank(Gap.NotStated).Standings[0].Out);
        Assert.Equal(OutWhy.NotProven, Rank(Gap.NotProven).Standings[0].Out);
        Assert.Equal(OutWhy.TwoReadings, Scoring.Must(memory, new Said(null, Gap.TwoReadings)));
    }

    [Fact]
    public void AnOfferThatNobodyHasReadIsNotRankedNotPutOutAndDoesNotStretchTheScale()
    {
        var must = OnSite with { IsMust = true };
        var ranking = Scoring.Rank([Price, must], ["a", "b", "c"], (r, o) => o == "c" ? new Said(null, Gap.Unread) : r == Price.Id ? new Said(o == "a" ? 100m : 200m) : new Said(1m));
        Assert.Equal((OutWhy.Unread, 0, 0), (ranking.Standings[2].Out, ranking.Standings[2].Rank, ranking.Standings[2].Total));
        Assert.Equal("a", ranking.Verdict.Winner);
        Assert.Equal([1, 2, 0], ranking.Standings.Select(s => s.Rank));

        // A cell that is not scored and is no must-have holds nothing up
        var unweighted = Scoring.Rank([Price, Days with { Weight = 0 }], ["a", "b"], (r, o) => r == Price.Id ? new Said(o == "a" ? 100m : 200m) : new Said(null, Gap.Unread));
        Assert.All(unweighted.Standings, s => Assert.Equal(OutWhy.None, s.Out));
    }

    [Fact]
    public void AnOfferThatIsUnreadOnlyInAScoredRequirementThatIsNoMustHaveIsNotRankedEither()
    {
        var ranking = Scoring.Rank([Price, Days], ["a", "b", "c"], (r, o) => r == Price.Id && o == "c" ? new Said(null, Gap.Unread) : new Said(o == "a" ? 100m : 200m));
        Assert.Equal([OutWhy.None, OutWhy.None, OutWhy.Unread], ranking.Standings.Select(s => s.Out));
    }

    [Fact]
    public void AnOfferWithAScoredCellThatHasTwoReadingsIsHeldOutOfTheRankingUntilTheBuyerChooses()
    {
        // b is best in everything but its price, which is one of two. It led the table with 0 points for price before: a headline that names a winner whose price is unknown is wrong
        Ranking Rank(int priceWeight, bool isMust = false) => Scoring.Rank([Price with { Weight = priceWeight, IsMust = isMust }, Days, OnSite], ["a", "b", "c"],
            (r, o) => o == "b" && r == Price.Id ? new Said(null, Gap.TwoReadings) : r == Price.Id ? new Said(o == "a" ? 100m : 200m) : new Said(o == "b" ? 1m : o == "a" ? 5m : 9m));

        var held = Rank(5);
        Assert.Equal((OutWhy.TwoReadings, Price.Id, 0, 0), (held.Standings[1].Out, held.Standings[1].OutReq, held.Standings[1].Rank, held.Standings[1].Total));
        Assert.Equal("a", held.Verdict.Winner);
        Assert.NotEqual("b", held.Flip?.Winner);

        // It does not stretch the scale of the others, and a must-have does not put it out
        Assert.Equal([1, 0, 2], held.Standings.Select(s => s.Rank));
        Assert.Equal(OutWhy.TwoReadings, Rank(0, isMust: true).Standings[1].Out);

        // A cell that is not scored and is no must-have holds nothing up
        Assert.Equal(OutWhy.None, Rank(0).Standings[1].Out);
        Assert.Equal("b", Rank(0).Verdict.Winner);

        // An offer that is also unread is named as unread first: reading comes before choosing
        var both = Scoring.Rank([Price, Days], ["a"], (r, _) => r == Price.Id ? new Said(null, Gap.TwoReadings) : new Said(null, Gap.Unread));
        Assert.Equal(OutWhy.Unread, both.Standings[0].Out);
    }
}
