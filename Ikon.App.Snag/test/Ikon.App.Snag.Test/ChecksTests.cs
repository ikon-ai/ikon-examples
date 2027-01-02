public class ChecksTests
{
    private static readonly Walk Kitchen = new Walk("My kitchen", new DateTime(2026, 5, 4, 9, 0, 0, DateTimeKind.Utc)).Add("Kitchen", "Loose door", "Joiner", Grade.Repair, null).Walk;

    [Fact]
    public void A_walk_that_starts_again_checks_nothing_that_was_checked()
    {
        var texts = Kitchen.Texts().ToList();
        var stored = new List<(string Key, bool IsFit)> { (Checked.Key(texts[0]), true), (Checked.Key(texts[1]), false) };

        var again = new Checked(stored);

        Assert.DoesNotContain(texts, again.IsOpen);
        Assert.True(again.Passed(texts[0]));
        Assert.False(again.Passed(texts[1]));
        Assert.True(again.Refused(texts[1]));
    }

    [Fact]
    public void A_text_that_was_changed_is_checked_again()
    {
        var results = new Checked();
        results.Set("Kitchen: Loose door. Joiner", true);

        Assert.True(results.IsOpen("Kitchen: Loose door!. Joiner"));
        Assert.False(results.Passed("Kitchen: Loose door!. Joiner"));
        Assert.False(results.Refused("Kitchen: Loose door!. Joiner"));
    }

    [Fact]
    public void What_is_stored_of_a_check_does_not_have_the_words()
    {
        var key = Checked.Key("Kitchen: Loose door. Joiner");

        Assert.Equal(64, key.Length);
        Assert.DoesNotContain("door", key, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(key, Checked.Key("Kitchen: Loose door. Joiner"));
    }

    [Fact]
    public void A_moderation_answer_without_scores_is_no_check()
    {
        Assert.Null(Checks.IsFit(isFlagged: false, kinds: 0));
        Assert.True(Checks.IsFit(isFlagged: false, kinds: 13));
        Assert.False(Checks.IsFit(isFlagged: true, kinds: 13));
    }

    [Fact]
    public void A_closeup_from_an_earlier_picture_is_kept_only_when_the_check_passed_it()
    {
        var marked = Kitchen.Snags[0] with { Mark = new Mark(100, 100, 300, 300) };

        Assert.True(Checks.KeepsOld(marked, isCut: true, isPlain: true));
        Assert.False(Checks.KeepsOld(marked, isCut: true, isPlain: false));
        Assert.False(Checks.KeepsOld(marked, isCut: true, isPlain: null));
        Assert.False(Checks.KeepsOld(marked, isCut: false, isPlain: true));
    }

    [Fact]
    public void An_earlier_picture_that_was_shown_whole_or_taken_off_is_not_cut()
    {
        var marked = Kitchen.Snags[0] with { Mark = new Mark(100, 100, 300, 300) };

        Assert.True(Checks.CutsOld(marked));
        Assert.False(Checks.CutsOld(marked with { Mark = null }));
        Assert.False(Checks.CutsOld(marked with { IsRemoved = true }));
        Assert.False(Checks.KeepsOld(marked with { Mark = null }, isCut: true, isPlain: true));
    }

    [Fact]
    public void A_check_that_did_not_run_is_tried_again_after_a_longer_wait_each_time()
    {
        var waits = Enumerable.Range(1, 12).Select(Checks.RetryAfter).ToList();

        Assert.Equal(TimeSpan.FromSeconds(15), waits[0]);
        Assert.True(waits.Zip(waits.Skip(1)).All(pair => pair.Second >= pair.First));
        Assert.Equal(TimeSpan.FromMinutes(5), waits[^1]);
        Assert.True(Checks.RetryAfter(0) > TimeSpan.Zero);
        Assert.Equal(TimeSpan.FromMinutes(5), Checks.RetryAfter(int.MaxValue));
    }

    [Theory]
    [InlineData(Unchecked.Nothing, 3, false)]
    [InlineData(Unchecked.Failed, 0, false)]
    [InlineData(Unchecked.Failed, 1, true)]
    [InlineData(Unchecked.Failed, 4, true)]
    [InlineData(Unchecked.DayUsedUp, 0, false)]
    [InlineData(Unchecked.DayUsedUp, 2, true)]
    public void The_owner_is_told_whenever_texts_could_not_be_checked(Unchecked why, int texts, bool isTold) =>
        Assert.Equal(isTold, Checks.Telling(why, texts) != null);
}
