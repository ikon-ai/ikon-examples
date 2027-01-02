/// <summary>How hard a game is, measured with computer players and fixed seeds. The numbers in the spec come from 300 games each; these are fewer, because building the locks takes nearly all of a game's time.</summary>
public class FairnessTests
{
    private static (int Won, double Left, double Mistakes) Play(Func<Random, Player> player, int size, int games)
    {
        var (won, left, mistakes) = (0, 0.0, 0.0);

        for (var seed = 1; seed <= games; seed++)
        {
            var things = size == 0 ? Sample.Things : Stands.Room(size, seed);
            var game = player(new Random(seed)).Play(Stands.Game(things, seed));
            won += game.Phase == Phase.Won ? 1 : 0;
            left += game.Left;
            mistakes += game.Mistakes;
        }

        return (won, left / games, mistakes / games);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Rooms.Fewest)]
    [InlineData(Rooms.Most)]
    public void SomebodyCarefulAlwaysGetsOutWithTimeToSpare(int size)
    {
        // Somebody careful never guesses, so a few games show as much as many
        var (won, left, mistakes) = Play(Player.Careful, size, games: 15);
        Assert.Equal(15, won);
        Assert.Equal(0, mistakes);
        // Measured: 257 s left in every size of room, because somebody careful makes no mistake
        Assert.InRange(left, 230, 285);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Rooms.Fewest)]
    [InlineData(Rooms.Most)]
    public void ACarelessBeginnerGetsOutMoreOftenThanNot(int size)
    {
        var (won, _, mistakes) = Play(Player.Careless, size, games: 30);
        // Measured: 30, 28 and 27 of 30 won, with 3.2 to 4.0 mistakes a game. A beginner without mistakes would mean that skimming the clues costs nothing
        Assert.InRange(won, 18, 30);
        Assert.InRange(mistakes, 1.5, 7);
    }

    [Fact]
    public void HardlyAnybodyGetsOutByTryingEverythingInTurn()
    {
        // Somebody who reads nothing: every wrong thing costs time, and the keypad has 729 codes. Measured: 0 of 40 here, and 6 of 900 over all sizes of room
        Assert.InRange(Play(Player.Blind, 0, 40).Won, 0, 2);
    }
}
