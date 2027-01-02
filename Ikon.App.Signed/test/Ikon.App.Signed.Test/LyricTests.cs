public class LyricTests
{
    private static readonly Dictionary<string, Source> Wrote = new Source[]
    {
        new("t", "Tomas", "You saw me running and held the bus. I was only out for milk!"),
        new("p", "Priya", "My glove lived in your lost box for two winters"),
    }.ToDictionary(s => s.Id);

    private static string? WhyNot(Verse first, Verse second) => LyricRules.WhyNot(first, second, Wrote, Ear.For("en", [first.Text, second.Text]));

    private static readonly Verse Good = new("I ran, you held the bus for me", ["t"], "held the bus");
    private static readonly Verse Rhyming = new("I only wanted milk for tea", ["t"], "only out for milk");

    [Fact]
    public void Nothing_is_sung_that_was_not_both_checked_and_judged()
    {
        var judged = new Dictionary<int, string?> { [Verdict.Chorus] = null, [1] = null, [2] = null, [3] = "It doesn't rhyme" };
        var fit = new Dictionary<int, bool> { [Verdict.Chorus] = false, [1] = true, [3] = true, [4] = true };
        Assert.Null(Verdict.WhyNot(1, fit, judged));
        Assert.NotNull(Verdict.WhyNot(Verdict.Chorus, fit, judged));
        Assert.All([2, 3, 4], number => Assert.NotNull(Verdict.WhyNot(number, fit, judged)));
    }

    [Fact]
    public void Lines_with_a_source_that_rhyme_are_sung() => Assert.Null(WhyNot(Good, Rhyming));

    [Fact]
    public void A_line_from_nobody_is_refused() => Assert.NotNull(WhyNot(Good, Rhyming with { From = [] }));

    [Fact]
    public void A_line_from_a_stranger_is_refused() => Assert.NotNull(WhyNot(Good, Rhyming with { From = ["t", "x"] }));

    [Theory]
    [InlineData("")]
    [InlineData("drove us to the sea")]
    [InlineData("lived in your lost box")]
    [InlineData("us. I was")]
    public void A_line_about_what_its_source_did_not_write_is_refused(string quote) => Assert.NotNull(WhyNot(Good, Rhyming with { Quote = quote }));

    [Fact]
    public void A_quote_is_found_whatever_its_marks_and_capitals() => Assert.Null(WhyNot(Good, Rhyming with { Quote = "The BUS - I was" }));

    [Fact]
    public void Lines_that_do_not_rhyme_are_refused() => Assert.NotNull(WhyNot(Good, Rhyming with { Text = "I only wanted milk at home" }));

    [Fact]
    public void Lines_of_unlike_length_are_refused() => Assert.NotNull(WhyNot(Good, Rhyming with { Text = "I wanted tea" }));

    [Fact]
    public void The_same_last_word_is_no_rhyme() => Assert.NotNull(WhyNot(Good, Rhyming with { Text = "And milk was all it was for me" }));

    [Fact]
    public void The_chorus_has_the_name_in_it()
    {
        var ear = Ear.For("en", ["Nina, Nina, take a bow", "Every seat is singing now"]);
        Assert.Null(LyricRules.WhyNotChorus("Nina, Nina, take a bow", "Every seat is singing now", "Nina", ear));
        Assert.NotNull(LyricRules.WhyNotChorus("Nina, Nina, take a bow", "Every seat is singing now", "Liisa", ear));
    }

    [Fact]
    public void Every_line_keeps_its_source_through_the_whole_song()
    {
        var song = new Lyrics("en", [.. Enumerable.Repeat((Good, Rhyming), 4)], ("Nina", "Nina"));
        var order = song.InOrder();
        Assert.Equal(12, order.Count);
        Assert.Equal([6, 7, 10, 11], order.Select((l, i) => (l, i)).Where(x => x.l.From.Count == 0).Select(x => x.i));
        Assert.Equal(order.Select(l => l.Text), song.ToSing().Split('\n').Where(l => l.Length > 0 && l[0] != '['));
    }
}
