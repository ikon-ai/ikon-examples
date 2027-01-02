public class FiguresTests
{
    private static decimal[] Of(string text) => [.. Figures.In(text).Select(f => f.Value)];

    [Fact]
    public void ReadsNumbersInDigitsAndWords()
    {
        (string Text, decimal[] Expected)[] cases =
        [
            ("I can do 46", [46]), ("that is 1,200 boxes", [1200]), ("1.200.000 in all", [1200000]), ("a rate of 4.5 percent", [4.5m]), ("a rate of 0.125 percent", [0.125m]),
            ("forty-six a thousand", [46, 1000]), ("forty six", [46]), ("a hundred and twenty", [120]), ("two thousand five hundred", [2500]), ("four point five percent", [4.5m]),
            ("six and a half", [6.5m]), ("7 and a half percent", [7.5m]), ("6½ percent", [6.5m]), ("half a percent", [0.5m]), ("3 thousand", [3000]), ("ninety nine euros", [99]),
        ];

        foreach (var (text, expected) in cases)
        {
            Assert.Equal(expected, Of(text));
        }
    }

    [Fact]
    public void AMarkEndsANumber()
    {
        // Added up, "weeks five, six and seven" would put an eleven on the table that nobody said
        Assert.Equal([5m, 6m, 7m], Of("in weeks five, six and seven"));
        Assert.Equal([48.2m, 45.5m], Of("48.2 45.5"));
        Assert.Equal([12m, 500m], Of("12 500"));
    }

    [Fact]
    public void TwoUnitsInARowAreTwoNumbers()
    {
        Assert.Equal([5m, 6m], Of("five six"));

        // Tens take a unit from one to nine and nothing else, or "twenty twelve" would be thirty-two
        Assert.Equal([20m, 12m], Of("twenty twelve"));
        Assert.Equal([40m, 0m], Of("forty zero"));
    }

    [Fact]
    public void OrdinaryWordsAreNoNumbers()
    {
        Assert.Empty(Of("a deal is a deal and that works for everyone"));
        Assert.Equal("4.5", Figures.Plain(4.5m));
        Assert.Equal("46", Figures.Plain(46.0m));
    }

    [Fact]
    public void KeepsWhatStandsAroundANumber()
    {
        var figure = Figures.In("we pay €46 a thousand")[0];
        Assert.Equal("€", figure.Before);
        Assert.Equal("a", figure.Next);
        Assert.True(figure.IsWritten);
        Assert.False(Figures.In("forty weeks")[0].IsWritten);
    }
}

public class WordsTests
{
    [Theory]
    [InlineData("What would make this work for you?", Asking.Open)]
    [InlineData("what would make this work for you", Asking.Open)]
    [InlineData("So, how has delivery been", Asking.Open)]
    [InlineData("Tell me about your present supplier.", Asking.Open)]
    [InlineData("Okay, walk me through what happened", Asking.Open)]
    [InlineData("How much can you pay", Asking.Closed)]
    [InlineData("how many people would use it", Asking.Closed)]
    [InlineData("Can you do forty-six", Asking.Closed)]
    [InlineData("When do you need the boxes?", Asking.Closed)]
    [InlineData("And is that your final number", Asking.Closed)]
    [InlineData("You can do forty-six?", Asking.Closed)]
    [InlineData("We never deliver late.", Asking.None)]
    [InlineData("What I need is a fair price.", Asking.None)]
    [InlineData("How we work is simple.", Asking.None)]
    [InlineData("Can do.", Asking.None)]
    [InlineData("Okay?", Asking.None)]
    [InlineData("Is fine by me", Asking.None)]
    // Without a question mark, which a recognizer may leave out
    [InlineData("When do you need the boxes", Asking.Closed)]
    [InlineData("Who else has to sign this", Asking.Closed)]
    [InlineData("Where do you store them", Asking.Closed)]
    // "When" at the start of a statement asks nothing
    [InlineData("When we deliver, we always call first", Asking.None)]
    [InlineData("When you order a thousand, we print in-house", Asking.None)]
    // A clause after a comma can be the question
    [InlineData("Thanks for seeing me, what matters most to you?", Asking.Open)]
    [InlineData("I see, so what would work for you?", Asking.Open)]
    [InlineData("I see, so what would work for you", Asking.Open)]
    [InlineData("Thank you for that, what would help?", Asking.Open)]
    [InlineData("Marit, what would make this easier for you", Asking.Open)]
    [InlineData("What matters to us is quality", Asking.None)]
    [InlineData("How nice of you to say so", Asking.None)]
    [InlineData("What kind of boxes are you after", Asking.Open)]
    public void TellsAnOpenQuestionFromAClosedOneAndFromAStatement(string sentence, Asking expected) => Assert.Equal(expected, Words.Ask(Assert.Single(Words.Sentences(sentence))));

    [Fact]
    public void CountsTheQuestionsOfAWholeTurn()
    {
        Assert.Equal((1, 2), Words.Questions("I see. What matters most to you here? Is it the date? We can be flexible. Could you live with forty-six"));
        Assert.Equal((0, 0), Words.Questions("We never deliver late. Our plant runs two shifts."));
    }

    [Fact]
    public void CountsFillersAsWholeWordsAndPhrases()
    {
        Assert.Equal(4, Words.FillerCount("and, um, we have a line which, you know, basically doubled it, um"));

        // "summer" has "um" in it and "likely" is no "like"
        Assert.Equal(0, Words.FillerCount("This summer the umbrella order is likely to grow"));
        Assert.Equal(2, Words.FillerCount("I mean, it is sort of new"));

        // Ordinary speech with the same words
        Assert.Equal(0, Words.FillerCount("What kind of boxes do you need?"));
        Assert.Equal(0, Words.FillerCount("That is kind of you."));
        Assert.Equal(0, Words.FillerCount("Do you know the price of a pallet?"));
    }

    [Theory]
    [InlineData("Deal.", Taking.Yes)]
    [InlineData("Okay, we have a deal", Taking.Yes)]
    [InlineData("All right, deal then.", Taking.Yes)]
    [InlineData("I'll take it", Taking.Yes)]
    [InlineData("Agreed, thank you.", Taking.Yes)]
    // Polite words that may or may not take the number: the other side asks
    [InlineData("That works for me.", Taking.Maybe)]
    [InlineData("Sounds good.", Taking.Maybe)]
    [InlineData("I agree.", Taking.Maybe)]
    [InlineData("No deal.", Taking.No)]
    [InlineData("That's not a deal I can take", Taking.No)]
    [InlineData("Deal, if you add delivery", Taking.No)]
    [InlineData("That works only with a guarantee", Taking.No)]
    [InlineData("Do we have a deal?", Taking.No)]
    [InlineData("That is a great deal of money", Taking.No)]
    [InlineData("I can't do that", Taking.No)]
    // "Deal", "agree" and "sounds good" in other senses
    [InlineData("I'd like to reach a deal today", Taking.No)]
    [InlineData("I agree, that is frustrating", Taking.No)]
    [InlineData("I'll deal with this personally", Taking.No)]
    [InlineData("I agree that the budget matters", Taking.No)]
    [InlineData("I agree it has been a hard year", Taking.No)]
    [InlineData("This order is a big deal for us", Taking.No)]
    [InlineData("I want to find a deal that works for both of us", Taking.No)]
    // What follows an acceptance can undo it
    [InlineData("Sounds good. When do you need the boxes?", Taking.No)]
    [InlineData("Okay, deal. If you pay for the shipping.", Taking.No)]
    [InlineData("Deal. No, wait.", Taking.No)]
    public void KnowsWhatTakesAnOffer(string text, Taking expected) => Assert.Equal(expected, Words.Takes(text));

    [Theory]
    [InlineData("Yes.", true)]
    [InlineData("Yes, we do.", true)]
    [InlineData("That's right.", true)]
    [InlineData("Yes, we agree on that.", true)]
    [InlineData("Deal.", true)]
    [InlineData("No.", false)]
    [InlineData("Yes, if you add delivery.", false)]
    [InlineData("Yes, but not today.", false)]
    [InlineData("Yes. If you add delivery.", false)]
    [InlineData("Do we?", false)]
    [InlineData("I said the price is too low.", false)]
    public void KnowsAYesToSoWeAgree(string text, bool expected) => Assert.Equal(expected, Words.SaysYes(text));

    [Fact]
    public void TheOtherSideSoundsAgreedInAnyWording()
    {
        Assert.True(Words.SoundsAgreed("All right, ten percent, we have a deal."));
        Assert.True(Words.SoundsAgreed("Fine, I can live with that."));
        Assert.True(Words.SoundsAgreed("I accept your number."));
        Assert.False(Words.SoundsAgreed("I don't see a deal here yet."));
        Assert.False(Words.SoundsAgreed("Do we have a deal?"));
        Assert.False(Words.SoundsAgreed("That's a fair point. I still need a better number from you."));
    }

    [Fact]
    public void TheOtherSidesOwnVoiceComingBackIsNoSpeechOfThePerson()
    {
        var opener = Scenes.Of("price")!.Opener;
        Assert.True(Words.IsEcho("thirty-eight a thousand", opener));
        Assert.True(Words.IsEcho("I can offer 38 a thousand.", opener));

        // A word of the person's own, another number, or too little to tell
        Assert.False(Words.IsEcho("I can offer forty a thousand", opener));
        Assert.False(Words.IsEcho("I can do thirty-eight a thousand", opener));
        Assert.False(Words.IsEcho("a deal", "Good. Then we have a deal."));
    }

    [Fact]
    public void KnowsListeningFromPressing()
    {
        Assert.True(Words.Acknowledges("Fair enough, I hear you."));
        Assert.False(Words.Acknowledges("The fair is in March"));
        Assert.True(Words.Presses("That's ridiculous. Take it or leave it."));
        Assert.True(Words.Presses("This is non-negotiable"));
        Assert.False(Words.Presses("Let's negotiate"));

        // A phrase is no pressing in a question or a denial, and no listening in a denial or as part of another sentence
        Assert.False(Words.Presses("Is that your final offer?"));
        Assert.False(Words.Presses("This is not my final offer"));
        Assert.True(Words.Presses("This is not negotiable"));
        Assert.False(Words.Acknowledges("I don't think that's fair"));
        Assert.False(Words.Acknowledges("What I see is a low number"));
        Assert.True(Words.Acknowledges("I see, so that is the problem"));
        Assert.Equal(7, Words.Count("We pay 46 a thousand, don't we?"));
    }
}
