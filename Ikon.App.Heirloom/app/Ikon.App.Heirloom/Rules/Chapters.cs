/// <summary>The chapters a life is told in, in the order the book prints them. A chapter is in the book once a sentence belongs to it.</summary>
public enum Chapter
{
    Childhood,
    Family,
    School,
    Work,
    Love,
    Moving,
    HardTimes,
    Later,
    Other,
}

public static class Chapters
{
    public static readonly IReadOnlyList<Chapter> All = Enum.GetValues<Chapter>();

    // By chapter, then by language in the order of Tongue
    private static readonly string[][] Titles =
    [
        ["Childhood", "Lapsuus", "Barndomen", "Kindheit", "Infancia"],
        ["My family", "Perheeni", "Min familj", "Meine Familie", "Mi familia"],
        ["School days", "Kouluvuodet", "Skoltiden", "Schulzeit", "Años de escuela"],
        ["Working life", "Työelämä", "Arbetslivet", "Arbeitsleben", "Vida de trabajo"],
        ["Love and the wedding", "Rakkaus ja häät", "Kärleken och bröllopet", "Liebe und Hochzeit", "El amor y la boda"],
        ["The move", "Muutto", "Flytten", "Der Umzug", "La mudanza"],
        ["Hard times", "Vaikeat ajat", "Svåra tider", "Schwere Zeiten", "Tiempos difíciles"],
        ["Later years", "Myöhemmät vuodet", "Senare år", "Spätere Jahre", "Los últimos años"],
        ["Odds and ends", "Sekalaista", "Smått och gott", "Dies und das", "Un poco de todo"],
    ];

    public static string Title(Chapter chapter, Tongue tongue = Tongue.English) => Titles[(int)chapter][(int)tongue];

    /// <summary>What a model is told a chapter holds.</summary>
    public static string Holds(Chapter chapter) => chapter switch
    {
        Chapter.Childhood => "being a child: the first home, games, the street, what things smelled and sounded like",
        Chapter.Family => "parents, grandparents, brothers and sisters, children and grandchildren as people",
        Chapter.School => "school, teachers, friends there, learning a trade",
        Chapter.Work => "jobs, workplaces, the people worked with",
        Chapter.Love => "courting, a husband or wife, the wedding, married life",
        Chapter.Moving => "moving house, town or country, and journeys",
        Chapter.HardTimes => "war, illness, loss, being poor, a death",
        Chapter.Later => "retirement and the years since",
        _ => "anything that fits none of the others",
    };

    public static Chapter? Parse(string? key) => Enum.TryParse<Chapter>(key?.Trim(), ignoreCase: true, out var chapter) && Enum.IsDefined(chapter) && !(key ?? "").Any(char.IsDigit) ? chapter : null;
}
