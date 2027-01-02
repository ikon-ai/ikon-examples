/// <summary>Arithmetic of notes and scales.</summary>
public static class Scale
{
    private static readonly int[] Major = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] Minor = [0, 2, 3, 5, 7, 8, 10];
    private static readonly string[] Sharps = ["C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];
    private static readonly string[] Flats = ["C", "D♭", "D", "E♭", "E", "F", "G♭", "G", "A♭", "A", "B♭", "B"];

    // Home notes whose major scale is written with flats
    private static readonly int[] FlatMajors = [1, 3, 5, 8, 10];

    public static int Mod(int n, int m) => ((n % m) + m) % m;

    /// <summary>The seven notes of a scale, 0 for C to 11 for B.</summary>
    public static int[] Of(int tonic, bool isMinor) => [.. (isMinor ? Minor : Major).Select(s => (s + tonic) % 12)];

    public static string NameOf(int note, int tonic, bool isMinor) => (FlatMajors.Contains(Mod(isMinor ? tonic + 3 : tonic, 12)) ? Flats : Sharps)[Mod(note, 12)];

    public static string KeyName(Tune tune) => $"{NameOf(tune.Tonic, tune.Tonic, tune.IsMinor)} {(tune.IsMinor ? "minor" : "major")}";

    /// <summary>The nearest pitch whose note is one of these. Of two as near, the lower one.</summary>
    public static int Nearest(int pitch, IReadOnlyCollection<int> notes)
    {
        for (var away = 0; away < 12; away++)
        {
            if (notes.Contains(Mod(pitch - away, 12)))
            {
                return pitch - away;
            }

            if (notes.Contains(Mod(pitch + away, 12)))
            {
                return pitch + away;
            }
        }

        return pitch;
    }

    /// <summary>Moves a pitch by octaves until it is in a range that is an octave wide or more.</summary>
    public static int Into(int pitch, int low, int high)
    {
        while (pitch < low)
        {
            pitch += 12;
        }

        while (pitch > high)
        {
            pitch -= 12;
        }

        return pitch;
    }
}
