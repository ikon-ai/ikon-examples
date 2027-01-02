public class TopicsTests
{
    [Theory]
    [InlineData("30 days | 14 days", "Price and payment", "pay each invoice within 30 days", Topic.Money)]
    [InlineData("EUR 2,000,000 | EUR 500,000", "Liability", "total liability is limited to", Topic.Liability)]
    [InlineData("90 days' written | 30 days' written", "Term", "renews unless notice", Topic.Dates)]
    [InlineData("may terminate this Agreement for any reason", "Termination", "", Topic.Termination)]
    [InlineData("reasonable | best", "General", "use reasonable efforts", Topic.Other)]
    public void TheLikeliestTopicComesFromTheWordsThatChangedAndTheHeading(string changed, string heading, string clause, Topic topic) => Assert.Equal(topic, Topics.Of(changed, heading, clause)[0]);

    [Fact]
    public void AClauseThatDefinesATermIsADefinition() =>
        Assert.Contains(Topic.Definitions, Topics.Of("40,000 | 50,000", "", "\"Minimum Volume\" means 40,000 units of the Goods in each calendar year."));

    [Fact]
    public void AModelChoosesOnlyAmongTheTopicsThatTheWordsAllow()
    {
        IReadOnlyList<Topic> allowed = [Topic.Money, Topic.Dates];
        Assert.Equal(Topic.Dates, Topics.Choose(allowed, "dates"));
        Assert.Equal(Topic.Dates, Topics.Choose(allowed, " Dates "));
        Assert.Equal(Topic.Money, Topics.Choose(allowed, "liability"));
        Assert.Equal(Topic.Dates, Topics.Choose(allowed, "liability, dates"));
        Assert.Equal(Topic.Money, Topics.Choose(allowed, "3"));
        Assert.Equal(Topic.Money, Topics.Choose(allowed, null));
        Assert.Equal([Topic.Other], Topics.Of("reasonable | best", "General", "use efforts"));
    }

    [Fact]
    public void ANotThatWentAndAShallThatBecameAMayAreSeenByCode()
    {
        Assert.Equal(new Signal("notOut", "not", ""), Signals.Of(Words.Diff("shall not be entitled", "shall be entitled")).Single());
        Assert.Equal(new Signal("notIn", "", "without"), Signals.Of(Words.Diff("may assign with consent", "may assign without consent")).Single(s => s.Kind == "notIn"));
        Assert.Equal(new Signal("duty", "shall", "may"), Signals.Of(Words.Diff("The Supplier shall repair", "The Supplier may repair")).Single());
        Assert.Equal(new Signal("number", "90", "30"), Signals.Of(Words.Diff("at least 90 days", "at least 30 days")).Single());
        Assert.Empty(Signals.Of(Words.Diff("shall not pay and shall not deliver", "shall never pay and shall not deliver")));
        Assert.Empty(Signals.Of(null));
    }

    [Fact]
    public void ThePartiesAreTheTwoNamedAtTheTopThatAct()
    {
        Assert.Equal(["Supplier", "Buyer"], Parties.Of(Some.Sample.New));
        Assert.Empty(Parties.Of(Clauses.Of(["Nothing here names anybody.", "It just goes on."])));

        // One party alone is nobody to choose between
        Assert.Empty(Parties.Of(Clauses.Of(["The Supplier shall deliver the goods.", "The Supplier shall invoice them.", "The Supplier shall pack them well."])));
        IReadOnlyList<string> parties = ["Supplier", "Buyer"];
        Assert.Equal("Buyer", Parties.Choose(parties, "buyer."));
        Assert.Equal("", Parties.Choose(parties, "Tamsin"));
        Assert.Equal("", Parties.Choose(parties, "neither"));
    }
}
