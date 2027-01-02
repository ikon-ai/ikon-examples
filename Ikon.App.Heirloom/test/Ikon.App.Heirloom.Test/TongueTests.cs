public class TongueTests
{
    [Fact]
    public void Every_text_is_there_in_every_language_with_the_same_gaps_to_fill()
    {
        Assert.All(Texts.All, text =>
        {
            Assert.Equal(Tongues.All.Count, text.Value.Length);
            Assert.All(text.Value, words => Assert.False(string.IsNullOrWhiteSpace(words)));
            var gaps = Regex.Matches(text.Value[0], @"\{\d\}").Select(m => m.Value).Order(StringComparer.Ordinal).ToList();
            Assert.All(text.Value, words => Assert.Equal(gaps, Regex.Matches(words, @"\{\d\}").Select(m => m.Value).Order(StringComparer.Ordinal)));
        });
    }

    [Fact]
    public void Every_reason_that_the_rules_give_as_a_key_has_its_text()
    {
        // The pages show these by key: one that is missing would be shown as the key itself
        string?[] keys =
        [
            .. Enum.GetValues<Costly>().SelectMany(c => new[] { DailyLimit.WhyNotCounted(c), DailyLimit.WhyNot(c, int.MaxValue) }),
            FamilyQuestion.WhyNot("", "What was it like?"), FamilyQuestion.WhyNot("Maya", "Hi"), FamilyQuestion.WhyNot("Maya", "See www.example.com now"),
            new Telling(1).End().Say, Missed(heard: false).End().Say, Missed(heard: true).End().Say,
        ];

        Assert.All(keys, key => Assert.Contains(key!, Texts.All.Keys));
    }

    private static Telling Missed(bool heard)
    {
        var telling = new Telling(1);
        telling.Missed();

        if (heard)
        {
            telling.Heard("We lived in Whitby.", [Chapter.Childhood], "said1");
        }

        return telling;
    }

    [Fact]
    public void The_interviewers_own_questions_are_there_in_every_language_and_no_two_are_alike()
    {
        foreach (var tongue in Tongues.All)
        {
            var all = Chapters.All.Select(c => Ready.Opener(c, tongue)).Concat(Chapters.All.Where(c => c != Chapter.Other).Select(c => Ready.More(c, tongue))).Concat(Ready.FollowUps(tongue)).ToList();

            Assert.Equal(12, Ready.FollowUps(tongue).Count);
            Assert.All(all, question => Assert.True(Words.Count(question) >= 2));

            // The interview tells questions apart by their words, so two alike would count as asked when one was
            Assert.Equal(all.Count, all.Select(Asking.Same).Distinct(StringComparer.Ordinal).Count());
            Assert.False(string.IsNullOrWhiteSpace(Ready.Welcome(tongue)));
            Assert.False(string.IsNullOrWhiteSpace(Ready.Goodbye(tongue)));
            Assert.All(Chapters.All, c => Assert.False(string.IsNullOrWhiteSpace(Chapters.Title(c, tongue))));
        }
    }

    [Fact]
    public void An_interview_in_another_language_asks_in_that_language()
    {
        var interview = new Interview(Tongue.Finnish);

        var first = interview.Begin(null, new Dictionary<Chapter, int>());
        var next = interview.Answered(Chapter.Childhood, null, null, new Dictionary<Chapter, int>());
        var family = interview.Answered(Chapter.Childhood, new FamilyQuestion("q", "Maya", "Millainen ukki oli?"), null, new Dictionary<Chapter, int>());

        Assert.Equal(Ready.Opener(Chapter.Childhood, Tongue.Finnish), first.Text);
        Assert.Contains(next.Text, Ready.FollowUps(Tongue.Finnish));
        Assert.Equal("Maya kysyy: Millainen ukki oli?", family.Text);
    }

    [Theory]
    [InlineData("fi", Tongue.Finnish)]
    [InlineData("fi-FI", Tongue.Finnish)]
    [InlineData("SV-se", Tongue.Swedish)]
    [InlineData("de", Tongue.German)]
    [InlineData("es-MX", Tongue.Spanish)]
    [InlineData("en-GB", Tongue.English)]
    [InlineData("ja-JP", Tongue.English)]
    [InlineData("", Tongue.English)]
    [InlineData(null, Tongue.English)]
    public void A_stored_code_or_a_browsers_language_gives_the_book_its_language(string? code, Tongue tongue)
    {
        Assert.Equal(tongue, Tongues.Parse(code));
    }

    [Fact]
    public void A_day_is_written_as_each_language_writes_it()
    {
        var day = new DateOnly(2026, 11, 2);

        Assert.Equal("2 November 2026", Tongues.Date(day, Tongue.English));
        Assert.Equal("2. marraskuuta 2026", Tongues.Date(day, Tongue.Finnish));
        Assert.Equal("2 november 2026", Tongues.Date(day, Tongue.Swedish));
        Assert.Equal("2. November 2026", Tongues.Date(day, Tongue.German));
        Assert.Equal("2 de noviembre de 2026", Tongues.Date(day, Tongue.Spanish));
        Assert.Equal("2. marraskuuta", Tongues.Date(day, Tongue.Finnish, withYear: false));
    }

    [Fact]
    public void A_sound_of_thinking_in_one_language_is_a_word_in_another()
    {
        const string german = "Er ging um das Haus, äh, und kam nicht wieder.";

        var kept = Faithful.Plainly(german, Chapter.Other, 2026, Tongue.German);

        // In German "er" and "um" are words, and only "äh" is a sound
        Assert.Equal("Er ging um das Haus und kam nicht wieder.", Assert.Single(kept).Text);
        Assert.Equal("Went home.", Assert.Single(Faithful.Plainly("Er, um, went home.", Chapter.Other, 2026, Tongue.English)).Text);
    }

    [Fact]
    public void A_year_said_in_words_is_only_read_in_english()
    {
        Assert.Equal(1955, Years.In("Olin seitsemän, eli se oli vuonna 1955", 2026, Tongue.Finnish));
        Assert.Null(Years.In("in nineteen fifty five", 2026, Tongue.Finnish));
        Assert.Equal(1955, Years.In("in nineteen fifty five", 2026, Tongue.English));
    }

    [Fact]
    public void The_rule_of_the_book_is_the_same_in_every_language()
    {
        const string spoken = "Öö, mummoni Helmi piti mehiläisiä saunan takana. Hän, hän puhui niille joka aamu.";

        var held = Faithful.Hold(spoken, [new Draft("Mummoni Helmi piti mehiläisiä saunan takana."), new Draft("Hän puhui niille joka aamu.")], Chapter.Family, 2026, Tongue.Finnish);

        Assert.NotNull(held);
        Assert.Equal(new Span(1, 6), held[0].Span);
        Assert.Null(Faithful.Hold(spoken, [new Draft("Mummoni Helmi hoiti mehiläisiä saunan takana.")], Chapter.Family, 2026, Tongue.Finnish));
        Assert.Null(Faithful.Hold(spoken, [new Draft("Mummoni Helmi piti mehiläisiä saunan takana."), new Draft("Hän puhui heille joka aamu.")], Chapter.Family, 2026, Tongue.Finnish));
    }
}

public class AskingAbroadTests
{
    private static readonly HashSet<string> None = [];
    private static readonly HashSet<string> Finnish = [.. Words.Of("Mummoni Helmi piti mehiläisiä saunan takana vuonna 1955 ja Pekka kantoi savutinta")];

    [Theory]
    [InlineData("Miltä Helmin mehiläiset kuulostivat?")]
    [InlineData("Mitä Pekan savuttimesta nousi?")]
    [InlineData("Mitä vuonna 1955 tapahtui?")]
    public void A_question_may_use_a_name_in_another_form_and_a_figure_from_the_answer(string question)
    {
        Assert.Null(Asking.WhyNot(question, Finnish, None, Tongue.Finnish));
    }

    [Theory]
    [InlineData("Millainen Veikko oli?")]
    [InlineData("Mitä vuonna 1956 tapahtui?")]
    [InlineData("Miltä se tuntui? Ja keitä siellä oli?")]
    [InlineData("Helmi oli varmasti ahkera.")]
    [InlineData("Mitä?")]
    public void A_question_with_a_name_or_a_figure_that_was_not_given_or_that_is_not_one_question_is_refused_in_any_language(string question)
    {
        Assert.NotNull(Asking.WhyNot(question, Finnish, None, Tongue.Finnish));
    }

    [Fact]
    public void Spanish_opens_a_question_with_its_own_mark_and_german_writes_its_polite_you_with_a_capital()
    {
        HashSet<string> spanish = [.. Words.Of("La casa de mi abuela estaba en Sevilla")];
        HashSet<string> german = [.. Words.Of("Die Küche meiner Großmutter roch nach Brot")];

        Assert.Null(Asking.WhyNot("¿Cómo era la casa de Sevilla?", spanish, None, Tongue.Spanish));
        Assert.NotNull(Asking.WhyNot("¿Cómo era la casa? ¿Quién vivía allí?", spanish, None, Tongue.Spanish));
        Assert.NotNull(Asking.WhyNot("¿Cómo era la casa de Granada?", spanish, None, Tongue.Spanish));
        Assert.Null(Asking.WhyNot("Was haben Sie in der Küche gehört?", german, None, Tongue.German));

        // A German noun has a capital like a name, so it too has to come from the answer
        Assert.NotNull(Asking.WhyNot("Was haben Sie im Garten gehört?", german, None, Tongue.German));
    }

    [Theory]
    [InlineData("helmin", "helmi", true)]
    [InlineData("pekan", "pekka", true)]
    [InlineData("tomin", "tom", true)]
    [InlineData("veikko", "pekka", false)]
    [InlineData("helsingissä", "helmi", false)]
    [InlineData("an", "anna", false)]
    public void A_name_in_a_question_is_matched_to_the_answer_by_how_it_begins(string asked, string said, bool isForm)
    {
        Assert.Equal(isForm, Asking.IsFormOf(asked, said));
    }

    [Fact]
    public void The_english_rule_about_the_tellers_own_words_is_not_applied_to_another_language()
    {
        // "kuulostivat" is in neither the answer nor any list: outside English that is left to the second reading
        Assert.Null(Asking.WhyNot("Miltä mehiläiset kuulostivat?", Finnish, None, Tongue.Finnish));
        Assert.NotNull(Asking.WhyNot("What did the bees sound like?", Words.Of("my grandmother kept hives").ToHashSet(), None, Tongue.English));
    }
}
