/// <summary>An instrument: who plays it, and where it sounds best.</summary>
/// <param name="Id">Its file in public/sounds.</param>
/// <param name="Middle">The pitch around which a tune sounds best on it.</param>
/// <param name="IsHeld">It can hold a note as long as the player has breath.</param>
public sealed record Sound(string Id, string Name, Player Player, int Lowest, int Highest, int Middle, bool IsHeld = false);

/// <summary>What each player can play.</summary>
public static class Sounds
{
    public static readonly IReadOnlyList<Sound> All =
    [
        new("kit", "drums", Player.Drums, 0, 127, 0),
        new("bass", "double bass", Player.Bass, 28, 55, 45),
        new("deep", "bass guitar", Player.Bass, 28, 55, 43),
        new("guitar", "guitar", Player.Chords, 40, 81, 66),
        new("piano", "piano", Player.Chords, 40, 91, 70),
        new("epiano", "electric piano", Player.Chords, 40, 86, 68),
        new("banjo", "strumstick", Player.Chords, 55, 81, 68),
        new("vibes", "vibraphone", Player.Chords, 53, 90, 74),
        new("marimba", "marimba", Player.Chords, 48, 90, 72),
        new("kalimba", "kalimba", Player.Chords, 57, 84, 72),
        new("bells", "music box", Player.Chords, 72, 99, 84),
        new("trumpet", "trumpet", Player.Horn, 54, 82, 69, true),
        new("sax", "saxophone", Player.Horn, 48, 80, 63, true),
        new("clarinet", "clarinet", Player.Reed, 50, 86, 69, true),
        new("flute", "flute", Player.Reed, 60, 90, 77, true),
    ];

    public static Sound Find(string id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];
}
