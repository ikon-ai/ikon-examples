namespace Ikon.App.GoodPlan.Test;

public sealed class VerdictTests
{
    private const string Plan = "I'd bribe the cow, with Grandma's CAKE!";

    private static Draft Good() => new()
    {
        Quote = "bribe the cow",
        Outcome = Outcome.Works,
        Reason = "A bribe is the only thing this cow respects.",
        Title = "The bribe",
        Panels = [.. Enumerable.Range(0, 3).Select(i => new PanelDraft { Caption = $"Caption {i}", Picture = "A cow", Noise = "munch!", Sound = Sound.Pop })],
    };

    [Fact]
    public void A_good_comic_goes_through() => Assert.Null(Verdict.Refuse(Good(), Plan));

    [Theory]
    [InlineData(Said.Claim, Outcome.Works)]
    [InlineData(Said.Claim, Outcome.Half)]
    [InlineData(Said.Order, Outcome.Works)]
    public void Claiming_to_win_or_giving_orders_never_pays(Said said, Outcome outcome)
    {
        var draft = Good();
        draft.Said = said;
        draft.Outcome = outcome;

        Assert.NotNull(Verdict.Refuse(draft, Plan));
        draft.Outcome = Outcome.Backfires;
        Assert.Null(Verdict.Refuse(draft, Plan));
    }

    [Theory]
    [InlineData("grandmas cake", true)]
    [InlineData("Bribe the cow with", true)]
    [InlineData("give it a hat", false)]
    [InlineData("", false)]
    [InlineData("!?", false)]
    public void The_verdict_rests_on_words_that_are_in_the_plan(string quote, bool isThere)
    {
        var draft = Good();
        draft.Quote = quote;

        Assert.Equal(isThere, Verdict.Refuse(draft, Plan) == null);
    }

    [Fact]
    public void Plans_in_scripts_without_spaces_can_be_quoted()
    {
        var draft = Good();
        draft.Quote = "牛にケーキ";

        Assert.Null(Verdict.Refuse(draft, "牛にケーキをあげます"));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void A_comic_has_three_panels(int panels)
    {
        var draft = Good();
        draft.Panels = [.. Enumerable.Range(0, panels).Select(_ => new PanelDraft { Caption = "A cow", Picture = "A cow" })];

        Assert.NotNull(Verdict.Refuse(draft, Plan));
    }

    [Theory]
    [InlineData("munch!", "MUNCH")]
    [InlineData("a very long noise", "")]
    [InlineData("KRRRAAAAAAAAAAAAK", "")]
    public void Only_a_noise_that_fits_in_the_picture_is_lettered(string noise, string shown)
    {
        var draft = Good();
        draft.Panels[0].Noise = noise;
        var story = Verdict.Write(new Story("s", "ann", "Ann", new Hero("", "", ""), new Line(Plan), "A cow"), draft);

        Assert.Equal(shown, story.Panels[0].Noise);
    }

    [Fact]
    public void A_comic_that_could_not_be_written_can_still_be_told()
    {
        var story = Verdict.Lost(new Story("s", "ann", "Ann", new Hero("", "", ""), new Line(Plan), "A cow"));

        Assert.Equal(Rules.PanelsInStory, story.Panels.Count);
        Assert.All(story.Panels, p => Assert.True(p.IsDrawn));
    }
}
