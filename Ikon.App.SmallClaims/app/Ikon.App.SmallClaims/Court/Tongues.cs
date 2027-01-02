/// <summary>The languages that the court can sit in. Its own lines are written in English and translated once into each of the others, and the voices of the cast speak all of them.</summary>
public static class Tongues
{
    public const string English = "en";

    // The languages that the cast's voices speak and that put spaces between words, which the rules about lines count
    private static readonly IReadOnlyDictionary<string, string> Spoken = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["en"] = "English", ["fi"] = "Finnish", ["sv"] = "Swedish", ["nb"] = "Norwegian", ["da"] = "Danish", ["et"] = "Estonian", ["de"] = "German", ["nl"] = "Dutch", ["fr"] = "French", ["es"] = "Spanish",
        ["pt"] = "Portuguese", ["it"] = "Italian", ["ca"] = "Catalan", ["pl"] = "Polish", ["cs"] = "Czech", ["sk"] = "Slovak", ["hu"] = "Hungarian", ["ro"] = "Romanian", ["el"] = "Greek", ["tr"] = "Turkish",
        ["uk"] = "Ukrainian", ["lt"] = "Lithuanian", ["lv"] = "Latvian", ["hr"] = "Croatian", ["sl"] = "Slovenian", ["bg"] = "Bulgarian", ["id"] = "Indonesian",
    };

    /// <returns>The code of a language in one spelling: two or three small letters, and English when it is none.</returns>
    /// <param name="language">A code as a model gave it, such as "fi", "FI" or "fi-FI".</param>
    public static string Code(string? language)
    {
        var code = (language ?? "").Trim().ToLowerInvariant().Split('-', '_')[0];
        return code.Length is 2 or 3 && code.All(c => c is >= 'a' and <= 'z') ? (code is "no" or "nn" ? "nb" : code) : English;
    }

    /// <returns>The language that the court sits in for a case that was brought in a language: that one when the court can, and English otherwise.</returns>
    public static string Of(string? language) => Code(language) is var code && Spoken.ContainsKey(code) ? code : English;

    /// <returns>Whether a case was brought in a language that the court can't sit in, so that it sits in English and has to say so.</returns>
    public static bool IsBeyond(string? language) => Code(language) != Of(language);

    /// <returns>The English name of a language that the court sits in, for the models.</returns>
    public static string NameOf(string tongue) => Spoken.GetValueOrDefault(tongue, "English");

    /// <summary>Puts a model's translations beside the lines that it was given.</summary>
    /// <returns>Each line that has a translation which can stand for it, with its number from 1, or null when the answer is no translation of these lines: another number of lines than was given, or none that can stand. A null is tried again by the next room and is never kept as a file.</returns>
    public static IReadOnlyList<(int Number, string Line, string Translated)>? Pair(IReadOnlyList<string> lines, IReadOnlyList<string> answer)
    {
        if (answer.Count != lines.Count)
        {
            return null;
        }

        var pairs = lines.Select((line, i) => (Number: i + 1, Line: line, Translated: Words.Clean(answer[i], 400))).Where(p => CanStandFor(p.Line, p.Translated)).ToList();
        return pairs.Count == 0 ? null : pairs;
    }

    /// <returns>Whether every line that a trial can need has a translation, so that nobody has to be told that some of the court's lines are in English.</returns>
    public static bool IsWhole(IReadOnlyDictionary<string, string> translated) => Ready.ForAnyCase.All(translated.ContainsKey);

    /// <returns>Whether a translation of one of the court's own lines can stand for it: it says something, a voice can say it in about the same time, and it carries no mark-up.</returns>
    public static bool CanStandFor(string line, string translated)
    {
        var words = Words.All(translated).Count;
        return words >= 1 && words <= Words.MostWordsInLine + 8 && translated.Length <= line.Length * 2 + 30 && translated == Words.Clean(translated, 400) && !translated.Any(c => c is '*' or '[' or ']' or '{' or '}' or '<' or '>' or '\n');
    }
}
