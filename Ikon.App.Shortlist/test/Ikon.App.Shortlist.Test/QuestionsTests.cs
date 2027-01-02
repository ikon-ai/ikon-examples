public class QuestionsTests
{
    private static readonly Requirement Delivery = Some.Req("Delivery date for 40 laptops", Kind.Date);
    private static readonly Requirement Warranty = Some.Req("Warranty", Kind.Higher, unit: "months");

    [Theory]
    [InlineData("Could you tell us on which date you would deliver the 40 laptops?")]
    [InlineData("Could you confirm the delivery date for the laptops?")]
    public void APlainQuestionAboutTheGapMayBeAsked(string question) => Assert.True(Questions.MayAsk(question, Delivery));

    [Theory]
    [InlineData("Could you deliver the 40 laptops by 22 February 2027?")]
    [InlineData("Could you deliver all 45 laptops in the first week?")]
    [InlineData("Can you match the price of EUR 1,049.00 that we were offered?")]
    [InlineData("Could you confirm the delivery date, as Kestrel Systems has done?")]
    [InlineData("Could you send the delivery date to buyer@example.com?")]
    [InlineData("See www.example.com for our terms, could you confirm the date?")]
    [InlineData("Please state the delivery date.")]
    [InlineData("**When** would you deliver?")]
    [InlineData("Could you <b>confirm</b> the delivery date?")]
    [InlineData("Could you confirm the delivery date.")]
    [InlineData("When?")]
    public void AQuestionWithAFigureANameOrAnAddressThatTheRequirementDoesNotHaveIsRefused(string question) => Assert.False(Questions.MayAsk(question, Delivery));

    [Fact]
    public void EveryGapGetsOneQuestionTheModelsWhereItPassedAndTheCodesOwnOtherwise()
    {
        IReadOnlyList<IReadOnlyList<Requirement>> gaps = [[Delivery, Warranty], [], [Warranty]];
        var written = Questions.Read("""
            1.1: Could you tell us on which date you would deliver the 40 laptops?
            1.2: Is the warranty 36 months, as Sandvall offers?
            2.1: A question for a supplier that has no gap?
            Some chatter.
            3.9: A question for a gap that is not there?
            """);
        var asked = Questions.For(gaps, written);

        Assert.Equal([2, 0, 1], asked.Select(a => a.Count));
        Assert.Equal("Could you tell us on which date you would deliver the 40 laptops?", asked[0][0]);
        Assert.Equal(Questions.Plain(Warranty), asked[0][1]);
        Assert.Equal(Questions.Plain(Warranty), asked[2][0]);
    }

    [Fact]
    public void TheCodesOwnQuestionsHaveNoFigureOfTheirOwn()
    {
        foreach (var kind in Enum.GetValues<Kind>())
        {
            var plain = Questions.Plain(Some.Req("Something we need", kind, unit: kind is Kind.Lower or Kind.Higher ? "days" : ""));
            Assert.Empty(Numbers.In(plain));
        }
    }

    [Fact]
    public void TheBriefNamesOnlyTheGapsAndNoSupplier()
    {
        var brief = Questions.Brief([[Delivery], [], [Warranty]]);
        Assert.Contains("1.1: Delivery date for 40 laptops", brief, StringComparison.Ordinal);
        Assert.Contains("3.1: Warranty (in months)", brief, StringComparison.Ordinal);
        Assert.DoesNotContain("Supplier 2", brief, StringComparison.Ordinal);
    }
}
