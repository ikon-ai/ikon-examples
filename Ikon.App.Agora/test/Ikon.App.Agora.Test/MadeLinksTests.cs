// An AI message gets an "Open" link for each made thing it names. A wrong match puts links to unrelated
// things under ordinary sentences, so only whole titles count.
public class MadeLinksTests
{
    [Fact]
    public void A_title_inside_another_word_is_not_a_link()
    {
        MadeLinks.NamedIn("I am planning the explanation and the keynotes", [("d1", "Plan"), ("d2", "Notes")]).Should().BeNull();
    }

    [Fact]
    public void The_longer_title_wins_where_two_titles_overlap()
    {
        MadeLinks.NamedIn("The launch plan is ready", [("d1", "Plan"), ("d2", "Launch plan")]).Should().Equal("d2");
    }

    [Fact]
    public void A_reused_title_links_to_the_newest_thing_once()
    {
        MadeLinks.NamedIn("Here is the Coffee order screen again", [("d1", "Coffee order screen"), ("d2", "Coffee order screen")]).Should().Equal("d2");
    }

    [Fact]
    public void Each_named_thing_is_linked()
    {
        MadeLinks.NamedIn("The Sign-in screen and the Ticket booking screen are done.", [("d1", "Sign-in screen"), ("d2", "Ticket booking screen")])
            .Should().BeEquivalentTo(["d1", "d2"]);
    }
}
