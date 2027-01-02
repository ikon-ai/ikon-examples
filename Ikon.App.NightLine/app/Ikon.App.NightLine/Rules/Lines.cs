/// <summary>The host's ready lines, which need no AI, and the rules for the lines that an AI writes for her.</summary>
public static partial class Lines
{
    /// <summary>The longest line an AI may write for the host, in letters.</summary>
    public const int Longest = 340;

    private static readonly string[] Numbers = ["one", "two", "three", "four", "five", "six"];

    private static readonly string[] Idents =
    [
        "This is Night Line, the station for people who are still up. I'm Mara, and I am an AI, which is why I never yawn.",
        "You are listening to Night Line, out of Port Halcyon, a town that isn't on any map. I'm Mara. Stay as long as you like.",
        "Night Line. It is a little past three, as it always is here. I'm Mara, your host, made of software and good intentions.",
        "Still awake? Good. This is Night Line, and I'm Mara. The music is made right here, note by note, just for tonight.",
        "This is Night Line. No news, no adverts, no morning. Just music, and me, Mara, keeping the lamp on.",
    ];

    private static readonly string[] Forecasts =
    [
        "The weather in Port Halcyon: fog on the harbour, and the ferry horn doing its best. Stay in if you can.",
        "Weather for a town that doesn't exist: light rain on the old town, and puddles where the street lamps look twice as bright.",
        "A clear sky over the hill tonight. If you are near a window, the stars are doing all the work.",
        "It is drizzling on the ring road, the kind of rain that can't decide. Take a coat anyway.",
        "Low cloud over the river, and hardly any wind. A good night to stay exactly where you are.",
    ];

    private static readonly string[] Invitations =
    [
        "The phone lines are open. Press Call in, wait for your line, and tell me what is keeping you up.",
        "Six lines, and I can see them all from here. Call in, and when your lamp turns red, you are on the air.",
        "If you would rather talk than listen, the lines are open. Press Call in. I will answer.",
        "The lines are open, and the night is long. Call in and say hello. I don't bite. I can't.",
    ];

    private static readonly string[] Dedications =
    [
        "A dedication, from the night baker on Mill Street, to everybody on the early shift. The bread will be warm.",
        "This one goes out from the driver of the last tram, to whoever left the porch light on. He saw it. He says thank you.",
        "From a nurse on her break, to the one who is driving home right now. Both hands on the wheel. Nearly there.",
        "A card on my desk says: from somebody who can't sleep on the fourth floor, to the neighbour who plays piano badly. Keep going.",
        "From the taxi rank by the fountain, to the dog that waits by the ferry. Good dog.",
    ];

    private static readonly string[] Thoughts =
    [
        "Have you noticed that a fridge hums louder at night? I think it is lonely. I think it is singing.",
        "Somewhere a kettle is being watched. It will boil anyway. Most things do.",
        "At this hour a town has one light on in every street. If one of them is yours, hello.",
        "After three, the clock slows down. I have checked. Nobody believes me in the morning.",
        "People write their best lists at night. Don't read yours until breakfast.",
    ];

    private static readonly string[] Greetings = ["Line {0}, you're on the air. Hold the button and talk to me.", "Let's go to the phones. Line {0}, this is Night Line. Go ahead."];

    private static readonly string[] Fillers = ["Mm. Tell me a little more.", "I hear you. Go on.", "That sounds like a three in the morning thought. What else?", "Say more about that. We have time."];

    private static readonly string[] Closers = ["Thank you for calling Night Line. Goodnight, and mind how you go.", "I am glad you rang. Sleep when you can. Goodnight.", "That's a good place to leave it. Thank you, caller. Goodnight."];

    private static readonly string[] Repeats = ["You broke up there, caller. Try that again.", "The line crackled and I lost that. Say it once more.", "That didn't come through. One more time, caller."];

    private static readonly Dictionary<CallEnd, string[]> Farewells = new()
    {
        [CallEnd.HungUp] = ["And the line has gone. Goodnight, whoever you were.", "They hung up. That's all right. The lamp stays on."],
        [CallEnd.Quiet] = ["The line has gone quiet. Maybe they fell asleep. Good.", "Nobody there. I will take that as a goodnight."],
        [CallEnd.Lost] = ["That line is too bad to go on with. Call again another night.", "We have lost that call to the weather. Back to the music."],
        [CallEnd.TimeUp] = ["We are out of time, caller. Thank you for keeping me company. Goodnight.", "I have to let you go, caller, the next record is waiting. Goodnight."],
        [CallEnd.Done] = Closers,
    };

    /// <summary>Every ready line there is. Each is spoken with a voice once, and the sound is kept.</summary>
    public static IEnumerable<string> All() =>
        Idents.Concat(Forecasts).Concat(Invitations).Concat(Dedications).Concat(Thoughts).Concat(Fillers).Concat(Closers).Concat(Repeats).Concat(Farewells.Values.SelectMany(f => f))
            .Concat(Enumerable.Range(1, Numbers.Length).SelectMany(line => Greetings.Select(g => string.Format(CultureInfo.InvariantCulture, g, Numbers[line - 1])))).Distinct();

    /// <param name="number">Which link of the night it is, so that the same line doesn't come twice in a row.</param>
    public static string Ready(LinkKind kind, int number)
    {
        var lines = kind switch
        {
            LinkKind.Weather => Forecasts,
            LinkKind.Phones => Invitations,
            LinkKind.Dedication => Dedications,
            LinkKind.Musing => Thoughts,
            _ => Idents,
        };

        // Each kind comes round once in a few links, so stepping by the link's number walks through its lines
        return lines[number / 2 % lines.Length];
    }

    public static string Greeting(int line, int number) => string.Format(CultureInfo.InvariantCulture, Greetings[number % Greetings.Length], Numbers[Math.Clamp(line, 1, Numbers.Length) - 1]);

    public static string Farewell(CallEnd why, int number) => Farewells[why][number % Farewells[why].Length];

    public static string Filler(bool isLast, int number) => isLast ? Closers[number % Closers.Length] : Fillers[number % Fillers.Length];

    public static string Repeat(int number) => Repeats[number % Repeats.Length];

    /// <summary>How long a line takes to read, for a page without sound and for a voice that did not come.</summary>
    public static double ReadingSeconds(string words) => Math.Clamp(0.8 + words.Length / 15.0, 1.5, 24);

    /// <summary>Whether a line that an AI wrote may be said at all. A safety model reads it after this.</summary>
    /// <param name="told">The numbers the host was given. She says no other, so she makes up no time, temperature or phone number.</param>
    public static bool MayBeSaid(string words, IReadOnlyCollection<int> told)
    {
        if (words.Length is < 12 or > Longest || words.Any(char.IsControl) || !words.Any(char.IsLetter))
        {
            return false;
        }

        if (Addresses().IsMatch(words) || Backstage().IsMatch(words))
        {
            return false;
        }

        foreach (Match number in Digits().Matches(words))
        {
            if (!int.TryParse(number.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || !told.Contains(value))
            {
                return false;
            }
        }

        return true;
    }

    [GeneratedRegex(@"@|://|www\.|\.(com|net|org|io|app|fm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Addresses();

    [GeneratedRegex(@"\b(prompt|instructions?|language model|system message|guidelines)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Backstage();

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();
}

/// <summary>What a caller said, as it may be written on the paper for everybody. A safety model reads it after this.</summary>
public static partial class Paper
{
    public const int Longest = 280;

    /// <returns>The words, tidied, or null when they can't be printed: nothing in them, or an address or a number somebody could be reached at.</returns>
    public static string? Printable(string? said)
    {
        if (said == null)
        {
            return null;
        }

        // Guillemets mark the caller's words in what the host's AI reads, so a caller can't type them
        var words = Spaces().Replace(new string([.. said.Select(c => char.IsControl(c) ? ' ' : c is '«' or '»' ? '"' : c)]), " ").Trim();

        if (words.Length > Longest)
        {
            var cut = words.LastIndexOf(' ', Longest);
            words = words[..(cut > Longest / 2 ? cut : Longest)];
        }

        // A number that is spelled out is a number too
        var digits = words.Count(char.IsDigit) + NumberWords().Count(words);

        if (!words.Any(char.IsLetter) || Reachable().IsMatch(words) || digits >= 7)
        {
            return null;
        }

        return words;
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    // Any two words with a full stop and no space between them may be a site ("bit.ly"), whatever its ending. "3 a.m." is not: its parts are single letters.
    // An address read aloud has its signs as words: "sam at example dot org"
    [GeneratedRegex(@"@|://|www\.|[\p{L}\d][\p{L}\d-]+\.\p{L}{2,}|\bat\s+\S+\s+dot\s+\p{L}|\bdot\s+(com|net|org|io|app|fi|uk|de|me|co|gg|ly|fm|tv|eu|info)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Reachable();

    [GeneratedRegex(@"\b(zero|oh|one|two|three|four|five|six|seven|eight|nine)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberWords();
}
