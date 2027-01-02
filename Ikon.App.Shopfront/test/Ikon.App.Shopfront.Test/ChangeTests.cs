public sealed class ChangeTests
{
    [Fact]
    public void Only_the_lines_that_were_asked_for_change()
    {
        var before = Some.Campaign("en", "fi");
        var after = new Change("Shorter", Slots: [Slot.Headline], Rewritten: [new Copy("en", Enum.GetValues<Slot>().ToDictionary(s => s, _ => "New"))]).Apply(before);

        Assert.Equal("New", after.CopyIn("en")[Slot.Headline]);
        Assert.Equal(before.CopyIn("en")[Slot.Post], after.CopyIn("en")[Slot.Post]);
        Assert.Equal(before.CopyIn("fi"), after.CopyIn("fi"));
        Assert.Equal((before.Look, before.Idea, before.Price), (after.Look, after.Idea, after.Price));
    }

    [Fact]
    public void Only_the_pictures_that_were_asked_for_are_painted_again()
    {
        var after = new Change("Snow", Scenes: new Dictionary<PieceId, string> { [PieceId.Post] = "post-2" }).Apply(Some.Campaign());

        Assert.Equal(("hero-1", "post-2", "story-1"), (after.Scenes[PieceId.Hero], after.Scenes[PieceId.Post], after.Scenes[PieceId.Story]));
    }

    [Fact]
    public void An_edit_made_while_the_change_was_written_is_kept()
    {
        var planned = new Change("Finnish", Added: [Some.Copy("fi")]);
        var meanwhile = Some.Campaign().Rewrite("en", Slot.Headline, "By hand");

        var after = planned.Apply(meanwhile);

        Assert.Equal("By hand", after.CopyIn("en")[Slot.Headline]);
        Assert.Equal(["en", "fi"], after.Copies.Select(c => c.Language));
    }

    [Fact]
    public void The_last_language_can_not_be_taken_away()
    {
        Assert.Equal(["en"], new Change("None", Dropped: ["en"]).Apply(Some.Campaign()).Copies.Select(c => c.Language));
        Assert.Equal(["fi"], new Change("Finnish", Dropped: ["en"], Added: [Some.Copy("fi")]).Apply(Some.Campaign()).Copies.Select(c => c.Language));
    }

    [Fact]
    public void A_plan_can_not_bring_a_price_or_a_fact_the_person_did_not_say()
    {
        var plan = new Script.Plan { Name = "Cheaper", Price = "€19", Facts = ["made of recycled glass", "the lid is made of oak"] };

        var change = Change.Of(plan, Some.Campaign(), "make it feel cheaper, and the lid is made of oak");

        Assert.Equal("", change.Price);
        Assert.Equal(["the lid is made of oak"], change.Facts);
    }

    [Fact]
    public void A_plan_that_changes_only_words_leaves_the_look_and_the_place()
    {
        var campaign = Some.Campaign();
        var plan = new Script.Plan { Name = "More playful", Words = [Slot.Headline], Typeface = Typeface.Baloo, Paper = "#000000", Ink = "#FFFFFF", Accent = "#FF0000", Pop = "#00FF00", Place = "The moon" };

        var change = Change.Of(plan, campaign, "more playful");

        Assert.Equal(campaign.Look, change.Look);
        Assert.Equal(campaign.Idea.Place, change.Idea?.Place);
    }
}
