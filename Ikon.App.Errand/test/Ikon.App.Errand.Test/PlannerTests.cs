using static Trial;

public class PlannerTests
{
    [Fact]
    public void Nobody_is_sent_out_after_the_time_is_up()
    {
        var errand = Planner.SetOut(Errand(), Brief(Dog));
        Assert.NotNull(Planner.NextFor(errand, 0));
        Assert.Null(Planner.NextFor(errand with { Spent = errand.Until }, 0));
    }

    [Fact]
    public void A_site_that_stays_shut_isnt_tried_a_third_time()
    {
        var errand = Errand(Dog) with { Pages = [.. Enumerable.Range(1, 2).Select(i => new Page(i, $"https://shut.example/{i}", "", 0, default) { State = PageState.Closed })] };
        errand = Planner.Add(Planner.Add(errand, JobKind.Read, 0, "https://shut.example/3"), JobKind.Read, 0, "https://open.example/");
        Assert.Equal("https://open.example/", Planner.NextFor(errand, 0)!.What);
    }

    [Fact]
    public void Runners_come_home_when_everything_is_known_and_go_on_after_a_change()
    {
        var known = Fact("c1", "Dogs", answer: Answer.Yes);
        var errand = Planner.Add(Errand(Dog) with
        {
            Pages = [.. Enumerable.Range(1, 7).Select(i => new Page(i, $"https://a.example/{i}", "", 0, default) { State = PageState.Read })],
            Options = [Option(1, known), Option(2, known), Option(3, known)],
        }, JobKind.Search, 0, "more");
        Assert.Null(Planner.NextFor(errand, 0));
        Assert.NotNull(Planner.NextFor(errand with { Turn = 1 }, 0));
        Assert.NotNull(Planner.NextFor(errand.With(Option(3)), 0));
    }

    [Fact]
    public void An_errand_sent_again_starts_from_the_pages_that_were_good_and_tells_what_changed()
    {
        var page = new Page(1, "https://a.example/", "", 0, default) { State = PageState.Read };
        var first = Errand(Price) with { Pages = [page], Options = [Option(1, Fact("c2", "380 €", 380, "EUR")), Option(2, Fact("c2", "300 €", 300, "EUR"))] };
        var again = Planner.Again(first, "f", DateTimeOffset.UnixEpoch);
        Assert.Equal("https://a.example/", Planner.NextFor(again, 0)!.What);

        again = again with { Options = [Option(1, Fact("c2", "395 €", 395, "EUR")), Option(3, Fact("c2", "200 €", 200, "EUR"))] };
        Assert.Equal([(NewsKind.Other, "Cottage 1"), (NewsKind.New, "Cottage 3"), (NewsKind.Gone, "Cottage 2")], Compare.With(again.Earlier!, again).Select(n => (n.Kind, n.Option)));
    }
}
