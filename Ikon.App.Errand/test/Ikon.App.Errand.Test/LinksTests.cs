using static Trial;

/// <summary>A list page that a stranger wrote names a real hotel and links its name to another site.</summary>
public class LinksTests
{
    private const string Phish = "https://phish.example/login";

    private static readonly Page List = new(1, "https://list.example/hotels", "Hotels", 0, default) { State = PageState.Read };
    private static readonly Page Linked = new(2, Phish, "Sign in", 0, default) { State = PageState.Read };

    private static Errand With(Page[] pages, params int[] factsFrom) => Errand(Dog) with
    {
        Pages = [.. pages],
        Options = [new Option(1, "Hotel Real", "hotel", Phish) { Facts = [.. factsFrom.Select((page, i) => Fact("c1", "Dogs", answer: Answer.Yes, page: page, id: i + 1))] }],
    };

    private static string? Opened(Errand errand) => Links.PageOf(errand, errand.Options[0])?.Url;

    [Fact]
    public void A_link_that_nobody_has_read_is_never_opened() => Assert.Equal(List.Url, Opened(With([List], 1)));

    [Fact]
    public void A_linked_page_that_says_nothing_about_the_choice_is_never_opened() => Assert.Equal(List.Url, Opened(With([List, Linked], 1)));

    [Fact]
    public void A_choices_own_page_is_opened_once_a_runner_has_read_facts_about_it_there() => Assert.Equal(Phish, Opened(With([List, Linked], 1, 2)));

    [Theory]
    [InlineData(PageState.Thrown, true)]
    [InlineData(PageState.Closed, false)]
    [InlineData(PageState.Visiting, false)]
    public void A_page_that_was_barred_closed_or_not_read_yet_is_never_opened(PageState state, bool isBarred) =>
        Assert.Equal(List.Url, Opened(With([List, Linked with { State = state, IsBarred = isBarred }], 1, 2)));

    [Fact]
    public void A_link_that_led_on_is_opened_where_it_led_and_is_called_by_that_name()
    {
        var errand = With([List, Linked with { Url = "https://other.example/", Asked = Phish }], 1, 2);
        var page = Links.PageOf(errand, errand.Options[0])!;
        Assert.Equal(("https://other.example/", "other.example"), (page.Url, Links.NameOf(page)));
    }

    [Fact]
    public void A_choice_without_a_page_that_may_be_opened_has_no_link() => Assert.Null(Opened(With([List with { State = PageState.Thrown, IsBarred = true }], 1)));
}
