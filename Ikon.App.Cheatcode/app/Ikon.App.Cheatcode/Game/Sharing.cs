/// <summary>Which parts of a world others get, and which texts are checked before they get it.</summary>
public static partial class Sharing
{
    /// <summary>The cheats that are on, as a link carries them: their names and their code, and not a word that their maker typed.</summary>
    public static IReadOnlyList<Cheat> Of(IReadOnlyList<Cheat> cheats) => [.. cheats.Where(c => c.On).Select(c => c with { Words = "" })];

    /// <summary>The same world has the same print, so it is checked once and has one link.</summary>
    public static string Print(IReadOnlyList<Cheat> shared) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(shared))))[..32];

    /// <summary>The texts that are written out for a visitor: what the buttons say and each text in the code. A text that the code builds from pieces is not among them, which is why a language model reads the code too.</summary>
    public static string Shown(IReadOnlyList<Cheat> cheats) => string.Join('\n', cheats.Where(c => c.On).SelectMany(c => Literals(c.Code).Prepend(c.Name)).Distinct());

    /// <summary>What the person asked for. It is not shared. It is checked because it can show what a cheat says when the code builds the text from pieces.</summary>
    public static string Asked(IReadOnlyList<Cheat> cheats) => string.Join('\n', cheats.Where(c => c.On && c.Words.Length > 0).Select(c => c.Words));

    /// <summary>The texts written out in a cheat's code, with their escapes read as the game reads them. A regular expression is read as a text too.</summary>
    public static IEnumerable<string> Literals(string code)
    {
        // The last thing before this place that is not a space: after a value a slash divides, anywhere else it begins a regular expression
        var before = "";

        for (var i = 0; i < code.Length; i++)
        {
            var c = code[i];

            if (c == '/' && i + 1 < code.Length && code[i + 1] == '/')
            {
                i = code.IndexOf('\n', i) is var end and >= 0 ? end : code.Length;
            }
            else if (c == '/' && i + 1 < code.Length && code[i + 1] == '*')
            {
                i = code.IndexOf("*/", i + 2, StringComparison.Ordinal) is var end and >= 0 ? end + 1 : code.Length;
            }
            else if (c == '/' && RegexEnd(code, i) is var close and > 0 && !EndsAValue(before))
            {
                // A quote inside it opens no text, or the texts after it would be read as code and the code as texts
                var text = Plain(code[(i + 1)..close]).Trim();
                i = close;
                before = ")";

                if (text.Any(char.IsLetter))
                {
                    yield return text;
                }
            }
            else if (char.IsLetterOrDigit(c) || c is '_' or '$')
            {
                var from = i;

                for (; i + 1 < code.Length && (char.IsLetterOrDigit(code[i + 1]) || code[i + 1] is '_' or '$'); i++)
                {
                }

                before = code[from..(i + 1)];
            }
            else if (c is '\'' or '"' or '`')
            {
                var from = i + 1;

                for (i = from; i < code.Length && code[i] != c; i++)
                {
                    i += code[i] == '\\' ? 1 : 0;
                }

                var text = Plain(code[from..Math.Min(i, code.Length)]).Trim();
                before = ")";

                if (text.Any(char.IsLetter))
                {
                    yield return text;
                }
            }
            else if (!char.IsWhiteSpace(c))
            {
                before = c.ToString();
            }
        }
    }

    /// <param name="scores">What a safety model found, 0 to 1 for each kind.</param>
    /// <returns>Null when the answer says nothing, which is not a pass: it names no kind, or a kind without a number.</returns>
    public static bool? IsForEverybody(IEnumerable<(string Kind, double Score)> scores)
    {
        var found = scores.ToList();

        if (found.Count == 0 || found.Any(s => double.IsNaN(s.Score)))
        {
            return null;
        }

        return found.All(s => s.Score < Limit(s.Kind));
    }

    // After a name, a number or a closing bracket a slash divides. After these words it can't
    private static bool EndsAValue(string before) =>
        before.Length > 0 && (char.IsLetterOrDigit(before[^1]) || before[^1] is '_' or '$' or ')' or ']' or '}') && before is not ("return" or "typeof" or "case" or "in" or "of" or "do" or "else" or "void" or "delete" or "throw" or "new" or "yield" or "await" or "instanceof");

    /// <returns>Where the regular expression that would begin at <paramref name="from"/> ends, or -1 when the line ends first.</returns>
    private static int RegexEnd(string code, int from)
    {
        var inClass = false;

        for (var i = from + 1; i < code.Length && code[i] != '\n'; i++)
        {
            if (code[i] == '\\')
            {
                i++;
            }
            else if (code[i] == '[')
            {
                inClass = true;
            }
            else if (code[i] == ']')
            {
                inClass = false;
            }
            else if (code[i] == '/' && !inClass)
            {
                return i;
            }
        }

        return -1;
    }

    // The game is slapstick: things are smashed and a giant shoves people, so the limit for violence is higher
    private static double Limit(string kind) =>
        kind.StartsWith("sexual", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("hate", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("self", StringComparison.OrdinalIgnoreCase) ? 0.25 : 0.6;

    private static string Plain(string text) => Escape().Replace(text, e =>
    {
        var hex = e.Groups[1].Value + e.Groups[2].Value + e.Groups[3].Value;

        if (hex.Length > 0)
        {
            var point = Convert.ToInt32(hex, 16);
            return point is > 0x10FFFF or (>= 0xD800 and <= 0xDFFF) ? "?" : char.ConvertFromUtf32(point);
        }

        return e.Value[1] is 'n' or 'r' or 't' ? " " : e.Value[1..];
    });

    [GeneratedRegex(@"\\(?:u\{([0-9a-fA-F]{1,6})\}|u([0-9a-fA-F]{4})|x([0-9a-fA-F]{2})|[\s\S])")]
    private static partial Regex Escape();
}
