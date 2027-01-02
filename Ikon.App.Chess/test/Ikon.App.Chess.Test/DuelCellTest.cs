namespace Chess.Test;

public class DuelCellTest
{
    [Fact]
    public async Task OnlyThePlayerWhoseTurnItIsCanMakeALegalMove()
    {
        var duel = await StartAsync();

        Assert.NotNull(await duel.MoveAsync("black", "e7e5"));
        Assert.NotNull(await duel.MoveAsync("white", "e2e5"));
        Assert.NotNull(await duel.MoveAsync("white", "nonsense"));
        Assert.NotNull(await duel.MoveAsync("stranger", "e2e4"));
        Assert.Null(await duel.MoveAsync("white", "e2e4"));
        Assert.NotNull(await duel.MoveAsync("white", "d2d4"));
        Assert.Equal("e2e4", duel.State.Value.LastMove);
    }

    [Fact]
    public async Task CheckmateEndsTheDuelForThePlayerWhoGaveIt()
    {
        var duel = await StartAsync();

        await duel.MoveAsync("white", "f2f3");
        await duel.MoveAsync("black", "e7e5");
        await duel.MoveAsync("white", "g2g4");
        await duel.MoveAsync("black", "d8h4");

        Assert.Equal(("over", "black"), (duel.State.Value.Status, duel.State.Value.Winner));
        Assert.NotNull(await duel.MoveAsync("white", "a2a3"));
    }

    // What is saved and rated after a move is read with ReadAsync, because the State copy in a player's instance can be behind
    [Fact]
    public async Task TheCellSaysThatTheGameIsOverAsSoonAsTheLastMoveReturns()
    {
        var duel = await StartAsync();
        await duel.MoveAsync("white", "f2f3");
        await duel.MoveAsync("black", "e7e5");
        await duel.MoveAsync("white", "g2g4");
        Assert.Equal("playing", (await duel.ReadAsync()).Status);

        await duel.MoveAsync("black", "d8h4");

        var read = await duel.ReadAsync();
        Assert.Equal(("over", "Checkmate", false), (read.Status, read.Result, read.Victor()));
        Assert.True(read.CountsForRatings());
    }

    [Fact]
    public async Task ReturningToTheStartTwiceIsADraw()
    {
        var duel = await StartAsync();
        string[] shuffle = ["g1f3", "g8f6", "f3g1", "f6g8"];

        foreach (var (move, i) in shuffle.Concat(shuffle).Select((move, i) => (move, i)))
        {
            Assert.Null(await duel.MoveAsync(i % 2 == 0 ? "white" : "black", move));
        }

        Assert.Equal(("over", null), (duel.State.Value.Status, duel.State.Value.Winner));
    }

    [Fact]
    public async Task AThirdPersonCannotJoinOrResignTheDuel()
    {
        var duel = await StartAsync();

        Assert.NotNull(await duel.JoinAsync("d", "stranger", "Sam"));
        await duel.ResignAsync("stranger");

        Assert.Equal("playing", duel.State.Value.Status);
    }

    [Fact]
    public async Task ADuelThatIsOverTakesNobodyIntoItsEmptySeat()
    {
        var duel = await StartAsync();
        await duel.ResignAsync("white");
        var withoutWhite = new DuelCell(null!);
        await withoutWhite.RestoreAsync(duel.State.Value with { White = null });

        Assert.NotNull(await withoutWhite.JoinAsync("d", "stranger", "Sam"));
        Assert.Equal(("over", null), (withoutWhite.State.Value.Status, withoutWhite.State.Value.White));
    }

    [Theory]
    [InlineData(1200, 1200, 1.0, 16)]
    [InlineData(1200, 1200, 0.5, 0)]
    [InlineData(1600, 1200, 0.0, -29)]
    public void RatingsMoveByTheEloRule(int white, int black, double score, int change)
    {
        Assert.Equal((change, -change), ChessApp.Elo(white, black, score));
    }

    private static async Task<DuelCell> StartAsync()
    {
        var duel = new DuelCell(null!);
        await duel.JoinAsync("d", "white", "Wren");
        await duel.JoinAsync("d", "black", "Bo");
        return duel;
    }
}
