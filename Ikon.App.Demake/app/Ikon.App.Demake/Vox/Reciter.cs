namespace Ikon.App.Demake;

/// <summary>
/// Text → phoneme conversion for the VOX speech channel, v0: a dictionary of
/// the words games actually say, plus digraph-aware letter rules as fallback.
/// Robotic mispronunciation of uncommon words is period-authentic and welcome —
/// this is the SAM school, not the ElevenLabs school.
/// </summary>
public static class Reciter
{
    private static readonly Dictionary<string, byte[]> Words = new()
    {
        ["A"] = [Phoneme.AH],
        ["THE"] = [Phoneme.DH, Phoneme.AH],
        ["I"] = [Phoneme.AA, Phoneme.IY],
        ["AM"] = [Phoneme.AE, Phoneme.M],
        ["IS"] = [Phoneme.IH, Phoneme.Z],
        ["TO"] = [Phoneme.T, Phoneme.UW],
        ["GO"] = [Phoneme.G, Phoneme.AO, Phoneme.UW],
        ["READY"] = [Phoneme.R, Phoneme.EH, Phoneme.D, Phoneme.IY],
        ["SET"] = [Phoneme.S, Phoneme.EH, Phoneme.T],
        ["GAME"] = [Phoneme.G, Phoneme.EH, Phoneme.IY, Phoneme.M],
        ["OVER"] = [Phoneme.AO, Phoneme.UW, Phoneme.V, Phoneme.ER],
        ["TIME"] = [Phoneme.T, Phoneme.AA, Phoneme.IY, Phoneme.M],
        ["UP"] = [Phoneme.AH, Phoneme.P],
        ["PLAYER"] = [Phoneme.P, Phoneme.L, Phoneme.EH, Phoneme.IY, Phoneme.ER],
        ["WINS"] = [Phoneme.W, Phoneme.IH, Phoneme.N, Phoneme.Z],
        ["WIN"] = [Phoneme.W, Phoneme.IH, Phoneme.N],
        ["THE-MACHINE"] = [Phoneme.DH, Phoneme.AH, Phoneme.M, Phoneme.AH, Phoneme.SH, Phoneme.IY, Phoneme.N],
        ["MACHINE"] = [Phoneme.M, Phoneme.AH, Phoneme.SH, Phoneme.IY, Phoneme.N],
        ["ROUND"] = [Phoneme.R, Phoneme.AA, Phoneme.UH, Phoneme.N, Phoneme.D],
        ["MATCH"] = [Phoneme.M, Phoneme.AE, Phoneme.CH],
        ["PRESS"] = [Phoneme.P, Phoneme.R, Phoneme.EH, Phoneme.S],
        ["START"] = [Phoneme.S, Phoneme.T, Phoneme.AA, Phoneme.R, Phoneme.T],
        ["DEMAKE"] = [Phoneme.D, Phoneme.IY, Phoneme.M, Phoneme.EH, Phoneme.IY, Phoneme.K],
        ["SOUND"] = [Phoneme.S, Phoneme.AA, Phoneme.UH, Phoneme.N, Phoneme.D],
        ["CHIP"] = [Phoneme.CH, Phoneme.IH, Phoneme.P],
        ["TEST"] = [Phoneme.T, Phoneme.EH, Phoneme.S, Phoneme.T],
        ["VOX"] = [Phoneme.V, Phoneme.AA, Phoneme.K, Phoneme.S],
        ["ONE"] = [Phoneme.W, Phoneme.AH, Phoneme.N],
        ["TWO"] = [Phoneme.T, Phoneme.UW],
        ["THREE"] = [Phoneme.TH, Phoneme.R, Phoneme.IY],
        ["FOUR"] = [Phoneme.F, Phoneme.AO, Phoneme.R],
        ["FIVE"] = [Phoneme.F, Phoneme.AA, Phoneme.IY, Phoneme.V],
        ["SIX"] = [Phoneme.S, Phoneme.IH, Phoneme.K, Phoneme.S],
        ["SEVEN"] = [Phoneme.S, Phoneme.EH, Phoneme.V, Phoneme.EH, Phoneme.N],
        ["EIGHT"] = [Phoneme.EH, Phoneme.IY, Phoneme.T],
        ["NINE"] = [Phoneme.N, Phoneme.AA, Phoneme.IY, Phoneme.N],
        ["SIXTY"] = [Phoneme.S, Phoneme.IH, Phoneme.K, Phoneme.S, Phoneme.T, Phoneme.IY],
        ["GEM"] = [Phoneme.JH, Phoneme.EH, Phoneme.M],
        ["RUSH"] = [Phoneme.R, Phoneme.AH, Phoneme.SH],
        ["LIGHT"] = [Phoneme.L, Phoneme.AA, Phoneme.IY, Phoneme.T],
        ["CYCLES"] = [Phoneme.S, Phoneme.AA, Phoneme.IY, Phoneme.K, Phoneme.AH, Phoneme.L, Phoneme.Z],
        ["WIPEOUT"] = [Phoneme.W, Phoneme.AA, Phoneme.IY, Phoneme.P, Phoneme.AA, Phoneme.UH, Phoneme.T]
    };

    private static readonly (string Letters, byte[] Sounds)[] Digraphs =
    [
        ("TCH", [Phoneme.CH]),
        ("CH", [Phoneme.CH]),
        ("SH", [Phoneme.SH]),
        ("PH", [Phoneme.F]),
        ("TH", [Phoneme.TH]),
        ("NG", [Phoneme.NG]),
        ("CK", [Phoneme.K]),
        ("WH", [Phoneme.W]),
        ("QU", [Phoneme.K, Phoneme.W]),
        ("EE", [Phoneme.IY]),
        ("EA", [Phoneme.IY]),
        ("OO", [Phoneme.UW]),
        ("OU", [Phoneme.AA, Phoneme.UH]),
        ("OW", [Phoneme.AO, Phoneme.UW]),
        ("AY", [Phoneme.EH, Phoneme.IY]),
        ("AI", [Phoneme.EH, Phoneme.IY]),
        ("OY", [Phoneme.AO, Phoneme.IY]),
        ("AR", [Phoneme.AA, Phoneme.R]),
        ("OR", [Phoneme.AO, Phoneme.R]),
        ("ER", [Phoneme.ER]),
        ("IR", [Phoneme.ER]),
        ("UR", [Phoneme.ER])
    ];

    private static readonly Dictionary<char, byte[]> Letters = new()
    {
        ['A'] = [Phoneme.AE],
        ['B'] = [Phoneme.B],
        ['C'] = [Phoneme.K],
        ['D'] = [Phoneme.D],
        ['E'] = [Phoneme.EH],
        ['F'] = [Phoneme.F],
        ['G'] = [Phoneme.G],
        ['H'] = [Phoneme.HH],
        ['I'] = [Phoneme.IH],
        ['J'] = [Phoneme.JH],
        ['K'] = [Phoneme.K],
        ['L'] = [Phoneme.L],
        ['M'] = [Phoneme.M],
        ['N'] = [Phoneme.N],
        ['O'] = [Phoneme.AA],
        ['P'] = [Phoneme.P],
        ['Q'] = [Phoneme.K],
        ['R'] = [Phoneme.R],
        ['S'] = [Phoneme.S],
        ['T'] = [Phoneme.T],
        ['U'] = [Phoneme.AH],
        ['V'] = [Phoneme.V],
        ['W'] = [Phoneme.W],
        ['X'] = [Phoneme.K, Phoneme.S],
        ['Y'] = [Phoneme.Y],
        ['Z'] = [Phoneme.Z]
    };

    /// <summary>
    /// Convert text into wire pairs of [phonemeId, durationFrames]. Words get a
    /// short pause between them; unknown words fall back to letter rules.
    /// </summary>
    public static byte[] ToPhonemes(string text, double speed = 1.0)
    {
        var pairs = new List<byte>();
        // Speed reshapes durations before they hit the wire — the client only
        // ever sees final frame counts, so voices cost it nothing.
        var scale = 1.0 / Math.Clamp(speed, 0.25, 4.0);

        foreach (var rawWord in text.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var word = new string(rawWord.Where(char.IsLetterOrDigit).ToArray());

            if (word.Length == 0)
            {
                continue;
            }

            foreach (var id in WordToPhonemes(word))
            {
                pairs.Add(id);
                pairs.Add((byte)Math.Clamp((int)Math.Round(Phoneme.DefaultFrames[id] * scale), 1, 255));
            }

            pairs.Add(Phoneme.Pause);
            pairs.Add((byte)Math.Clamp((int)Math.Round(Phoneme.DefaultFrames[Phoneme.Pause] * scale), 1, 255));
        }

        return [.. pairs];
    }

    private static IEnumerable<byte> WordToPhonemes(string word)
    {
        if (Words.TryGetValue(word, out var known))
        {
            return known;
        }

        var result = new List<byte>();
        var at = 0;

        while (at < word.Length)
        {
            var matched = false;

            foreach (var (letters, sounds) in Digraphs)
            {
                if (at + letters.Length <= word.Length && word.AsSpan(at, letters.Length).SequenceEqual(letters))
                {
                    result.AddRange(sounds);
                    at += letters.Length;
                    matched = true;
                    break;
                }
            }

            if (matched)
            {
                continue;
            }

            // Silent trailing E — the one letter rule everyone notices.
            if (word[at] == 'E' && at == word.Length - 1 && result.Count > 1)
            {
                at++;
                continue;
            }

            if (Letters.TryGetValue(word[at], out var sound))
            {
                result.AddRange(sound);
            }

            at++;
        }

        return result;
    }
}
