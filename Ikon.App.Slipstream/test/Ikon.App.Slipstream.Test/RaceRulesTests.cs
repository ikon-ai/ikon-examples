public class TrackChoiceTests
{
    private static readonly Road First = ReadyTracks.Road(ReadyTracks.All[0].Id)!;
    private static readonly Road Wished = ReadyTracks.Road(ReadyTracks.All[1].Id)!;

    [Fact]
    public void ATrackThatIsFinishedDuringARaceOpensWhenTheRaceIsOver()
    {
        var during = new TrackChoice(First).Switch(Wished, isRacing: true, mayWait: true);

        Assert.Same(First, during.Now);
        Assert.Same(First, during.OpenNext(isRacing: true).Now);
        Assert.Equal(new TrackChoice(Wished), during.OpenNext(isRacing: false));
    }

    [Fact]
    public void ATrackThatSomebodyPicksDuringARaceIsNotTakenLater()
    {
        var during = new TrackChoice(First).Switch(Wished, isRacing: true, mayWait: false);

        Assert.Same(First, during.OpenNext(isRacing: false).Now);
        Assert.Equal(new TrackChoice(Wished), during.Switch(Wished, isRacing: false, mayWait: false));
    }
}

public class LapBookTests
{
    [Fact]
    public void APersonsBestLapIsKeptEvenWhenSomebodyElseHoldsTheTrack()
    {
        var book = new LapBook(HeatRules.Cars);

        Assert.Equal(LapWorth.OwnBest, book.Count(7, 34, isOwn: true, trackBest: 30));
        Assert.Equal(LapWorth.Nothing, book.Count(7, 35, isOwn: true, trackBest: 30));
        Assert.Equal(LapWorth.OwnBest, book.Count(7, 33, isOwn: true, trackBest: 30));
        Assert.Equal(LapWorth.TrackBest, book.Count(7, 29, isOwn: true, trackBest: 30));
        Assert.Equal(LapWorth.TrackBest, book.Count(6, 40, isOwn: true, trackBest: null));
    }

    [Fact]
    public void ALapThatAComputerDroveAPartOfCountsInTheResultButIsNotKept()
    {
        var book = new LapBook(HeatRules.Cars);

        Assert.Equal(LapWorth.Nothing, book.Count(7, 28, isOwn: false, trackBest: 30));
        Assert.Equal(28, book.Best[7]);

        // The person's own lap is slower than that one, and still their best
        Assert.Equal(LapWorth.OwnBest, book.Count(7, 31, isOwn: true, trackBest: 30));
        Assert.Equal(28, book.Best[7]);
    }
}

public class NameFieldsTests
{
    [Fact]
    public void APageThatStillShowsAnOlderNameDoesNotBringItBack()
    {
        var fields = new NameFields();
        fields.Fill(1, "Al");

        // The person has become Mia on another page since, and this field was never touched
        Assert.Null(fields.Typed(1, "Al"));
        Assert.True(fields.IsUntouched(1, "Al"));
    }

    [Fact]
    public void WhatAPersonTypesIsANewNameOnce()
    {
        var fields = new NameFields();
        fields.Fill(1, "Al");

        Assert.False(fields.IsUntouched(1, " Mia "));
        Assert.Equal("Mia", fields.Typed(1, " Mia "));
        Assert.Null(fields.Typed(1, " Mia "));

        // An emptied field asks for the number back
        Assert.Equal("", fields.Typed(1, ""));
        Assert.Null(fields.Typed(2, ""));
    }
}
