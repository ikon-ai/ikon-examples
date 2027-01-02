namespace Ikon.App.Demake;

/// <summary>One score on a game's board in a room.</summary>
/// <param name="UserId">Whose it is, so that they can take it off again.</param>
/// <param name="Name">A name that passed the check, or the seat's own.</param>
internal readonly record struct Score(string UserId, string Name, int Points);

/// <summary>The best scores of one game in one room.</summary>
internal static class ScoreBoard
{
    public const int Kept = 5;

    /// <summary>The board with one more score on it. Of two equal scores, the earlier one stays ahead.</summary>
    public static IReadOnlyList<Score> With(IReadOnlyList<Score> board, Score added) =>
        added.Points <= 0 || added.UserId.Length == 0 ? board : [.. board.Append(added).OrderByDescending(s => s.Points).Take(Kept)];

    /// <summary>The board without one person's scores. Nobody else's score changes.</summary>
    public static IReadOnlyList<Score> Without(IReadOnlyList<Score> board, string userId) => [.. board.Where(s => s.UserId != userId)];

    /// <summary>
    /// Every game's board as the database has it, with the scores that are still on their way there. A score is on
    /// the board from the frame that made it, and its row is written afterwards.
    /// </summary>
    /// <param name="saved">The rows of one room, the best first.</param>
    public static Dictionary<string, IReadOnlyList<Score>> Boards(IEnumerable<(string Cart, Score Score)> saved, IEnumerable<(string Cart, Score Score)> unsaved)
    {
        var boards = saved.GroupBy(s => s.Cart).ToDictionary(game => game.Key, game => (IReadOnlyList<Score>)[.. game.Take(Kept).Select(s => s.Score)]);

        foreach (var (cart, score) in unsaved)
        {
            boards[cart] = With(boards.GetValueOrDefault(cart, []), score);
        }

        return boards;
    }

    public static Score? Best(IReadOnlyList<Score> board) => board.Count == 0 ? null : board[0];
}
