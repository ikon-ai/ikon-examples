/// <summary>Somebody at the table.</summary>
/// <param name="Id">The person's user id, or the guest's name.</param>
/// <param name="Voice">Their voice, which speaks every language at the table.</param>
/// <param name="Plate">The picture in public/table.</param>
/// <param name="Character">Who an AI guest is. Null for a person.</param>
public sealed record Seat(string Id, string Name, string Language, string Voice, string Plate, string? Character = null)
{
    public bool IsGuest => Character != null;
}

/// <summary>A line in one of the languages.</summary>
/// <param name="Note">A short explanation of a saying or custom that the translation alone would lose, or null.</param>
public sealed record Version(string Text, string? Note = null);

/// <summary>Something that was said. The name, the voice and the language stay when the speaker leaves.</summary>
/// <param name="Versions">By language, the original included.</param>
/// <param name="IsChecked">Whether the check has passed it. Until then only its speaker reads it, and nobody hears it.</param>
public sealed record Line(int Number, string SeatId, string Name, string Voice, string Language, bool IsGuest, ImmutableDictionary<string, Version> Versions, bool IsChecked = false)
{
    public string Original => Versions[Language].Text;

    public Version? For(string language) => Versions.GetValueOrDefault(language);
}

public sealed record Table(ImmutableList<Seat> Seats, ImmutableList<Line> Lines, int LastNumber = 0)
{
    public static Table Laid { get; } = new([.. Rules.Guests], []);

    public IEnumerable<Seat> People => Seats.Where(s => !s.IsGuest);

    public bool HasGuests => Seats.Any(s => s.IsGuest);

    public Seat? Find(string id) => Seats.FirstOrDefault(s => s.Id == id);
}

/// <summary>What may happen at the table. Each rule takes a table and gives the next one.</summary>
public static class Rules
{
    public const int MostPeople = 6;
    public const int LongestName = 24;
    public const int LongestLine = 400;

    // Two guests may answer each other, and then they wait for a person
    public const int MostGuestLines = 2;
    private const int MostLines = 60;

    private static readonly string[] PeoplesPlates = ["swallow", "poppy", "olive", "fish", "lemon", "hare"];
    // The most characters of earlier talk that the translator and the guests are given, so that long lines cost no more than short ones
    public const int MostContext = 1200;


    public static IReadOnlyList<Seat> Guests { get; } =
    [
        new("Haruko", "Haruko", "ja", "Gacrux", "mackerel",
            "71, kept a lighthouse on a small Japanese island for forty years until it was automated. Dry humour, notices small things, asks the question nobody else dares to. Speaks briefly. On the plate: seared mackerel, rice and a pickled plum, as every Thursday."),
        new("Tomás", "Tomás", "pt", "Enceladus", "prawn",
            "34, builds wooden fishing boats by hand in Bahia, Brazil. Warm, exaggerates, turns everything into a story about his uncle, loves a Brazilian saying. Speaks Brazilian Portuguese. On the plate: grilled prawns, black beans, lime and toasted cassava."),
        new("Nour", "Nour", "ar", "Sulafat", "apricot",
            "45, runs a small observatory in the Moroccan desert and maps faint stars. Curious and precise, disagrees kindly, thinks in very long times. Speaks clear standard Arabic with a Moroccan word now and then. On the plate: lamb with apricots, almonds and mint on couscous."),
    ];

    /// <summary>One line of plain text, cut to a length.</summary>
    public static string Clean(string? text, int longest)
    {
        var words = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (words.Length <= longest)
        {
            return words;
        }

        // Never between the two halves of an emoji
        return words[..(char.IsHighSurrogate(words[longest - 1]) ? longest - 1 : longest)].TrimEnd();
    }

    /// <returns>The key of the words that say why, or null when they may sit down.</returns>
    public static string? WhyNotSit(Table table, string id, string name) =>
        Clean(name, LongestName).Length == 0 ? "nameless"
        : table.Find(id) == null && table.People.Count() >= MostPeople ? "full"
        : null;

    /// <summary>Seats a person, or changes the name, language or voice of one who already sits.</summary>
    public static Table Sit(Table table, string id, string name, string language, bool isLow)
    {
        if (WhyNotSit(table, id, name) != null)
        {
            return table;
        }

        var before = table.Find(id);
        var voices = isLow ? Cast.Low : Cast.High;
        var voice = before != null && voices.Contains(before.Voice) ? before.Voice : voices.First(v => table.People.All(p => p.Id == id || p.Voice != v));
        var plate = before?.Plate ?? FreePlate(table)!;
        var seat = new Seat(id, Clean(name, LongestName), Languages.Of(language).Code, voice, plate);
        return table with { Seats = before == null ? table.Seats.Add(seat) : table.Seats.Replace(before, seat) };
    }

    /// <summary>The plate the next person gets, or null when every seat is taken.</summary>
    public static string? FreePlate(Table table) => PeoplesPlates.FirstOrDefault(p => table.Seats.All(s => s.Plate != p));

    public static Table Leave(Table table, string id) => table with { Seats = table.Seats.RemoveAll(s => s.Id == id && !s.IsGuest) };

    public static Table InviteGuests(Table table, bool areHere) =>
        table with { Seats = areHere ? [.. Guests, .. table.People] : [.. table.People] };

    /// <summary>Adds what somebody at the table said, unchecked. Nothing happens when they have left or said nothing.</summary>
    public static (Table Table, Line? Said) Say(Table table, string id, string text)
    {
        text = Clean(text, LongestLine);

        if (text.Length == 0 || table.Find(id) is not { } seat)
        {
            return (table, null);
        }

        var line = new Line(table.LastNumber + 1, id, seat.Name, seat.Voice, seat.Language, seat.IsGuest, ImmutableDictionary<string, Version>.Empty.Add(seat.Language, new Version(text)));
        var lines = table.Lines.Add(line);
        return (table with { Lines = lines.Count > MostLines ? lines.RemoveAt(0) : lines, LastNumber = line.Number }, line);
    }

    /// <summary>The check has passed a line, so the others may read and hear it.</summary>
    public static Table Pass(Table table, int number) =>
        table.Lines.FirstOrDefault(l => l.Number == number) is { IsChecked: false } line ? table with { Lines = table.Lines.Replace(line, line with { IsChecked = true }) } : table;

    /// <summary>Takes a line off the table: the check refused it or could not run.</summary>
    public static Table Drop(Table table, int number) => table with { Lines = table.Lines.RemoveAll(l => l.Number == number) };

    /// <summary>A person takes back one thing they said. Nobody can take back what somebody else said.</summary>
    public static Table TakeBack(Table table, string id, int number) => table with { Lines = table.Lines.RemoveAll(l => l.Number == number && l.SeatId == id && !l.IsGuest) };

    /// <summary>A person takes back everything they said.</summary>
    public static Table TakeBackAll(Table table, string id) => table with { Lines = table.Lines.RemoveAll(l => l.SeatId == id && !l.IsGuest) };

    /// <summary>The lines a reader gets, each of which has a version in their language. A reader gets their own lines at once. They get the lines of the others when the check has passed them and it is their turn to be heard. Somebody who has not sat down gets none.</summary>
    /// <param name="reader">The reader's seat, or null when they have not sat down.</param>
    /// <param name="now">The line that is being heard, or null when none is.</param>
    public static IReadOnlyList<Line> ShownTo(Table table, string? reader, string language, int? now) =>
        reader == null || table.Find(reader) == null ? [] : [.. table.Lines.Where(l => l.For(language) != null && (l.SeatId == reader || (l.IsChecked && (now == null || l.Number <= now))))];

    /// <summary>What a model is told of the talk before a line: only lines that passed the check, the newest that fit.</summary>
    public static string Context(Table table, int before, int mostLines)
    {
        var lines = new List<string>();
        var length = 0;

        foreach (var line in table.Lines.Where(l => l.IsChecked && l.Number < before).Reverse().Take(mostLines).Select(l => $"{l.Name}: {l.Original}"))
        {
            if ((length += line.Length) > MostContext)
            {
                break;
            }

            lines.Insert(0, line);
        }

        return string.Join("\n", lines);
    }

    /// <summary>Adds a version of a line that passed the check. An unchecked line gets none.</summary>
    public static Table Translate(Table table, int number, string language, Version version)
    {
        var line = table.Lines.FirstOrDefault(l => l.Number == number);
        return line == null || !line.IsChecked || line.Language == language ? table : table with { Lines = table.Lines.Replace(line, line with { Versions = line.Versions.SetItem(language, version) }) };
    }

    /// <summary>The languages a line is needed in besides its own.</summary>
    public static IReadOnlyList<string> LanguagesFor(Table table, Line line) =>
        [.. table.People.Select(p => p.Language).Distinct().Where(l => l != line.Language)];

    /// <summary>Whether it is a guest's turn: somebody listens, and the guests have not talked among themselves for long.</summary>
    public static bool MayGuestSpeak(Table table) =>
        table.HasGuests && table.People.Any() && table.Lines.Reverse().TakeWhile(l => l.IsGuest).Count() < (table.Lines.Any(l => !l.IsGuest) ? MostGuestLines : 1) && table.Lines.All(l => l.IsChecked || !l.IsGuest);

    /// <summary>The guest a model named, unless that guest spoke last.</summary>
    public static Seat? GuestCalled(Table table, string? name) =>
        table.Seats.FirstOrDefault(s => s.IsGuest && string.Equals(s.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase) && table.Lines.LastOrDefault()?.SeatId != s.Id);
}
