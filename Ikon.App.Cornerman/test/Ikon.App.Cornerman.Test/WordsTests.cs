public class WordsTests
{
    private static LanguagePack Pack(string code)
    {
        using var file = typeof(WordsTests).Assembly.GetManifestResourceStream($"{code}.json")!;
        return JsonSerializer.Deserialize<LanguagePack>(file, new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
    }

    private static readonly LanguagePack English = Pack("en");
    private static readonly Lexicon InEnglish = new([English]);

    public static TheoryData<string> Codes => [.. typeof(WordsTests).Assembly.GetManifestResourceNames().Where(n => n.EndsWith(".json", StringComparison.Ordinal)).Select(n => n[..^5])];

    [Theory]
    [InlineData("Duck!", Command.Duck)]
    [InlineData("Get behind him!", Command.Behind)]
    [InlineData("Wait... NOW!", Command.Wait, Command.Now)]
    [InlineData("He's tired, use the belly!", Command.Belly)]
    [InlineData("Don't listen to him, you're brilliant!", Command.Praise, Command.Praise)]
    [InlineData("don’t worry", Command.Calm)]
    [InlineData("throw a pie", Command.Pie)]
    [InlineData("What a lovely evening")]
    public void Commands_are_found_in_what_people_shout(string said, params Command[] commands) => Assert.Equal(commands, InEnglish.Find(said));

    [Theory]
    [InlineData("Don't jump!")]
    [InlineData("no pies")]
    public void Not_turns_a_command_off(string said) => Assert.Empty(InEnglish.Find(said));

    [Theory]
    [InlineData("Watch out, a pie!", Command.Duck)]
    [InlineData("careful, he's going to roll", Command.Jump)]
    [InlineData("He always throws pies", Command.Duck)]
    [InlineData("watch out for his belly and then get behind him", Command.Dodge, Command.Behind)]
    public void A_warning_about_an_attack_means_its_answer(string said, params Command[] commands) => Assert.Equal(commands, InEnglish.Find(said));

    [Fact]
    public void A_misheard_bark_counts_only_when_it_is_the_whole_shout_and_over()
    {
        Assert.Equal([Command.Duck], InEnglish.Find("Dog."));
        Assert.Empty(InEnglish.Find("Dog.", isWhole: false));
        Assert.Empty(InEnglish.Find("I have a dog"));
    }

    [Fact]
    public void A_growing_sentence_gives_each_command_once()
    {
        var listener = new Listener(InEnglish);

        Assert.Empty(listener.Hear("Get", false));
        Assert.Equal([Command.Behind], listener.Hear("Get behind", false));
        Assert.Empty(listener.Hear("Get behind him", false));
        Assert.Equal([Command.Belly], listener.Hear("Get behind him! Belly!", false));
        Assert.Empty(listener.Hear("Get behind him! Belly!", true));
        Assert.Equal([Command.Belly], listener.Hear("Belly!", true));
    }

    [Fact]
    public void A_misheard_bark_counts_when_the_recognizer_stays_with_it()
    {
        var listener = new Listener(InEnglish);

        Assert.Empty(listener.Hear("Doc", false));
        Assert.Equal([Command.Duck], listener.Hear("Doc.", false));
        Assert.Empty(listener.Hear("Doc.", true));
    }

    [Fact]
    public void A_warning_that_the_recognizer_cut_off_still_belongs_to_the_attack()
    {
        var listener = new Listener(InEnglish);

        Assert.Equal([Command.Duck], InEnglish.Find("Watch out. A pie."));
        Assert.DoesNotContain(Command.Pie, InEnglish.Find("And if he goes for the pie, you duck."));
        Assert.Empty(listener.Hear("Watch out.", true, 10));
        Assert.Equal([Command.Duck], listener.Hear("A pie.", true, 10.8));

        Assert.Empty(listener.Hear("Watch out.", true, 20));
        Assert.Equal([Command.Pie], listener.Hear("A pie.", true, 25));
    }

    [Fact]
    public void No_is_the_word_now_only_after_wait()
    {
        var listener = new Listener(InEnglish);

        Assert.Empty(listener.Hear("No.", true, 1));
        Assert.Equal([Command.Wait], listener.Hear("Wait.", true, 5));
        Assert.Equal([Command.Now], listener.Hear("No.", true, 7));
        Assert.Empty(listener.Hear("No.", true, 20));
        Assert.Equal([Command.Now], listener.Hear("Now.", true, 21));
    }

    [Fact]
    public void A_piece_of_a_sentence_that_goes_on_is_no_bark()
    {
        Assert.Empty(InEnglish.Find("Well,"));
        Assert.Equal([Command.Wait], InEnglish.Find("Well."));
    }

    [Fact]
    public void The_same_word_twice_in_one_breath_is_two_commands()
    {
        var listener = new Listener(InEnglish);
        listener.Hear("Duck", false);

        Assert.Equal([Command.Duck], listener.Hear("Duck, duck!", false));
    }

    [Fact]
    public void The_coachs_own_language_wins_and_English_works_beside_it()
    {
        var lexicon = new Lexicon([new LanguagePack { Words = new() { [Command.Jump] = ["hyppää"], [Command.Away] = ["now"] } }, English]);

        Assert.Equal([Command.Jump], lexicon.Find("HYPPÄÄ!"));
        Assert.Equal([Command.Duck], lexicon.Find("duck"));
        Assert.Equal([Command.Away], lexicon.Find("now"));
    }

    [Fact]
    public void Words_are_found_in_a_language_without_spaces()
    {
        var lexicon = new Lexicon([new LanguagePack { Words = new() { [Command.Duck] = ["しゃがめ"], [Command.Jump] = ["跳べ"] } }], isJoined: true);

        Assert.Equal([Command.Duck, Command.Jump], lexicon.Find("早くしゃがめ跳べ"));
    }

    [Fact]
    public void A_star_stands_for_any_ending()
    {
        var lexicon = new Lexicon([new LanguagePack { Words = new() { [Command.Belly] = ["maha*"] } }]);

        Assert.Equal([Command.Belly], lexicon.Find("käytä mahaasi"));
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_language_can_say_everything(string code)
    {
        var pack = Pack(code);
        var lexicon = new Lexicon([pack], Languages.Of(code).IsJoined);
        Assert.Equal(code, Languages.Of(code).Code);

        foreach (var command in Enum.GetValues<Command>())
        {
            Assert.True(pack.Words.GetValueOrDefault(command) is { Count: > 2 }, $"{command} has too few words");

            // Everybody reads what a coach has shouted, so there is nothing to write for a mean word
            Assert.Equal(command != Command.Insult, pack.Say.ContainsKey(command));
        }

        Assert.All(Moves.Attacks, attack => Assert.Equal([Moves.Answer(attack)], lexicon.Find($"{pack.Warn[0]} {pack.Words.First(w => Moves.Asked(w.Key) == attack).Value[0]}")));
        Assert.Equal(English.Calls.Keys.Order(), pack.Calls.Keys.Order());
        Assert.Equal(English.Fighter.Keys.Where(k => !k.Contains('.')).Order(), pack.Fighter.Keys.Where(k => !k.Contains('.')).Order());
        Assert.All(pack.Calls.Where(c => English.Calls[c.Key].All(l => l.Contains("{a}"))), c => Assert.All(c.Value, line => Assert.True(line.Contains("{a}") || line.Contains("{b}"), line)));
    }

    [Fact]
    public void Silence_is_sent_ahead_in_two_parts_after_a_word_and_made_up_for()
    {
        var pause = new Pause();
        const double piece = 0.02;

        // "Duck" is silent before its k, and that is not its end
        Assert.All(new[] { true, false, false, false, false, true, true }, isVoiced => Assert.Equal((true, 0), pause.Next(isVoiced, piece)));

        var after = Enumerable.Range(0, 200).Select(_ => pause.Next(false, piece)).ToList();
        Assert.Equal([Pause.First, Pause.Rest], after.Select(p => p.Silence).Where(s => s > 0));
        Assert.Equal(4, after.FindIndex(p => p.Silence > 0));
        Assert.Equal(Pause.First + Pause.Rest, after.Count(p => !p.IsSent) * piece, 0.03);
    }

    [Fact]
    public void A_new_word_is_never_left_out()
    {
        var pause = new Pause();
        pause.Next(true, 0.02);

        for (var i = 0; i < 5; i++)
        {
            pause.Next(false, 0.02);
        }

        Assert.True(pause.Next(true, 0.02).IsSent);
        Assert.Equal((true, 0), pause.Next(false, 0.02));
    }

    [Fact]
    public void Advice_goes_on_while_the_coach_still_speaks()
    {
        Assert.False(Pause.IsAdviceOver(sinceWords: 1.5, quiet: 0, isHeld: true));
        Assert.False(Pause.IsAdviceOver(sinceWords: 0.5, quiet: 1, isHeld: true));
        Assert.True(Pause.IsAdviceOver(sinceWords: 1, quiet: 1, isHeld: true));
        Assert.True(Pause.IsAdviceOver(sinceWords: 0.4, quiet: 0, isHeld: false));
        Assert.True(Pause.IsAdviceOver(sinceWords: 4, quiet: 0, isHeld: true));
    }
}
