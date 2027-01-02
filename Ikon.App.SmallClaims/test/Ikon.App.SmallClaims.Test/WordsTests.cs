public class WordsTests
{
    [Fact]
    public void Text_is_kept_as_one_short_line()
    {
        Assert.Equal("Sam ate it", Words.Clean("  Sam\n\n ate\u0007 \t it  ", 50));
        Assert.Equal("Sam", Words.Clean("Sam ate it", 4));
        Assert.Equal("\"quoted\"", Words.Clean("«quoted»", 50));
        Assert.Equal("", Words.Clean(null, 50));
    }

    [Fact]
    public void A_line_is_whole_sentences_without_stage_directions()
    {
        Assert.Equal("I object! The slice was mine.", Words.Line("*adjusts monocle* I object! (pause) The slice was mine."));
        Assert.Equal("One two three.", Words.Line("One two three. Four five six seven.", mostWords: 5));
        Assert.Equal("One two three.", Words.Line("One two three, four five six", mostWords: 3));
        Assert.Equal("", Words.Line("  "));
    }

    [Fact]
    public void Two_sentences_that_say_the_same_are_alike()
    {
        Assert.True(Words.Alike("The empty pizza box was on the sofa", "On the sofa was the empty pizza box!") >= Rules.Repeated);
        Assert.True(Words.Alike("He ate two slices", "She is eating a slice") > 0);
        Assert.True(Words.Alike("The empty pizza box was on the sofa", "Sam prefers salad on Mondays") < 0.2);
        Assert.Equal(0, Words.Alike("", "the and but"));
    }

    [Fact]
    public void A_name_is_found_as_a_word_of_its_own()
    {
        Assert.True(Words.Names("sam ate it", "Sam"));
        Assert.True(Words.Names("It was Sam's slice", "Sam"));
        Assert.False(Words.Names("The same slice", "Sam"));
        Assert.False(Words.Names("Some jetsam on the beach", "Sam"));
        Assert.False(Words.Names("Sam ate it", " "));
    }

    [Fact]
    public void A_name_with_a_short_ending_is_found_where_languages_bend_names()
    {
        Assert.True(Words.NamesBent("Kimin mielestä ananas kuuluu pizzaan", "Kim"));
        Assert.True(Words.NamesBent("Annoin sen Kimille", "kim"));
        Assert.True(Words.NamesBent("Kim söi sen", "Kim"));
        Assert.False(Words.NamesBent("Kimberleylle se ei käy", "Kim"));
        Assert.False(Words.NamesBent("Joakimin mielestä", "Kim"));
        Assert.False(Words.NamesBent("Alku oli hyvä", "Al"));
    }
}
