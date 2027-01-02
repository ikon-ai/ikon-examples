/// <summary>The languages a book can be told in. The page, the interviewer's questions and voice, the recognizer and the tidying all use the book's language.</summary>
public enum Tongue
{
    English,
    Finnish,
    Swedish,
    German,
    Spanish,
}

public static class Tongues
{
    public static readonly IReadOnlyList<Tongue> All = Enum.GetValues<Tongue>();

    /// <summary>The code that is stored, and that the recognizer takes.</summary>
    public static string Code(Tongue tongue) => tongue switch { Tongue.Finnish => "fi", Tongue.Swedish => "sv", Tongue.German => "de", Tongue.Spanish => "es", _ => "en" };

    /// <summary>The language of a stored code or of a browser's language ("fi-FI"). Anything else is English.</summary>
    public static Tongue Parse(string? code)
    {
        var two = (code ?? "").Trim().ToLowerInvariant();
        two = two.Length >= 2 ? two[..2] : two;
        return All.FirstOrDefault(t => Code(t) == two);
    }

    /// <summary>The language's name in itself, for the list a teller chooses from.</summary>
    public static string Name(Tongue tongue) => tongue switch { Tongue.Finnish => "Suomi", Tongue.Swedish => "Svenska", Tongue.German => "Deutsch", Tongue.Spanish => "Español", _ => "English" };

    /// <summary>The language's name in English, for a model.</summary>
    public static string English(Tongue tongue) => tongue.ToString();

    /// <summary>The interviewer's voice in each language. All are Azure neural voices.</summary>
    public static string Voice(Tongue tongue) => tongue switch
    {
        Tongue.Finnish => "fi-FI-SelmaNeural",
        Tongue.Swedish => "sv-SE-SofieNeural",
        Tongue.German => "de-DE-KatjaNeural",
        Tongue.Spanish => "es-ES-ElviraNeural",
        _ => "en-GB-SoniaNeural",
    };

    private static readonly string[][] Months =
    [
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"],
        ["tammikuuta", "helmikuuta", "maaliskuuta", "huhtikuuta", "toukokuuta", "kesäkuuta", "heinäkuuta", "elokuuta", "syyskuuta", "lokakuuta", "marraskuuta", "joulukuuta"],
        ["januari", "februari", "mars", "april", "maj", "juni", "juli", "augusti", "september", "oktober", "november", "december"],
        ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"],
        ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"],
    ];

    /// <summary>Whether a word is a month of the language, in any of its forms: "toukokuuta" and "toukokuun" are both May in Finnish.</summary>
    /// <param name="word">The word in lower case.</param>
    public static bool IsMonth(string word, Tongue tongue) => Months[(int)tongue].Any(month =>
    {
        var name = month.ToLowerInvariant();
        return tongue == Tongue.Finnish ? word.StartsWith(name[..^2], StringComparison.Ordinal) : word == name;
    });

    /// <summary>A day as the language writes it. The month names are the app's own, so the server's culture has no part in it.</summary>
    public static string Date(DateOnly day, Tongue tongue, bool withYear = true)
    {
        var (d, month, year) = (day.Day.ToString(CultureInfo.InvariantCulture), Months[(int)tongue][day.Month - 1], day.Year.ToString(CultureInfo.InvariantCulture));

        return tongue switch
        {
            Tongue.Finnish or Tongue.German => withYear ? $"{d}. {month} {year}" : $"{d}. {month}",
            Tongue.Spanish => withYear ? $"{d} de {month} de {year}" : $"{d} de {month}",
            _ => withYear ? $"{d} {month} {year}" : $"{d} {month}",
        };
    }
}
