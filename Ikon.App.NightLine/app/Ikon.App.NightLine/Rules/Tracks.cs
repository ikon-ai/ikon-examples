/// <summary>A piece of music that the pages play from numbers: nothing of it is recorded anywhere.</summary>
/// <param name="Seed">What every page builds the same notes from.</param>
/// <param name="Name">Two words from fixed lists.</param>
/// <param name="Bpm">Beats a minute.</param>
/// <param name="Key">The root note, 0 for C to 11 for B.</param>
/// <param name="Mood">Which of the four ways to play it.</param>
public sealed record Track(int Seed, string Name, int Bpm, int Key, int Mood);

/// <summary>The station's music, made up one track after another.</summary>
public static class Tracks
{
    public const int Moods = 4;

    private static readonly string[] First = ["Velvet", "Slow", "Harbour", "Paper", "Quiet", "Amber", "Late", "Blue", "Soft", "Empty", "Silver", "Warm", "Distant", "Midnight", "Lamp", "Rain"];
    private static readonly string[] Second = ["Ferry", "Tram", "Kettle", "Stairs", "Window", "Platform", "Orchard", "Lantern", "Laundry", "Bridge", "Radio", "Raincoat", "Elevator", "Crossing", "Balcony", "Atlas"];

    /// <param name="number">Which track of the night it is. Two tracks in a row never share a name.</param>
    public static Track Make(int seed, int number)
    {
        var random = new Random(unchecked(seed * 7919 + number * 104729));

        // The first word walks through its list, so the next track always has another
        var first = (new Random(seed).Next(First.Length) + number * 3) % First.Length;
        var second = random.Next(Second.Length);
        return new Track(random.Next(1, int.MaxValue), $"{First[first]} {Second[second]}", 62 + random.Next(0, 7) * 4, random.Next(12), number % Moods);
    }
}
