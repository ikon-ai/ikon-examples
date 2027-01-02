public class SearchTests
{
    [Fact]
    public void EveryBlockIsInExactlyOnePassageInOrder()
    {
        foreach (var indexed in Some.Shelf)
        {
            var blocks = indexed.Passages.SelectMany(p => Enumerable.Range(p.First, p.Last - p.First + 1)).ToList();

            Assert.Equal(Enumerable.Range(0, indexed.Doc.Blocks.Count), blocks);
        }
    }

    [Fact]
    public void APassageHasASizeAndAHeadingStaysWithItsText()
    {
        foreach (var indexed in Some.Shelf)
        {
            Assert.True(indexed.Passages.Count >= 5);
            Assert.All(indexed.Passages, p => Assert.True(p.Chars <= Chunks.Most));

            // No passage but the last ends on a heading, which would cut it off from the text under it
            Assert.All(indexed.Passages.SkipLast(1), p => Assert.False(indexed.Doc.Blocks[p.Last].IsHeading));
        }
    }

    [Fact]
    public void AHeadingBeginsAPassage()
    {
        // The paragraph before the heading is too short to close its passage by size, so only the heading does
        var doc = Some.Doc($"{string.Concat(Enumerable.Repeat("An opening sentence of some length. ", 12))}\n\n## Notice\n\nNotice is given in writing at the end of a month.");

        var passages = Chunks.Of(doc);

        Assert.Equal(2, passages.Count);
        Assert.True(doc.Blocks[passages[1].First].IsHeading);
        Assert.Equal("Notice\nNotice is given in writing at the end of a month.", passages[1].Text);
    }

    [Theory]
    [InlineData("How many days of annual leave do I get?", "sample-handbook", "25 days of paid annual leave")]
    [InlineData("What is the penalty for a late delivery?", "sample-contract", "0.5% of the value of the late goods")]
    [InlineData("Who may drive a forklift?", "sample-safety", "valid company forklift licence")]
    [InlineData("When are invoices paid?", "sample-contract", "paid within 45 days")]
    [InlineData("What do I do when the fire alarm sounds?", "sample-safety", "assembly point B")]
    public void OneOfTheThreeLikeliestPassagesHoldsTheAnswer(string question, string doc, string words)
    {
        var found = Search.For(question, Some.Shelf);

        Assert.Contains(found.Take(3), p => p.Doc.Id == doc && p.Text.Contains(words, StringComparison.Ordinal));
    }

    [Fact]
    public void AQuestionThatSharesNoWordWithTheDocumentsFindsNothing()
    {
        Assert.Empty(Search.For("Which planets have rings?", Some.Shelf));
        Assert.Empty(Search.For("what is it", Some.Shelf));
    }

    [Fact]
    public void TheBudgetLimitsWhatAModelIsGiven()
    {
        var all = Search.For("delivery supplier buyer employee warehouse", Some.Shelf, budget: 1_000_000, most: 1000);
        var few = Search.For("delivery supplier buyer employee warehouse", Some.Shelf, budget: 3000, most: 1000);
        var three = Search.For("delivery supplier buyer employee warehouse", Some.Shelf, budget: 1_000_000, most: 3);

        Assert.True(all.Count > 8);
        Assert.True(few.Sum(p => p.Chars) <= 3000);
        Assert.Equal(all.Take(few.Count), few);
        Assert.Equal(3, three.Count);
    }

    [Theory]
    [InlineData("deliveries", "delivery")]
    [InlineData("delivered", "delivery")]
    [InlineData("invoices", "invoice")]
    [InlineData("carried", "carry")]
    [InlineData("days", "day")]
    [InlineData("rates", "rate")]
    [InlineData("rated", "rate")]
    [InlineData("employees", "employee")]
    [InlineData("dates", "date")]
    [InlineData("rules", "rule")]
    [InlineData("fines", "fine")]
    [InlineData("fees", "fee")]
    [InlineData("boxes", "box")]
    [InlineData("classes", "class")]
    [InlineData("notices", "noticed")]
    public void FormsOfAWordAreOneWord(string a, string b)
    {
        Assert.Equal(Search.Stem(b), Search.Stem(a));
    }

    [Theory]
    [InlineData("day", "date")]
    [InlineData("fine", "find")]
    public void DifferentWordsStayDifferent(string a, string b)
    {
        Assert.NotEqual(Search.Stem(b), Search.Stem(a));
    }

    [Fact]
    public void AQuestionInTheSingularFindsThePlural()
    {
        IReadOnlyList<Indexed> shelf = [Some.Indexed("Interest rates are fixed for two years.\n\nFines are paid within a month.")];

        Assert.NotEmpty(Search.For("What is the rate?", shelf));
        Assert.NotEmpty(Search.For("Is there a fine?", shelf));
    }
}
