namespace Chess.Test;

public class PositionTest
{
    /// <summary>
    /// Counts every line of play to a depth. The numbers are the published ones that chess programs are
    /// checked against. A mistake in castling, en passant, promotion, pins or checks changes a count.
    /// </summary>
    [Theory]
    [InlineData(Position.StartFen, 3, 8902)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 2, 2039)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 3, 2812)]
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", 2, 264)]
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", 2, 1486)]
    public void LegalMovesMatchThePublishedCounts(string fen, int depth, int expected)
    {
        var position = Position.FromFen(fen);

        Assert.Equal(expected, Count(position, depth));
        Assert.Equal(fen, position.ToFen());
    }

    [Theory]
    [InlineData("rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3", GameStatus.Checkmate)]
    [InlineData("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1", GameStatus.Stalemate)]
    [InlineData("4k3/8/8/8/8/8/4R3/4K3 w - - 100 80", GameStatus.FiftyMoves)]
    [InlineData("4k3/8/8/8/8/8/4R3/4K3 w - - 0 1", GameStatus.Playing)]
    public void AnEndedGameIsRecognised(string fen, GameStatus expected)
    {
        Assert.Equal(expected, Position.FromFen(fen).Status());
    }

    private static int Count(Position position, int depth)
    {
        if (depth == 0)
        {
            return 1;
        }

        var count = 0;

        foreach (var move in position.LegalMoves())
        {
            position.Make(move);
            count += Count(position, depth - 1);
            position.Unmake();
        }

        return count;
    }
}
