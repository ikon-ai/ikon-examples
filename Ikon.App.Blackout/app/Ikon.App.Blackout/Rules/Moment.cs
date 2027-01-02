/// <summary>A place in a game: which game, which lock, and how far that lock is. A page sends the one it showed with every scan, tap, code and hint, and what was meant for an earlier one is not used.</summary>
/// <param name="Number">The number of the game at its table.</param>
/// <param name="At">The lock that is open.</param>
/// <param name="Wired">How many wires of it are done.</param>
public sealed record Moment(int Number, int At, int Wired, bool IsKeypadOpen)
{
    /// <returns>Null when no game is on.</returns>
    public static Moment? Of(int number, Game? game) => game is { Phase: Phase.Play } ? new Moment(number, game.At, game.Wired.Count, game.IsKeypadOpen) : null;

    /// <summary>Whether a hint or a code that was asked for at this moment still belongs to the lock that is open. Progress within the lock does not matter for these.</summary>
    public bool IsAtLockOf(Moment? now) => now != null && now.Number == Number && now.At == At;
}
