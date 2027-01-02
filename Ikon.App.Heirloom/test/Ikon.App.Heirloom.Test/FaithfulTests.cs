public class FaithfulTests
{
    private const int Now = 2026;

    [Fact]
    public void A_sentence_is_traced_to_the_shortest_stretch_of_what_was_said()
    {
        var spoken = Words.Of("the the dog, um, the dog barked at the gate");

        var span = Faithful.Trace(spoken, Words.Of("The dog barked."), 0);

        // Not from the first "the": the stretch begins at the "the" next to "dog barked"
        Assert.Equal(new Span(4, 6), span);
    }

    [Fact]
    public void A_sentence_with_a_word_that_was_not_said_has_no_trace()
    {
        var spoken = Words.Of("we went to the sea");

        Assert.Null(Faithful.Trace(spoken, Words.Of("We happily went to the sea."), 0));
        Assert.Null(Faithful.Trace(spoken, Words.Of("To the sea we went."), 0));
    }

    [Fact]
    public void A_sentence_may_not_use_words_from_before_the_sentence_that_precedes_it()
    {
        const string spoken = "My father was a miner. My mother was a nurse.";

        var held = Faithful.Hold(spoken, [new Draft("My mother was a nurse."), new Draft("My father was a miner.")], Chapter.Family, Now);

        Assert.Null(held);
    }

    [Fact]
    public void A_tidying_that_adds_a_word_is_not_used_at_all()
    {
        const string spoken = "Um, we had a dog. He was called Rex.";

        Assert.NotNull(Faithful.Hold(spoken, [new Draft("We had a dog."), new Draft("He was called Rex.")], Chapter.Childhood, Now));
        Assert.Null(Faithful.Hold(spoken, [new Draft("We had a lovely dog."), new Draft("He was called Rex.")], Chapter.Childhood, Now));
    }

    [Fact]
    public void A_tidying_that_leaves_out_too_much_of_the_story_is_not_used()
    {
        const string spoken = "We had a dog called Rex and he followed my father down the pit road every single morning.";

        Assert.Null(Faithful.Hold(spoken, [new Draft("We had a dog called Rex.")], Chapter.Childhood, Now));
    }

    [Theory]
    [InlineData(Tongue.English, "I did not love him when we married.", "I did love him when we married.", "I did not love him when we married.")]
    [InlineData(Tongue.English, "We never went back to that house.", "We went back to that house.", "We never went back to that house.")]
    [InlineData(Tongue.English, "There was no money in the house.", "There was money in the house.", "There was no money in the house.")]
    [InlineData(Tongue.English, "He didn't come home that night.", "He come home that night.", "He didn't come home that night.")]
    [InlineData(Tongue.Finnish, "Minä en rakastanut häntä silloin.", "Minä rakastanut häntä silloin.", "Minä en rakastanut häntä silloin.")]
    [InlineData(Tongue.Finnish, "Me emme koskaan palanneet sinne.", "Me koskaan palanneet sinne.", "Me emme koskaan palanneet sinne.")]
    [InlineData(Tongue.Finnish, "He sanoivat etteivät he tule takaisin.", "He sanoivat he tule takaisin.", "He sanoivat etteivät he tule takaisin.")]
    [InlineData(Tongue.Swedish, "Jag älskade inte honom då.", "Jag älskade honom då.", "Jag älskade inte honom då.")]
    [InlineData(Tongue.Swedish, "Vi kom aldrig tillbaka dit.", "Vi kom tillbaka dit.", "Vi kom aldrig tillbaka dit.")]
    [InlineData(Tongue.German, "Ich habe ihn damals nicht geliebt.", "Ich habe ihn damals geliebt.", "Ich habe ihn damals nicht geliebt.")]
    [InlineData(Tongue.German, "Wir hatten kein Geld im Haus.", "Wir hatten Geld im Haus.", "Wir hatten kein Geld im Haus.")]
    [InlineData(Tongue.German, "Damals liebte ich ihn nicht.", "Damals liebte ich ihn.", "Damals liebte ich ihn nicht.")]
    [InlineData(Tongue.Swedish, "Då älskade jag honom inte.", "Då älskade jag honom.", "Då älskade jag honom inte.")]
    [InlineData(Tongue.Spanish, "Yo no lo quería entonces.", "Yo lo quería entonces.", "Yo no lo quería entonces.")]
    [InlineData(Tongue.Spanish, "Nunca volvimos a esa casa.", "Volvimos a esa casa.", "Nunca volvimos a esa casa.")]
    public void A_tidying_that_leaves_out_a_not_is_not_used_because_the_sentence_would_say_the_opposite(Tongue tongue, string spoken, string opposite, string faithful)
    {
        Assert.Null(Faithful.Hold(spoken, [new Draft(opposite)], Chapter.Love, Now, tongue));
        Assert.NotNull(Faithful.Hold(spoken, [new Draft(faithful)], Chapter.Love, Now, tongue));
    }

    [Fact]
    public void A_not_that_was_said_twice_in_starting_again_may_be_kept_once_and_one_that_was_meant_twice_may_not()
    {
        Assert.NotNull(Faithful.Hold("I did not, um, not love him then.", [new Draft("I did not love him then.")], Chapter.Love, Now));
        Assert.NotNull(Faithful.Hold("We had no, no car then.", [new Draft("We had no car then.")], Chapter.Work, Now));
        Assert.Null(Faithful.Hold("I did not go and he did not come.", [new Draft("I did not go and he did come.")], Chapter.Love, Now));

        // A whole clause may still be left out, as long as enough of the story stays
        Assert.NotNull(Faithful.Hold("No, I mean, we lived in Whitby by the harbour for many years.", [new Draft("We lived in Whitby by the harbour for many years.")], Chapter.Childhood, Now));
    }

    [Theory]
    [InlineData(Tongue.Finnish, "Synnyin 12. toukokuuta 1950. Sitten muutimme Turkuun.", "Synnyin 12. toukokuuta 1950.", "Sitten muutimme Turkuun.")]
    [InlineData(Tongue.Finnish, "Se oli 3.5.1950 tai 4. 5. 1950. Niin se oli.", "Se oli 3.5.1950 tai 4. 5. 1950.", "Niin se oli.")]
    [InlineData(Tongue.German, "Ich bin am 3. Mai 1950 geboren. Dann zogen wir um.", "Ich bin am 3. Mai 1950 geboren.", "Dann zogen wir um.")]
    [InlineData(Tongue.German, "Im 2. Weltkrieg war ich ein Kind. Dr. Müller wohnte nebenan.", "Im 2. Weltkrieg war ich ein Kind.", "Dr. Müller wohnte nebenan.")]
    [InlineData(Tongue.Swedish, "Jag föddes den 3. maj 1950. Sedan flyttade vi.", "Jag föddes den 3. maj 1950.", "Sedan flyttade vi.")]
    [InlineData(Tongue.Spanish, "El Sr. García vino el 3. de mayo. Se quedó un año.", "El Sr. García vino el 3. de mayo.", "Se quedó un año.")]
    [InlineData(Tongue.English, "Mr. Smith and Mrs. Hale came. They stayed a year.", "Mr. Smith and Mrs. Hale came.", "They stayed a year.")]
    [InlineData(Tongue.English, "I was 12. Then we moved.", "I was 12.", "Then we moved.")]
    public void The_plain_tidying_does_not_cut_a_date_or_a_title_in_two(Tongue tongue, string spoken, string first, string second)
    {
        var plain = Faithful.Plainly(spoken, Chapter.Other, Now, tongue);

        Assert.Equal([first, second], plain.Select(t => t.Text));
    }

    [Fact]
    public void A_date_that_the_plain_tidying_keeps_whole_keeps_its_year()
    {
        Assert.Equal(1950, Assert.Single(Faithful.Plainly("Synnyin 12. toukokuuta 1950", Chapter.Other, Now, Tongue.Finnish)).Year);
        Assert.Equal(1950, Assert.Single(Faithful.Plainly("Ich bin am 3. Mai 1950 geboren", Chapter.Other, Now, Tongue.German)).Year);
    }

    [Fact]
    public void Sounds_of_thinking_do_not_count_as_left_out()
    {
        const string spoken = "Um, er, um, uh, we, um, had a dog, er, um, uh.";

        Assert.NotNull(Faithful.Hold(spoken, [new Draft("We had a dog.")], Chapter.Childhood, Now));
    }

    [Fact]
    public void A_sentence_gets_its_chapter_year_place_and_at_most_one_quote_from_the_rules()
    {
        const string spoken = "In 1952 we moved to Leeds and I hated every street of it. My mother cried on the doorstep for a week.";

        var held = Faithful.Hold(spoken,
        [
            new Draft("In 1952 we moved to Leeds and I hated every street of it.", "moving", "Leeds", true),
            new Draft("My mother cried on the doorstep for a week.", "no such chapter", "Paris", true),
        ], Chapter.Family, Now)!;

        Assert.Equal(Chapter.Moving, held[0].Chapter);
        Assert.Equal(1952, held[0].Year);
        Assert.Equal("Leeds", held[0].Place);
        Assert.True(held[0].IsQuote);

        // A chapter that does not exist becomes the one in hand, a place the sentence does not name is dropped, and a second quote is none
        Assert.Equal(Chapter.Family, held[1].Chapter);
        Assert.Null(held[1].Place);
        Assert.False(held[1].IsQuote);
    }

    [Theory]
    [InlineData("leeds", "We moved to leeds.")]
    [InlineData("Lee", "We moved to Leeds.")]
    [InlineData("Leeds 4", "We moved to Leeds 4.")]
    [InlineData("The Big Old House On The Hill", "The Big Old House On The Hill was ours.")]
    public void A_place_must_be_named_whole_and_with_a_capital_in_the_sentence(string place, string sentence)
    {
        Assert.Null(Places.Hold(place, sentence));
    }

    [Fact]
    public void The_apps_own_tidying_keeps_the_rule_for_any_text()
    {
        string[] vocabulary = ["um", "we", "had", "a", "dog", "er", "in", "1952", "the", "sea.", "Rex,", "was", "uh", "old!", "my", "mother's", "house?", "and", "fifty-two", "3.5", "then."];
        var random = new Random(41);

        for (var round = 0; round < 300; round++)
        {
            var spoken = string.Join(' ', Enumerable.Range(0, random.Next(1, 120)).Select(_ => vocabulary[random.Next(vocabulary.Length)]));
            var said = Words.Of(spoken);

            var plain = Faithful.Plainly(spoken, Chapter.Other, Now);

            var from = 0;

            foreach (var sentence in plain)
            {
                var words = Words.Of(sentence.Text);
                Assert.DoesNotContain(words, Words.Fillers().Contains);
                Assert.True(words.Count <= Faithful.LongestSentence);
                var span = Faithful.Trace(said, words, from);
                Assert.NotNull(span);
                Assert.Equal(sentence.Span, span);
                from = span.Value.Last + 1;
            }

            // Nothing but the sounds of thinking is left out
            Assert.Equal(said.Count(w => !Words.Fillers().Contains(w)), plain.Sum(s => Words.Count(s.Text)));
        }
    }

    [Fact]
    public void Every_sentence_of_the_sample_book_is_traced_to_what_its_teller_said()
    {
        Assert.NotEmpty(Sample.Sentences);
        Assert.True(Sample.IsAsWritten);

        foreach (var sentence in Sample.Sentences)
        {
            var source = Sample.Trace(sentence.Id);
            Assert.NotNull(source);
            Assert.NotNull(Faithful.Trace(Words.Of(source.Used), Words.Of(sentence.Text), 0));
        }

        Assert.True(Sample.Book.Chapters.Count >= 6);
        Assert.True(Sample.Book.Timeline.Count >= 5);
    }
}

public class YearsTests
{
    [Theory]
    [InlineData("I was born in 1941", 1941)]
    [InlineData("in nineteen forty one we left", 1941)]
    [InlineData("since nineteen oh five", 1905)]
    [InlineData("around nineteen hundred", 1900)]
    [InlineData("in two thousand and three", 2003)]
    [InlineData("in two thousand", 2000)]
    [InlineData("by twenty ten", 2010)]
    [InlineData("in twenty twenty one", 2021)]
    [InlineData("in eighteen ninety", 1890)]
    public void A_year_is_read_as_figures_or_as_it_is_said(string sentence, int year)
    {
        Assert.Equal(year, Years.In(sentence, 2026));
    }

    [Theory]
    [InlineData("I was nineteen, twenty maybe")]
    [InlineData("we had twenty five hens")]
    [InlineData("it cost 1200 pounds")]
    [InlineData("in 2090 perhaps")]
    [InlineData("house number 1849")]
    [InlineData("there were nineteen of us in twenty rooms")]
    public void A_number_that_is_no_year_of_the_story_is_not_read_as_one(string sentence)
    {
        Assert.Null(Years.In(sentence, 2026));
    }

    [Theory]
    [InlineData(Tongue.English, "The house cost about two thousand pounds")]
    [InlineData(Tongue.English, "We paid 2000 dollars for it")]
    [InlineData(Tongue.English, "It cost £1950 in those days")]
    [InlineData(Tongue.English, "From nineteen hundred men only ten came back")]
    [InlineData(Tongue.English, "About 2000 people lived there")]
    [InlineData(Tongue.Finnish, "Talo maksoi 2000 markkaa")]
    [InlineData(Tongue.Finnish, "Kylässä asui 1900 ihmistä")]
    [InlineData(Tongue.Swedish, "Huset kostade 2000 kronor")]
    [InlineData(Tongue.Swedish, "Det bodde 1900 personer där")]
    [InlineData(Tongue.German, "Das Haus kostete 2000 Mark")]
    [InlineData(Tongue.German, "Es waren 1900 Menschen im Dorf")]
    [InlineData(Tongue.German, "Es kostete 2000 €")]
    [InlineData(Tongue.Spanish, "La casa costó 2000 pesetas")]
    [InlineData(Tongue.Spanish, "Había 1900 personas en el pueblo")]
    public void An_amount_of_money_or_of_things_is_no_year(Tongue tongue, string sentence)
    {
        Assert.Null(Years.In(sentence, 2026, tongue));
    }

    [Theory]
    [InlineData(Tongue.Finnish, "Muutimme Turkuun 1950-luvulla")]
    [InlineData(Tongue.Finnish, "Se oli 1950-luvun alussa")]
    [InlineData(Tongue.Finnish, "Muutimme Turkuun 50-luvulla")]
    [InlineData(Tongue.Swedish, "Vi flyttade till Åbo på 1950-talet")]
    [InlineData(Tongue.Swedish, "Det var i början av 1950-talets Sverige")]
    [InlineData(Tongue.Swedish, "Vi flyttade till Åbo på 50-talet")]
    [InlineData(Tongue.Spanish, "Nos mudamos en los años 1950")]
    [InlineData(Tongue.German, "Wir zogen in den 1950er Jahren um")]
    [InlineData(Tongue.English, "We moved in the 1950s")]
    public void A_decade_is_no_exact_year(Tongue tongue, string sentence)
    {
        Assert.Null(Years.In(sentence, 2026, tongue));
    }

    [Theory]
    [InlineData(Tongue.Finnish, "Muutimme Turkuun vuonna 1950")]
    [InlineData(Tongue.Finnish, "Synnyin 12. toukokuuta 1950")]
    [InlineData(Tongue.Swedish, "Vi flyttade 1950 till Åbo")]
    [InlineData(Tongue.Swedish, "Det var 1950 talade vi om det")]
    [InlineData(Tongue.German, "Wir zogen 1950 nach Hamburg")]
    [InlineData(Tongue.Spanish, "Nos mudamos en el año 1950")]
    [InlineData(Tongue.English, "The house cost a lot in 1950")]
    public void A_year_beside_such_words_is_still_a_year(Tongue tongue, string sentence)
    {
        Assert.Equal(1950, Years.In(sentence, 2026, tongue));
    }
}
