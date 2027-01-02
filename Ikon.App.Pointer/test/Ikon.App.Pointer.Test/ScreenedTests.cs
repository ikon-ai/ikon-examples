public sealed class ScreenedTests
{
    [Fact]
    public async Task WordsThatTheCheckRefusesAreHeldBack()
    {
        var screened = new Screened(words => Task.FromResult(words != "bad"));
        Assert.Null(await screened.PassAsync("bad"));
        Assert.Equal("good", await screened.PassAsync("good"));
    }

    [Fact]
    public async Task WordsAreHeldBackWhileTheCheckFailsAndAreCheckedAgainLater()
    {
        var isDown = true;
        var screened = new Screened(_ => isDown ? throw new TimeoutException() : Task.FromResult(true));
        Assert.Null(await screened.PassAsync("good"));
        isDown = false;
        Assert.Equal("good", await screened.PassAsync("good"));
    }

    [Fact]
    public async Task TheSameWordsAreCheckedOnce()
    {
        var checks = 0;
        var screened = new Screened(_ => Task.FromResult(++checks > 0));
        await screened.PassAsync("good");
        await screened.PassAsync("good");
        Assert.Equal(1, checks);
    }
}
