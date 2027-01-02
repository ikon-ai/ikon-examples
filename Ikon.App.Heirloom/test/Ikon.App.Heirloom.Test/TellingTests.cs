public class TellingTests
{
    [Fact]
    public void A_long_telling_whose_last_piece_is_silence_is_followed_by_the_next_question_and_says_nothing()
    {
        var telling = new Telling(question: 3);
        telling.Heard("We lived in Whitby.", [Chapter.Childhood, Chapter.Childhood], "said1");
        telling.Heard("My father was at sea.", [Chapter.Family], "said2");

        // The last piece held no words: nothing more is told to the telling
        var ending = telling.End();

        Assert.Null(ending.Say);
        Assert.True(ending.AsksNext);
        Assert.Equal(Chapter.Childhood, ending.About);
        Assert.Equal("We lived in Whitby. My father was at sea.", ending.Words);
        Assert.Equal("said2", ending.Last);
        Assert.Equal(3, telling.Question);
    }

    [Fact]
    public void A_piece_that_the_recognizer_failed_on_is_said_once_and_what_was_heard_is_kept()
    {
        var telling = new Telling(1);
        telling.Heard("We lived in Whitby.", [Chapter.Childhood], "said1");
        telling.Missed();
        telling.Missed();

        var ending = telling.End();

        Assert.Equal("m.part.missed", ending.Say);
        Assert.True(ending.AsksNext);
        Assert.Equal("said1", ending.Last);
    }

    [Fact]
    public void A_telling_of_which_nothing_was_heard_says_so_and_brings_no_question()
    {
        var silent = new Telling(1).End();
        var failed = new Telling(1);
        failed.Missed();

        Assert.Equal("m.no.words", silent.Say);
        Assert.False(silent.AsksNext);
        Assert.Equal("m.not.caught", failed.End().Say);
        Assert.False(failed.End().AsksNext);
    }

    [Fact]
    public void A_page_is_told_one_thing_about_a_telling_and_not_that_nothing_was_heard_as_well()
    {
        var telling = new Telling(1);

        // The day's allowance is used up: the first piece says so, the next ones do not, and the end adds nothing
        Assert.True(telling.Tells());
        Assert.False(telling.Tells());
        Assert.Null(telling.End().Say);
    }

    [Fact]
    public void A_telling_that_was_not_kept_brings_no_question()
    {
        var telling = new Telling(1);
        telling.Heard("We lived in Whitby.", [Chapter.Childhood], "said1");
        telling.Dropped();

        var ending = telling.End();

        Assert.False(ending.AsksNext);
        Assert.Null(ending.Say);
    }

    [Fact]
    public void The_follow_up_to_a_very_long_telling_is_written_from_its_end()
    {
        var telling = new Telling(1);
        telling.Heard(new string('a', Telling.LongestForAsking), [Chapter.Work], "said1");
        telling.Heard("and then we came home", [Chapter.Work], "said2");

        Assert.Equal(Telling.LongestForAsking, telling.Words.Length);
        Assert.EndsWith("and then we came home", telling.Words, StringComparison.Ordinal);
    }
}
