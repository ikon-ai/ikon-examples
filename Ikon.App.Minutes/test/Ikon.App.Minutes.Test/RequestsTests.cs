public class RequestsTests
{
    private static readonly Request Shorter = new("Make it shorter", [4]);
    private static readonly Request WithDate = new("Add the date", [5]);

    [Fact]
    public void APieceHasOneWriterWhoTakesWhatWasAskedMeanwhile()
    {
        var asked = new Requests();

        Assert.True(asked.Ask("a", Shorter));
        Assert.Equal([Shorter], asked.Take("a"));
        Assert.False(asked.Ask("a", WithDate));
        Assert.Equal([("a", "Make it shorter Add the date")], asked.Busy);
        Assert.Equal([WithDate], asked.Take("a"));
        Assert.Empty(asked.Take("a"));
    }

    /// <summary>"Try again" once sent an empty brief, and what was asked while the writer failed was dropped.</summary>
    [Fact]
    public void WhatNoModelCouldDoIsAskedAgainWithWhatWaited()
    {
        var asked = new Requests();
        asked.Ask("a", Shorter);
        asked.Take("a");
        asked.Ask("a", WithDate);
        asked.Fail("a");

        Assert.True(asked.HasFailed("a"));
        Assert.Empty(asked.Busy);
        Assert.True(asked.Ask("a"));
        Assert.False(asked.HasFailed("a"));
        Assert.Equal([Shorter, WithDate], asked.Take("a"));
    }

    [Fact]
    public void TheNextRequestBringsTheFailedOneWithIt()
    {
        var asked = new Requests();
        asked.Ask("a", Shorter);
        asked.Take("a");
        asked.Fail("a");

        Assert.True(asked.Ask("a", WithDate));
        Assert.Equal("Make it shorter Add the date", Requests.BriefOf(asked.Take("a")));
    }

    [Fact]
    public void AskingAgainForNothingNeedsNoWriter()
    {
        var asked = new Requests();

        Assert.False(asked.Ask("a"));
        Assert.Empty(asked.Busy);
    }
}
