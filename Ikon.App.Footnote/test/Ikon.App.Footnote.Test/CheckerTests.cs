public class CheckerTests
{
    private static readonly IReadOnlyList<Indexed> House = [Some.Indexed(Some.House)];

    [Fact]
    public void ASentenceWithItsQuoteIsShownWithAFootnoteAtTheExactWords()
    {
        var checker = Some.Checker("How much leave is there?", House);

        Assert.Null(checker.Take(new Claim("Full-time employees get 25 days of paid leave a year.", "Full-time employees earn 25 days of paid annual leave", 0)));

        var answer = checker.Answer(isDone: true);
        var sentence = Assert.Single(answer.Sentences);
        var note = Assert.Single(answer.Notes);
        Assert.Equal(note.Number, sentence.Note);
        Assert.Equal("Full-time employees earn 25 days of paid annual leave", note.Quote);
        Assert.Equal(0, answer.RefusedCount);

        var span = Assert.Single(note.Spans);
        Assert.Equal(note.Quote, House[0].Doc.Blocks[span.Block].Text[span.Start..span.End]);
    }

    [Fact]
    public void ASentenceWhoseQuoteIsNotInTheDocumentIsRefusedAndCounted()
    {
        var checker = Some.Checker("How much leave is there?", House);

        Assert.Equal(Why.Quote, checker.Take(new Claim("Employees get 30 days of leave.", "Full-time employees earn 30 days of paid annual leave", 0)));
        Assert.Equal(Why.Quote, checker.Take(new Claim("Leave can be sold back to the company.", "Unused leave may be sold back to the company", 0)));

        var answer = checker.Answer(isDone: true);
        Assert.Empty(answer.Sentences);
        Assert.Empty(answer.Notes);
        Assert.Equal(2, answer.RefusedCount);
        Assert.Equal(new Refusal(Why.Quote, 2), Assert.Single(answer.Refused));
    }

    [Fact]
    public void ARealQuoteDoesNotCarryANumberItDoesNotHave()
    {
        var checker = Some.Checker("How much leave is there?", House);

        // The quote is in the document, and the sentence says more than it
        Assert.Equal(Why.Number, checker.Take(new Claim("Employees earn 25 days, and 30 after five years.", "Full-time employees earn 25 days of paid annual leave", 0)));
        Assert.Equal(Why.Date, checker.Take(new Claim("Unused days must be taken by 31 June.", "they must be taken by 31 March", 0)));
        Assert.Equal(Why.Number, checker.Take(new Claim("Unused days must be taken by 30 March.", "they must be taken by 31 March", 0)));
        Assert.Equal(Why.Name, checker.Take(new Claim("Large orders are signed by Anna Berg.", "need the signature of Marta Lindqvist", 0)));
        Assert.Empty(checker.Answer(isDone: true).Sentences);
    }

    [Fact]
    public void ANameMayStandInThePassageAroundTheQuoteButANumberMayNot()
    {
        var checker = Some.Checker("Who signs large orders?", House);

        // "Marta Lindqvist" and "45" are both in the paragraph, and neither is in the quoted words
        Assert.Null(checker.Take(new Claim("Marta Lindqvist signs for large orders.", "Orders over 10 000 euros need the signature", 0)));
        Assert.Equal(Why.Number, checker.Take(new Claim("Large orders need a signature within 45 days.", "Orders over 10 000 euros need the signature", 0)));
        Assert.Equal(Why.Name, checker.Take(new Claim("Large orders are signed by Anna Berg.", "Orders over 10 000 euros need the signature", 0)));
    }

    [Fact]
    public void TheNumbersAreReadFromTheDocumentNotFromWhatTheModelCalledItsQuote()
    {
        var checker = Some.Checker("When are invoices paid?", House);

        // The document's words differ from the model's only in a gap, and it is the document's that are kept
        Assert.Null(checker.Take(new Claim("Invoices are paid within 45 days.", "Invoices  are paid within 45 days", 0)));
        Assert.Equal("Invoices are paid within 45 days", checker.Answer(true).Notes[0].Quote);
    }

    [Theory]
    [InlineData("paid", true)]
    [InlineData("of paid", true)]
    [InlineData("days of paid", false)]
    public void AQuoteOfAWordOrTwoProvesNothing(string quote, bool isRefused)
    {
        Assert.Equal(isRefused ? Why.Length : null, Some.Checker("q", House).Take(new Claim("Leave is paid for everybody.", quote, 0)));
    }

    [Theory]
    [InlineData(80, false)]
    [InlineData(81, true)]
    public void AQuoteMayHaveEightyWords(int words, bool isRefused)
    {
        var text = string.Join(" ", Enumerable.Range(1, 120).Select(i => $"word{(char)('a' + (i % 26))}{(char)('a' + (i / 26))}")) + ".";
        var shelf = (IReadOnlyList<Indexed>)[Some.Indexed(text)];
        var quote = string.Join(" ", text.Split(' ').Take(words));

        Assert.Equal(isRefused ? Why.Length : null, Some.Checker("q", shelf).Take(new Claim("It lists many words in a row.", quote, 0)));
    }

    [Fact]
    public void AQuoteThatHoldsHalfANumberIsNotInTheDocument()
    {
        var checker = Some.Checker("What is the penalty?", House);

        // "5% of the value of the late goods" is in the document letter for letter, inside "0.5% of the value of the late goods"
        Assert.Equal(Why.Quote, checker.Take(new Claim("The penalty is 5% of the value of the late goods.", "5% of the value of the late goods", 0)));
        Assert.Equal(Why.Quote, checker.Take(new Claim("Orders over 10 euros need a signature.", "Orders over 10", 0)));
        Assert.Empty(checker.Answer(true).Sentences);
    }

    [Fact]
    public void ASentenceThatWasRefusedIsShownWhenItComesAgainWithAQuoteThatProvesIt()
    {
        var checker = Some.Checker("When are invoices paid?", House);

        Assert.Equal(Why.Quote, checker.Take(new Claim("Invoices are paid within 45 days.", "Invoices are always paid within 45 days", 0)));
        Assert.Null(checker.Take(new Claim("Invoices are paid within 45 days.", "Invoices are paid within 45 days", 0)));
        Assert.Null(checker.Take(new Claim("Invoices are paid within 45 days.", "Invoices are paid within 45 days", 0)));

        var answer = checker.Answer(true);
        Assert.Single(answer.Sentences);
        Assert.Equal(1, answer.RefusedCount);
    }

    [Fact]
    public void AQuoteAsLongAsAPageIsRefused()
    {
        var text = string.Join(" ", Enumerable.Range(1, 120).Select(i => $"word{i}")) + ".";
        var shelf = (IReadOnlyList<Indexed>)[Some.Indexed(text)];

        Assert.Equal(Why.Length, Some.Checker("q", shelf).Take(new Claim("It lists many words in a row.", text, 0)));
    }

    [Theory]
    [InlineData("See https://example.com for the rules on leave.")]
    [InlineData("**Leave** is paid for <b>everybody</b> here.")]
    [InlineData("Leave.")]
    public void ASentenceWithALinkOrMarkupIsRefused(string sentence)
    {
        Assert.Equal(Why.Shape, Some.Checker("q", House).Take(new Claim(sentence, "Full-time employees earn 25 days of paid annual leave", 0)));
    }

    [Fact]
    public void AnAnswerHasAtMostSixSentencesAndTheSameSentenceOnce()
    {
        var checker = Some.Checker("q", House);
        var quotes = new[]
        {
            "Full-time employees earn 25 days of paid annual leave", "Up to five unused days may be carried over", "they must be taken by 31 March", "Invoices are paid within 45 days",
            "Only trained staff may enter the battery room", "The eye-wash station is tested every Monday", "up to a maximum of 10% of that value",
        };

        for (var i = 0; i < quotes.Length; i++)
        {
            var why = checker.Take(new Claim($"The rules say: {quotes[i].ToLowerInvariant().Replace("monday", "Monday").Replace("march", "March")}.", quotes[i], 0));
            Assert.Equal(i < Checker.MostSentences ? null : Why.TooMany, why);
        }

        Assert.Null(checker.Take(new Claim("The rules say: invoices are paid within 45 days.", quotes[3], 0)));
        var answer = checker.Answer(true);
        Assert.Equal(Checker.MostSentences, answer.Sentences.Count);
        Assert.Equal(1, answer.RefusedCount);
    }

    [Fact]
    public void TwoSentencesOnTheSameWordsShareAFootnote()
    {
        var checker = Some.Checker("q", House);
        checker.Take(new Claim("Invoices are paid within 45 days.", "Invoices are paid within 45 days", 0));
        checker.Take(new Claim("The time for paying an invoice is 45 days.", "Invoices are paid within 45 days", 0));
        checker.Take(new Claim("The battery room is for trained staff only.", "Only trained staff may enter the battery room", 0));

        var answer = checker.Answer(true);
        Assert.Equal([1, 1, 2], answer.Sentences.Select(s => s.Note));
        Assert.Equal([1, 2], answer.Notes.Select(n => n.Number));
    }

    [Fact]
    public void WordsThatStandInTwoDocumentsAreTakenFromThePassageNamed()
    {
        IReadOnlyList<Indexed> shelf = [Some.Indexed("Notice is given in writing by the tenant.", "Lease", "a"), Some.Indexed("An opening paragraph that is long enough.\n\nNotice is given in writing by the employee.", "Contract", "b")];
        var passages = shelf.SelectMany(d => d.Passages).ToList();
        var checker = new Checker("How is notice given?", passages, shelf);

        checker.Take(new Claim("Notice is given in writing.", "Notice is given in writing", passages.Count));
        checker.Take(new Claim("Notice must be in writing.", "Notice is given in writing", 1));

        Assert.Equal(["b", "a"], checker.Answer(true).Notes.Select(n => n.Doc));
    }

    [Fact]
    public void AReaderOfALinkGetsTheQuotedWordsAndNoPlaceInTheDocument()
    {
        var checker = Some.Checker("When are invoices paid?", House);
        checker.Take(new Claim("Invoices are paid within 45 days.", "Invoices are paid within 45 days", 0));
        var answer = checker.Answer(true);

        var named = answer.ForReader(isNamed: true);
        var unnamed = answer.ForReader(isNamed: false);

        // The owner's own answer has the document's id and the place of the words, which the page needs to light them
        Assert.Equal("d1", Assert.Single(answer.Notes).Doc);
        Assert.NotEmpty(answer.Notes[0].Spans);

        var note = Assert.Single(named.Notes);
        Assert.Equal(("", "Rules", "Invoices are paid within 45 days"), (note.Doc, note.DocName, note.Quote));
        Assert.Empty(note.Spans);
        Assert.Equal("", Assert.Single(unnamed.Notes).DocName);

        // Of the document, a reader gets the quoted words and not one more: the sentence after them in the same paragraph is not there
        var sent = JsonSerializer.Serialize(named, Stored.Json);
        Assert.DoesNotContain("Marta", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("d1", sent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWordsThatAreCheckedBeforeALinkAreTheWordsAReaderSees()
    {
        var checker = Some.Checker("When are invoices paid?", House);
        checker.Take(new Claim("Invoices are paid within 45 days.", "Invoices are paid within 45 days", 0));
        var answer = checker.Answer(true);

        Assert.Equal(["When are invoices paid?", "Invoices are paid within 45 days.", "Invoices are paid within 45 days"], answer.Words());
        Assert.Equal(["Rules"], answer.Names());
    }

    [Fact]
    public void TheReadyAnswerOfTheFirstPageIsBorneOutByTheSamples()
    {
        var draft = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", Path.GetFileName(Samples.FirstDraft)));
        var passages = Search.For(Samples.First, Some.Shelf);
        var checker = new Checker(Samples.First, passages, Some.Shelf);

        var refused = Draft.Read(draft, isEnded: true).Select(checker.Take).Count(w => w != null);

        Assert.Equal(0, refused);
        Assert.True(checker.Answer(true).Sentences.Count >= 3);
    }
}
