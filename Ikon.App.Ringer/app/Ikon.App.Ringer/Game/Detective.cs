/// <summary>How the made-up characters guess. They compare the counted habits, and they are wrong often enough to be good company.</summary>
public static class Detective
{
    /// <param name="samples">What the person wrote before this answer.</param>
    /// <returns>The side the character takes for the real one.</returns>
    public static int Guess(Duel duel, IReadOnlyList<Sample> samples, Random random)
    {
        var habits = Habits.Of(Script.Typed(samples));
        var better = duel.Real.IsDrawing ? 0 : habits.GapTo(duel.Fake.Text) - habits.GapTo(duel.Real.Text);
        return random.NextDouble() < 0.5 + Math.Clamp(better * 0.2, -0.2, 0.3) ? duel.RealSide : 1 - duel.RealSide;
    }

    /// <returns>The seat the character takes for the Ringer's.</returns>
    public static int Hunch(Game game, string who, Random random)
    {
        var seats = Enumerable.Range(0, game.Seats.Count).Where(i => game.Seats[i].Who != who).ToArray();
        var ringer = seats.FirstOrDefault(i => game.Seats[i].Who.Length == 0);
        return random.NextDouble() < 0.25 ? ringer : random.GetItems(seats, 1)[0];
    }
}
