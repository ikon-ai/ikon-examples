/// <summary>The words of each language: what a coach can shout, and what the fighters and the announcer say.</summary>
public partial class CornermanApp
{
    private readonly ConcurrentDictionary<string, LanguagePack> _packs = new();
    private readonly ConcurrentDictionary<string, Lexicon> _lexicons = new();
    private readonly ConcurrentDictionary<string, bool> _writing = new();

    private LanguagePack English => _packs["en"];

    /// <summary>The words of a language, or the English ones until they are there.</summary>
    private LanguagePack PackOf(Language language) => _packs.GetValueOrDefault(language.Code) ?? English;

    /// <summary>English works beside every other language, because "jump" is shouted everywhere.</summary>
    private Lexicon LexiconOf(Language language) => _lexicons.GetOrAdd($"{language.Code} {_packs.ContainsKey(language.Code)}", _ => new Lexicon(language.Code == "en" ? [English] : [PackOf(language), English], language.IsJoined));

    private static Language LanguageOf(Coach coach, string? locale) => coach.Language is { Length: > 0 } chosen ? Languages.Of(chosen) : Languages.ForLocale(locale);

    private Language LanguageOf(IClient<ClientParameters> client) => LanguageOf(_coach.ValueFor(client.UserId), client.Context.Locale);

    private async Task PackAsync(Language language)
    {
        foreach (var code in new[] { "en", language.Code }.Where(c => !_packs.ContainsKey(c)))
        {
            var file = $"languages/{code}.json";

            if (await app.Files.Private.ExistsAsync(file))
            {
                _packs[code] = JsonSerializer.Deserialize<LanguagePack>(await app.Files.Private.ReadTextAsync(file), Json)!;
            }
            else if (await KeptPackAsync(code) is { } kept)
            {
                _packs[code] = kept;
            }
            else if (_writing.TryAdd(code, true))
            {
                // Until it is written, English words work and the AI understands the rest
                WritePackAsync(language).ObserveInBackground();
            }
        }
    }

    private async Task<LanguagePack?> KeptPackAsync(string code)
    {
        try
        {
            return await FindPackAsync(code);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The words of language {code} could not be read, so they are written again: {e.Message}");
            return null;
        }
    }

    private async Task WritePackAsync(Language language)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                var draft = await Emerge.Run<PackDraft>(LLMModel.Gemini38Flash, pass =>
                {
                    pass.SystemPrompt = Script.Translator;
                    pass.Command = $"The language is {language.English}.\n\nThe English file:\n{JsonSerializer.Serialize(PackDraft.Of(English), Json)}";
                    pass.ReasoningEffort = ReasoningEffort.Low;
                }).AsTask().WaitAsync(TimeSpan.FromSeconds(60));

                if (draft.WhyNot() is { } flaw)
                {
                    Log.Instance.Warning($"Attempt {attempt} to write the words of {language.English} can't be used: {flaw}");
                    continue;
                }

                // Everybody with this language will see and hear the lines
                if (await draft.ToPack().CheckedAsync(lines => JudgeAsync(lines)) is not { } pack)
                {
                    Log.Instance.Warning($"Attempt {attempt} to write the words of {language.English} can't be used: the lines could not be checked");
                    continue;
                }

                _packs[language.Code] = pack;
                await SavePackAsync(language.Code, pack);
                Log.Instance.Info($"The words of {language.English} were written by an AI");
                return;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to write the words of {language.English} failed: {e.Message}");
            }
        }

        // The next person with this language starts it again
        _writing.TryRemove(language.Code, out _);
    }

    private async Task ChooseLanguageAsync(string code)
    {
        var client = ReactiveScope.ClientId;
        var language = Languages.Of(code);
        _coach.Update(c => c with { Language = language.Code });
        await PackAsync(language);
        var hall = HallOf(client);

        foreach (var corner in hall.Corners.Where(c => c.Client == client))
        {
            corner.Language = language;
        }

        // The recognizer listens for one language at a time
        CloseEar(client);
        Show(hall);
        await SaveCoachAsync(ReactiveScope.UserId, "language");
    }
}

/// <summary>A language pack in the shape that an AI fills in, and what it has to hold to be used.</summary>
public sealed class PackDraft
{
    public sealed class Meaning
    {
        [Description("The command, exactly as in the English file")]
        public Command Command { get; set; }

        [Description("6 to 14 short things people really shout for it, in small letters, with common endings and sound-alikes. The first one is the best")]
        public List<string> Words { get; set; } = [];

        [Description("How it is written on the screen, one or two words with an exclamation mark")]
        public string Say { get; set; } = "";
    }

    public sealed class Lines
    {
        [Description("The occasion, exactly as in the English file")]
        public string Occasion { get; set; } = "";

        [Description("The lines, about as many as in English")]
        public List<string> Texts { get; set; } = [];
    }

    public List<Meaning> Commands { get; set; } = [];

    [Description("Words that turn the next command off, as in: don't duck")]
    public List<string> Not { get; set; } = [];

    [Description("Words that make the name of an attack a warning, as in: watch out for the pie")]
    public List<string> Warn { get; set; } = [];

    public List<Lines> Fighter { get; set; } = [];

    public List<Lines> Announcer { get; set; } = [];

    public static PackDraft Of(LanguagePack pack) => new()
    {
        Commands = [.. pack.Words.Select(w => new Meaning { Command = w.Key, Words = [.. w.Value.Take(14)], Say = pack.Say.GetValueOrDefault(w.Key, "") })],
        Not = pack.Not,
        Warn = pack.Warn,
        Fighter = [.. pack.Fighter.Where(f => !f.Key.Contains('.')).Select(f => new Lines { Occasion = f.Key, Texts = f.Value })],
        Announcer = [.. pack.Calls.Select(c => new Lines { Occasion = c.Key, Texts = c.Value })],
    };

    /// <returns>What is missing, or null when the pack can be used.</returns>
    public string? WhyNot() => Enum.GetValues<Command>().FirstOrDefault(c => !Commands.Any(m => m.Command == c && m.Words.Count > 0), (Command)(-1)) is var missing && (int)missing >= 0
        ? $"there are no words for {missing}"
        : null;

    public LanguagePack ToPack() => new()
    {
        Words = Commands.GroupBy(c => c.Command).ToDictionary(g => g.Key, g => g.SelectMany(m => m.Words).Where(w => w.Trim().Length > 0).Take(20).ToList()),
        Say = Commands.Where(c => c.Command != Command.Insult && c.Say.Length is > 0 and < 30).GroupBy(c => c.Command).ToDictionary(g => g.Key, g => g.First().Say),
        Not = Not,
        Warn = Warn,
        Fighter = Texts(Fighter),
        Calls = Texts(Announcer),
    };

    // An occasion that is missing is said in English
    private static Dictionary<string, List<string>> Texts(List<Lines> lines) =>
        lines.GroupBy(l => l.Occasion).Select(g => (g.Key, Texts: g.SelectMany(l => l.Texts).Where(t => t.Length is > 0 and < 120).ToList())).Where(g => g.Texts.Count > 0).ToDictionary(g => g.Key, g => g.Texts);
}
