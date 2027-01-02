/// <summary>The made-up weather of a made-up town. The host's AI words it, and may say no number that is not here.</summary>
public sealed record Weather(string Sky, int Degrees, string Wind, string Place);

/// <summary>A made-up dedication. Nobody in it has a name, so it is about no real person.</summary>
public sealed record Dedication(string From, string To, string For);

/// <summary>What the host has to talk about, all of it invented here: the AI chooses words and never facts.</summary>
public static partial class Night
{
    public const string Host = "Mara";
    public const string Town = "Port Halcyon";

    // Each sky with the coldest and the warmest it comes with, so that it never rains below freezing
    private static readonly (string Sky, int Coldest, int Warmest)[] Skies =
    [
        ("fog", -2, 8), ("light rain", 2, 12), ("a clear sky", -3, 10), ("drizzle", 2, 11), ("low cloud", -1, 11), ("a thin mist", 0, 9), ("sleet", -1, 2), ("a steady rain", 3, 12),
    ];
    private static readonly string[] Winds = ["hardly any wind", "a light wind from the west", "a cold wind off the water", "a breeze from the south", "a gusty wind from the north"];
    private static readonly string[] Places = ["the harbour", "the ring road", "the old town", "the hill", "the river", "the railway yard"];

    private static readonly string[] Senders = ["the night baker on Mill Street", "a nurse on her break", "the driver of the last tram", "somebody who can't sleep on the fourth floor", "the lighthouse keeper's cat sitter",
        "a student with an exam at nine", "the man who mops the station", "a new parent walking the hallway", "the taxi rank by the fountain", "a security guard at the aquarium"];

    private static readonly string[] Receivers = ["whoever left the porch light on", "the dog that waits by the ferry", "everybody on the early shift", "the neighbour who plays piano badly", "the one who is driving home right now",
        "a friend three time zones away", "the people still dancing in a kitchen", "anybody watching the kettle", "the crew of the night ferry", "the person who waved from the bridge"];

    private static readonly string[] Reasons = ["for keeping the lamp on", "because it is nearly morning", "for sharing an umbrella", "with a promise to call tomorrow", "for the soup", "because the bus did come after all",
        "for laughing at the right moment", "just because"];

    private static readonly string[] Musings = ["why a fridge hums louder at night", "the sound of the last tram", "who else is awake at this hour", "what the moon does over the harbour", "the smell of bread before dawn",
        "how a town sounds when it sleeps", "lists that people write at night", "the light that stays on in one window", "how slow a clock is after three", "songs that are only good in the dark"];

    public static Weather WeatherOf(int seed, int number)
    {
        var random = new Random(unchecked(seed * 31 + number * 977 + 1));
        var (sky, coldest, warmest) = Skies[random.Next(Skies.Length)];
        return new Weather(sky, random.Next(coldest, warmest + 1), Winds[random.Next(Winds.Length)], Places[random.Next(Places.Length)]);
    }

    public static Dedication DedicationOf(int seed, int number)
    {
        var random = new Random(unchecked(seed * 37 + number * 983 + 2));
        return new Dedication(Senders[random.Next(Senders.Length)], Receivers[random.Next(Receivers.Length)], Reasons[random.Next(Reasons.Length)]);
    }

    public static string MusingOf(int seed, int number) => Musings[new Random(unchecked(seed * 41 + number * 991 + 3)).Next(Musings.Length)];

    /// <summary>On this station it is always a little past three in the morning. The minutes are the real ones.</summary>
    public static (int Hour, int Minute) Clock(DateTimeOffset now) => (3, now.Minute);

    /// <summary>What the host is told before she writes a link, and the numbers she may say.</summary>
    /// <param name="number">Which link of the night it is.</param>
    /// <param name="played">The music that is ending, and the music that comes next.</param>
    public static (string Facts, IReadOnlyList<int> Told) Brief(LinkKind kind, int seed, int number, DateTimeOffset now, string played, string next)
    {
        var (hour, minute) = Clock(now);
        var facts = new StringBuilder();
        facts.Append(CultureInfo.InvariantCulture, $"Background, of which you use one detail at most: it is {hour}:{minute:00} in the morning in {Town}. The music that just played is called \"{played}\". The music that comes next is called \"{next}\".\n");
        facts.Append("What to say now: ");
        List<int> told = [hour, minute];

        switch (kind)
        {
            case LinkKind.Weather:
                var weather = WeatherOf(seed, number);
                told.Add(weather.Degrees);
                told.Add(Math.Abs(weather.Degrees));
                facts.Append(CultureInfo.InvariantCulture, $"the weather, which is {weather.Sky} over {weather.Place}, {weather.Degrees} degrees, {weather.Wind}.");
                break;

            case LinkKind.Dedication:
                var dedication = DedicationOf(seed, number);
                facts.Append(CultureInfo.InvariantCulture, $"read out this dedication: from {dedication.From}, to {dedication.To}, {dedication.For}.");
                break;

            case LinkKind.Phones:
                facts.Append("tell the listeners that the phone lines are open: they press Call in, wait for their line, and talk to you on the air.");
                break;

            case LinkKind.Musing:
                facts.Append(CultureInfo.InvariantCulture, $"think aloud for a moment about {MusingOf(seed, number)}.");
                break;

            default:
                facts.Append("say what station this is and who you are, in a way you have not said it before.");
                break;
        }

        return (facts.ToString(), told);
    }

    /// <summary>
    /// What the host is told before she answers a caller, and the numbers she may say. She gets the weather only when the caller's words are about it,
    /// and the time only when they are about that, or every answer would recite both. The weather is the one she last read out, so she does not contradict herself.
    /// </summary>
    /// <param name="number">Which link of the night comes next.</param>
    /// <param name="turn">Which turn of the call this is, from 1.</param>
    /// <param name="said">What the caller said, after the check.</param>
    public static (string Facts, IReadOnlyList<int> Told) CallBrief(int seed, int number, DateTimeOffset now, int line, int turn, bool isLast, string said)
    {
        var (hour, minute) = Clock(now);
        var facts = new StringBuilder();
        List<int> told = [hour, line];

        if (AboutWeather().IsMatch(said))
        {
            var weather = WeatherOf(seed, Station.LastLink(LinkKind.Weather, number));
            told.Add(weather.Degrees);
            told.Add(Math.Abs(weather.Degrees));
            facts.Append(CultureInfo.InvariantCulture, $"The weather in {Town}: {weather.Sky} over {weather.Place}, {weather.Degrees} degrees, {weather.Wind}.\n");
        }

        if (AboutTime().IsMatch(said))
        {
            told.Add(minute);
            facts.Append(CultureInfo.InvariantCulture, $"The time: {hour}:{minute:00} in the morning.\n");
        }

        facts.Append(CultureInfo.InvariantCulture, $"The caller is on line {line}.{(isLast ? " This is the last turn of the call: say goodnight." : turn == 1 ? " This is the first thing they say." : "")}");
        return (facts.ToString(), told);
    }

    [GeneratedRegex(@"\b(weather|rain\w*|snow\w*|fog\w*|wind\w*|cold|warm|degrees|temperature|forecast|storm\w*|outside)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AboutWeather();

    [GeneratedRegex(@"\b(time|clock|o'clock|hour|late|early)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AboutTime();
}
