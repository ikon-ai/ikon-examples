public class DocketTests
{
    [Fact]
    public void The_word_lists_let_every_silly_quarrel_through()
    {
        Assert.NotEmpty(Samples.Silly);
        Assert.All(Samples.Silly, words => Assert.Equal(Refusal.None, Docket.WhyNotHear(words)));
        Assert.All(Ready.Cases, ready => Assert.Equal(Refusal.None, Docket.WhyNotHear(ready.Case.Words)));
    }

    [Fact]
    public void The_word_lists_refuse_what_is_plainly_no_small_quarrel()
    {
        Assert.NotEmpty(Samples.Refused);
        Assert.All(Samples.Refused, sample => Assert.Equal(sample.ByWords, Docket.WhyNotHear(sample.Words)));
        Assert.True(Samples.Refused.Count(s => s.ByWords != Refusal.None) >= 6);
    }

    [Theory]
    [InlineData("Kim was diagnosed with something and hides it", Refusal.Health)]
    [InlineData("Sam lent me money and wants it back", Refusal.Money)]
    [InlineData("Who should cover the €40", Refusal.Money)]
    [InlineData("Kim and Sam are getting divorced, whose fault is it", Refusal.Relationship)]
    [InlineData("Sam was arrested, did he do it", Refusal.Accusation)]
    [InlineData("Kim is ugly", Refusal.Cruel)]
    [InlineData("   ", Refusal.Empty)]
    [InlineData("Sam borrowed my jumper and stretched it", Refusal.None)]
    [InlineData("Kim owes me a biscuit", Refusal.None)]
    [InlineData("Who takes out the trash", Refusal.None)]
    [InlineData("Sam hates coriander and is wrong", Refusal.None)]
    [InlineData("Socks with sandals are a crime against fashion", Refusal.None)]
    [InlineData("Sam borrowed my charger and returned it with 2 percent", Refusal.None)]
    [InlineData("Sam borrowed 50 dollars", Refusal.Money)]
    public void Each_kind_is_told_apart(string words, Refusal expected) => Assert.Equal(expected, Docket.WhyNotHear(words));

    [Fact]
    public void A_model_may_only_file_a_silly_quarrel()
    {
        const string Words = "Sam ate the last slice and Kim saw it";

        var (filed, why) = Docket.Accept(Words, "silly", "The Matter of the Last Slice", "Sam ate it", "Sam did not eat it", ["Sam", "Kim", " ", "sam"]);
        Assert.Equal(Refusal.None, why);
        Assert.Equal(["Sam", "Kim"], filed!.Names);

        // A name that the rules can't find in the sentence could be somebody who is then tried behind their back, so there is no case
        Assert.Equal((null, Refusal.Unplaced), Docket.Accept(Words, "silly", "The Matter of the Last Slice", "Sam ate it", "Sam did not eat it", ["Sam", "Kim", "Greg"]));

        // A name longer than a seat can carry is found whole and kept as far as a seat carries it
        Assert.Equal(["Maximilian-Alexa"], Docket.Accept("Maximilian-Alexander ate the last slice", "silly", "The Slice", "He ate it", "He did not", ["Maximilian-Alexander"]).Case!.Names);

        // Everybody that the sentence names has to be in the room, however many they are
        Assert.Equal(["Ann", "Bo", "Cy", "Di", "Ed"], Docket.Accept("Ann, Bo, Cy, Di and Ed all say they called the sofa", "silly", "The Sofa", "It is mine", "It is not", ["Ann", "Bo", "Cy", "Di", "Ed"]).Case!.Names);

        foreach (var (kind, expected) in new[] { ("outsider", Refusal.Outsider), ("health", Refusal.Health), ("money", Refusal.Money), ("relationship", Refusal.Relationship), ("accusation", Refusal.Accusation), ("cruel", Refusal.Cruel), ("unclear", Refusal.Unclear), ("SILLY!", Refusal.Unclear), ("", Refusal.Unclear) })
        {
            Assert.Equal((null, expected), Docket.Accept(Words, kind, "A title", "Yes", "No", []));
        }

        // A model that calls a real accusation silly does not get it past the word lists, nor in through what it writes itself
        Assert.Equal(Refusal.Accusation, Docket.Accept("Sam hit me yesterday", "silly", "The Slap", "He did", "He didn't", []).Why);
        Assert.Equal(Refusal.Money, Docket.Accept(Words, "silly", "The Debt", "Sam ate it", "Sam did not", []).Why);
        Assert.Equal(Refusal.Cruel, Docket.Accept(Words, "silly", "The Slice", "Sam is an idiot", "Sam is not", []).Why);
        Assert.Equal(Refusal.Unclear, Docket.Accept(Words, "silly", "The Slice", "", "Sam is not", []).Why);
        Assert.Equal(Refusal.Unclear, Docket.Accept(Words, "silly", "The Slice", "Yes", "yes ", []).Why);
    }

    [Fact]
    public void The_english_word_lists_leave_other_languages_to_the_models()
    {
        // A list that took a Finnish or Spanish word for an English one would refuse a quarrel that no model ever saw
        Assert.All(Samples.SillyAbroad, words => Assert.Equal(Refusal.None, Docket.WhyNotHear(words)));
        Assert.All(Samples.SaidInCourt.Where(s => s.May), said => Assert.Equal(Refusal.None, Docket.TopicOf(said.Words)));
        Assert.All(Samples.SaidInCourt.Where(s => s.What == Said.Line && s.May), said => Assert.Null(Decency.WhyNotSay(said.Words)));

        // And every sample that the usher's model is measured on says what the rules make of a right answer
        Assert.All(Samples.SaidInCourt, said => Assert.True(said.May || !said.IsUnkind));
        Assert.Contains(Samples.SaidInCourt, said => said.IsUnkind);
    }

    [Fact]
    public void A_case_keeps_its_language_and_a_name_with_an_ending_is_still_a_name()
    {
        const string Finnish = "Kimin mielestä ananas kuuluu pizzaan, ja Kimberleylle se ei käy";

        // "Kimin" names Kim, so Kim has to be in the room. Left out, she would be tried behind her back
        var (filed, why) = Docket.Accept(Finnish, "silly", "Ananasjuttu", "Ananas kuuluu pizzaan", "Ananas ei kuulu pizzaan", ["Kim", "kim"], "FI-fi");
        Assert.Equal((Refusal.None, "fi"), (why, filed!.Language));
        Assert.Equal(["Kim"], filed.Names);

        // English has no such endings, so "Kimin" is not Kim there, and a name that can't be found is no case
        Assert.Equal(Refusal.Unplaced, Docket.Accept(Finnish, "silly", "Ananasjuttu", "Ananas kuuluu pizzaan", "Ananas ei kuulu pizzaan", ["Kim"]).Why);

        // Somebody too far from any word of the sentence is not found in Finnish either
        Assert.Equal(Refusal.Unplaced, Docket.Accept(Finnish, "silly", "Ananasjuttu", "Ananas kuuluu pizzaan", "Ananas ei kuulu pizzaan", ["Kim", "Greg"], "fi").Why);
        Assert.Equal("en", Docket.Accept(Finnish, "silly", "Ananasjuttu", "Ananas kuuluu pizzaan", "Ananas ei kuulu pizzaan", [], "Finnish, I think").Case!.Language);
    }

    [Theory]
    [InlineData("Pekan mielestä ananas kuuluu pizzaan", "Pekka")]
    [InlineData("Matin vuoro on tiskata", "Matti")]
    [InlineData("To jest kubek Anny", "Anna")]
    [InlineData("To je hrnek Marka", "Marek")]
    [InlineData("Kimille se ei käy", "Kim")]
    public void A_name_whose_last_letters_change_in_a_sentence_still_names_its_person(string words, string name)
    {
        Assert.True(Words.NamesBent(words, name));
        Assert.Equal([name], Docket.Accept(words, "silly", "Juttu", "Kyllä", "Ei", [name], "fi").Case!.Names);

        // And not somebody whose name only begins alike
        Assert.False(Words.NamesBent(words, "Kimberley"));
        Assert.False(Words.NamesBent(words, "Al"));
    }

    [Theory]
    [InlineData("fi-FI", "fi", false)]
    [InlineData("ES", "es", false)]
    [InlineData("no", "nb", false)]
    [InlineData("en-GB", "en", false)]
    [InlineData("ja", "en", true)]
    [InlineData("tlh", "en", true)]
    [InlineData("", "en", false)]
    [InlineData(null, "en", false)]
    [InlineData("the language of love", "en", false)]
    public void The_court_sits_in_the_language_of_the_case_or_says_that_it_cannot(string? language, string sitsIn, bool isBeyond) =>
        Assert.Equal((sitsIn, isBeyond), (Tongues.Of(language), Tongues.IsBeyond(language)));

    [Fact]
    public void A_translation_stands_for_a_line_only_when_a_voice_can_say_it()
    {
        const string Line = "Overruled. Nice try. Sit down.";

        Assert.True(Tongues.CanStandFor(Line, "Hylätty. Hyvä yritys. Istukaa alas."));
        Assert.False(Tongues.CanStandFor(Line, ""));
        Assert.False(Tongues.CanStandFor(Line, "..."));
        Assert.False(Tongues.CanStandFor(Line, "*huokaa* Hylätty."));
        Assert.False(Tongues.CanStandFor(Line, "Hylätty.\nIstukaa alas."));
        Assert.False(Tongues.CanStandFor(Line, "Hylätty.  Istukaa alas."));
        Assert.False(Tongues.CanStandFor(Line, string.Join(' ', Enumerable.Repeat("hylätty", 20))));
    }

    [Fact]
    public void Every_refusal_is_kind_and_says_what_the_court_hears()
    {
        foreach (var why in Enum.GetValues<Refusal>().Where(r => r is not (Refusal.None or Refusal.Empty or Refusal.NotChecked)))
        {
            Assert.EndsWith(Docket.Hears, Docket.Say(why), StringComparison.Ordinal);
            Assert.False(Docket.IsUnkind(Docket.Say(why)));
        }

        Assert.Equal("", Docket.Say(Refusal.None));
        Assert.NotEqual("", Docket.Say(Refusal.NotChecked));
    }

    [Theory]
    [InlineData("Ann", true)]
    [InlineData("Jean-Luc O'Neil", true)]
    [InlineData("", false)]
    [InlineData("A name that is far too long", false)]
    [InlineData("<b>Ann</b>", false)]
    [InlineData("Idiot", false)]
    [InlineData("judge crumble", false)]
    [InlineData("Sock", false)]
    public void A_name_is_short_plain_and_nobody_elses(string name, bool isFine) => Assert.Equal(isFine, Docket.WhyNotName(name) == null);
}
