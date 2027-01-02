public sealed class CampaignTests
{
    [Fact]
    public void Undo_brings_back_exactly_what_was_there()
    {
        var first = Some.Campaign();
        var second = first.Rewrite("en", Slot.Post, "Two");
        var history = History.Of(first).Add(second, "Two");

        Assert.Same(first, history.Undo().Now);
        Assert.Same(second, history.Undo().Redo().Now);
        Assert.Equal((null, "Two"), (history.Undo().CanUndo, history.Undo().CanRedo));
    }

    [Fact]
    public void A_change_after_undo_replaces_what_was_undone_and_the_oldest_steps_are_forgotten()
    {
        var first = Some.Campaign();
        var history = History.Of(first).Add(first, "One").Undo().Add(first, "Other");
        Assert.Equal(["", "Other"], history.Steps.Select(s => s.What));
        Assert.Equal(("Other", null), (history.CanUndo, history.CanRedo));

        for (var i = 0; i < History.MostSteps * 2; i++)
        {
            history = history.Add(first, $"{i}");
        }

        Assert.Equal(History.MostSteps, history.Steps.Count);
        Assert.Equal($"{History.MostSteps * 2 - 1}", history.CanUndo);
    }

    [Fact]
    public void A_change_that_comes_in_two_parts_is_one_step_and_keeps_what_was_done_in_between()
    {
        var first = Some.Campaign();
        var history = History.Of(first).Add(first with { Price = "€1" }, "Christmas", "x");
        history = history.Add(history.Now.Rewrite("en", Slot.Banner, "By hand"), "Banner by hand");

        history = history.Finish("x", (c, _) => c.Rewrite("en", Slot.Headline, "Snow"));

        Assert.Equal(("Snow", "By hand"), (history.Now.CopyIn("en")[Slot.Headline], history.Now.CopyIn("en")[Slot.Banner]));
        Assert.Equal("Snow", history.Undo().Now.CopyIn("en")[Slot.Headline]);
        Assert.Same(first, history.Undo().Undo().Now);
        Assert.Same(history, history.Finish("gone", (_, _) => first));
    }

    [Fact]
    public void A_line_somebody_wrote_while_a_change_was_written_stays_theirs_in_every_step()
    {
        var first = Some.Campaign("en", "fi");
        var history = History.Of(first).Add(first, "Christmas", "x");
        history = history.Add(history.Now.Rewrite("en", Slot.Headline, "By hand"), "Headline by hand");
        var change = new Change("Christmas", Slots: [Slot.Headline, Slot.Post], Rewritten: [Some.Copy("en").With(Slot.Headline, "Snow").With(Slot.Post, "Snow too"), Some.Copy("fi").With(Slot.Headline, "Lunta")]);

        history = history.Finish("x", change.Apply);

        Assert.Equal(("By hand", "Snow too", "Lunta"), (history.Now.CopyIn("en")[Slot.Headline], history.Now.CopyIn("en")[Slot.Post], history.Now.CopyIn("fi")[Slot.Headline]));
        Assert.Equal("Snow", history.Undo().Now.CopyIn("en")[Slot.Headline]);
    }

    [Fact]
    public void A_line_left_as_it_was_is_no_rewrite()
    {
        var campaign = Some.Campaign("en", "fi");

        Assert.False(campaign.IsRewrite("en", Slot.Headline, "  Headline in en "));
        Assert.False(campaign.IsRewrite("fi", Slot.Headline, "Headline in fi"));
        Assert.True(campaign.IsRewrite("fi", Slot.Headline, "Headline in en"));
        Assert.True(campaign.IsRewrite("en", Slot.Headline, ""));
    }

    [Fact]
    public void Ink_can_be_read_on_paper_whatever_colours_are_given()
    {
        foreach (var (paper, ink) in new[] { ("#FFFFFF", "#FFFF00"), ("#101010", "#202020"), ("#808080", "#808080"), ("#F2C14E", "#F2F2F2") })
        {
            var palette = Palette.Of(paper, ink, "#336699", "#336699")!;

            Assert.True(Colour.Contrast(Colour.Read(palette.Paper)!.Value, Colour.Read(palette.Ink)!.Value) >= 4.5, $"{palette}");
            Assert.NotEqual(palette.Accent, palette.Pop);
        }

        Assert.Null(Palette.Of("cream", "#000000", "#000000", "#000000"));
    }

    [Fact]
    public void Words_are_cut_between_words_and_lose_control_characters()
    {
        Assert.Equal("one two", Copy.Clean("one\n two  three", 9));
        Assert.Equal("a b", Copy.Clean("\"a\u0000b\"", 40));
        Assert.Equal("", Copy.Clean(null, 40));
    }

    [Fact]
    public void A_day_has_an_end_and_the_next_one_starts_again()
    {
        var today = new DateOnly(2027, 1, 5);
        var used = new Allowance(today, Allowance.MostCampaigns, Allowance.MostChanges);

        Assert.NotNull(used.On(today).WhyNotStart());
        Assert.NotNull(used.On(today).WhyNotChange());
        Assert.Null(used.On(today.AddDays(1)).WhyNotStart());
        Assert.Null((used with { Changes = Allowance.MostChanges - 1 }).WhyNotChange());
    }

    [Fact]
    public void A_person_can_be_taken_out_of_a_campaign_somebody_else_owns()
    {
        var project = Project.Of("p", "ann", Some.Campaign(), [], default).Pick(PieceId.Hero, "ann").Pick(PieceId.Hero, "bob").Pick(PieceId.Post, "bob")
            .Say(new Note("1", PieceId.Hero, "ann", "Ann", "Nice", default)).Say(new Note("2", PieceId.Hero, "bob", "Bob", "Darker?", default));

        var without = project.Without("bob", default)!;

        Assert.Equal(["ann"], without.Picks[PieceId.Hero]);
        Assert.Empty(without.Picks[PieceId.Post]);
        Assert.Equal(["Nice"], without.Notes.Select(n => n.Text));
        Assert.Empty(project.Pick(PieceId.Post, "bob").Picks[PieceId.Post]);
    }

    [Fact]
    public void A_saved_campaign_is_read_back_as_it_was()
    {
        var project = Project.Of("p", "ann", Some.Campaign("en", "fi"), [new Scene("hero-1", PieceId.Hero, 0.6, 0.9, new Picture("a.jpg", "/a.jpg", 10, 5))], default).Pick(PieceId.Hero, "ann");
        project = project with { History = project.History.Add(project.Now with { Price = "€24" }, "Price") };

        var back = JsonSerializer.Deserialize<Project>(JsonSerializer.Serialize(project))!;

        Assert.Equal("€24", back.Now.Price);
        Assert.Equal("", back.History.Undo().Now.Price);
        Assert.Equal("Headline in fi", back.Now.CopyIn("fi")[Slot.Headline]);
        Assert.Equal(project.SceneOf(PieceId.Hero), back.SceneOf(PieceId.Hero));
        Assert.Equal(["ann"], back.Picks[PieceId.Hero]);
    }

    [Theory]
    [InlineData(0.1, 0.2, Angle.Level, 0.66, 1)]
    [InlineData(0.6, 0.95, Angle.High, 0.6, 0.95)]
    [InlineData(0.87, 0.9, Angle.Level, 0.8, 0.9)]
    [InlineData(0.6, 0.9, Angle.Above, 0, 1)]
    public void The_product_gets_a_surface_it_can_stand_on(double far, double near, Angle angle, double expectedFar, double expectedNear)
    {
        var edges = Edges.Of(far, near, angle);

        Assert.Equal(expectedFar, edges.Far, 6);
        Assert.Equal(expectedNear, edges.Near, 6);
    }

    [Theory]
    [InlineData("fi-FI", "fi")]
    [InlineData("nb-NO", "no")]
    [InlineData("ja-JP", "en")]
    public void A_locale_gives_a_language_the_typefaces_have(string locale, string code) => Assert.Equal(code, Languages.OfLocale(locale).Code);

    [Fact]
    public void Harmful_pictures_are_refused_and_a_kitchen_knife_is_not()
    {
        Assert.True(Friendly.Is([("violence", 0.7), ("sexual", 0.1)]));
        Assert.False(Friendly.Is([("sexual", 0.5)]));
        Assert.False(Friendly.Is([("violence/graphic", 0.7)]));
    }
}
