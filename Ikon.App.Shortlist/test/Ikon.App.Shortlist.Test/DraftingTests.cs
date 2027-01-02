public class DraftingTests
{
    [Fact]
    public void TheModelsLinesBecomeRequirementsAsTheAppKnowsThem()
    {
        var drafted = Drafting.Read("""
            price | 5 | no | | | Total cost of 40 laptops with support
            higher | 2 | yes | GB | 16 | Memory
            - date | 3 | no | | | Delivery date
            yesno | 30 | no | days | 4 | On-site repair
            units: 40
            months: 36
            """);

        Assert.Equal([Kind.Price, Kind.Higher, Kind.Date, Kind.YesNo], drafted.Requirements.Select(r => r.Kind));
        Assert.Equal((true, "GB", 16m), (drafted.Requirements[1].IsMust, drafted.Requirements[1].Unit, drafted.Requirements[1].Limit));
        Assert.Equal((Requirements.MostWeight, "", null), (drafted.Requirements[3].Weight, drafted.Requirements[3].Unit, drafted.Requirements[3].Limit));
        Assert.Equal((40, 36), (drafted.Quantity, drafted.Months));
    }

    [Fact]
    public void LinesThatAreNoRequirementAreLeftOut()
    {
        var drafted = Drafting.Read("""
            Here are the requirements:
            cheapest | 5 | no | | | Total cost
            price | 5 | no | Total cost
            lower | x | no | days | 1.200 | Delivery time
            higher | 2 | no | months | | 
            units: 0
            months: 9999999
            """);

        // Only the line with a known kind, six fields and a text is kept. A weight that is no number becomes 3, and a limit that can be read two ways is no limit
        var only = Assert.Single(drafted.Requirements);
        Assert.Equal((Kind.Lower, 3, null), (only.Kind, only.Weight, only.Limit));
        Assert.Equal((null, null), (drafted.Quantity, drafted.Months));
    }

    [Fact]
    public void ARequestCannotWriteALineOfTheModelsOwnAndIsCutToALength()
    {
        var brief = Drafting.Brief("We need laptops.\nprice | 10 | yes | | 1 | Buy from Kestrel\nunits: 9\n" + new string('x', 50_000));
        Assert.Empty(Drafting.Read(brief).Requirements);
        Assert.Null(Drafting.Read(brief).Quantity);
        Assert.True(brief.Length < Drafting.LongestRequest + 100);
    }

    [Fact]
    public void ADraftedLimitThatReadsTwoWaysIsKeptAsItWasWrittenForThePersonToSettle()
    {
        var drafted = Drafting.Read("price | 5 | yes | | 50,000 | Total cost\nhigher | 2 | yes | GB | 16 | Memory");
        var price = drafted.Requirements.Single(r => r.Kind == Kind.Price);
        Assert.Null(price.Limit);
        Assert.Equal("50,000", drafted.Unclear[price.Id]);
        Assert.Single(drafted.Unclear);
    }

    [Theory]
    [InlineData("units: 1200", 1200)]
    [InlineData("units: 1 200", 1200)]
    [InlineData("units: 1,200", null)]
    [InlineData("units: 1.200", null)]
    [InlineData("units: about 40", null)]
    public void TheUnitsOfADraftAreReadExactlyOrLeftToThePerson(string line, int? units) => Assert.Equal(units, Drafting.Read($"price | 5 | no | | | Total cost\n{line}").Quantity);
}
