public class ForgetTests
{
    private const string Key = "k1";
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static World With(string name, DateTimeOffset since)
    {
        var world = Genesis.Make(11);
        world.Gods.Add(new God(Key, name, 0, since));
        world.Gods.Add(new God("k2", "Bear", 1, since));
        Assert.Null(Acts.Rain(world, Key, Land.VillageAt));
        Reply.Settle(world, world.Find(Cast.Bruna), Key, "sing for me", new Reply { Says = "x", Does = Deed.Sing, Opinion = $"Thinks {name} is loud", Remembers = $"{name} asked for a song" });
        Reply.Settle(world, world.Find(Cast.Pim), "k2", "who is better", new Reply { Says = "x", Remembers = $"Bear asked me about {name}", Opinion = $"Thinks Bear is jealous of {name}" });
        return world;
    }

    [Fact]
    public void A_world_that_was_open_loses_somebody_who_was_forgotten_before_it_is_written_down()
    {
        var world = With("Zelda", Noon);

        Assert.Equal([Key], Forget.Those(world, [new Forgotten(Key, Noon.AddMinutes(5))]));

        // Also where the others are told about
        var kept = JsonSerializer.Serialize(world);
        Assert.DoesNotContain("Zelda", kept, StringComparison.Ordinal);
        Assert.DoesNotContain(Key, kept, StringComparison.Ordinal);
        Assert.Contains("Bear asked me about somebody", kept, StringComparison.Ordinal);
    }

    [Fact]
    public void Somebody_who_comes_back_after_that_is_not_taken_out_again()
    {
        var world = With("Zelda", Noon.AddMinutes(6));

        Assert.Empty(Forget.Those(world, [new Forgotten(Key, Noon.AddMinutes(5))]));
        Assert.NotNull(world.GodOf(Key));
    }

    [Fact]
    public void An_answer_to_somebody_who_was_forgotten_while_it_was_written_is_not_taken_in()
    {
        var world = With("Zelda", Noon);
        var speaker = world.GodOf(Key)!;
        Assert.True(Forget.IsStillThere(world, speaker));

        Forget.God(world, Key);
        Assert.False(Forget.IsStillThere(world, speaker));

        // Even when the same person is there again
        world.Gods.Add(new God(Key, "Amber", 0, Noon.AddMinutes(1)));
        Assert.False(Forget.IsStillThere(world, speaker));
    }

    [Fact]
    public void The_feast_of_the_others_goes_on_when_an_earlier_day_is_forgotten()
    {
        var world = With("Zelda", Noon);
        Beliefs.Found(world, new Happening(0, 0, Sign.Rain, Key, "Zelda made it rain", 5, 0), "the Day of Rain", "Bring a hat", Rite.Dance, Cast.Pim);
        Beliefs.Found(world, new Happening(0, 0, Sign.Fish, "k2", "Bear threw a fish", 5, 0), "the Day of the Fish", "Look up", Rite.Sing, Cast.Pim);

        Forget.God(world, Key);

        Assert.Equal("the Day of the Fish", world.Beliefs[world.FeastOf].Name);
    }
}

public class NameTests
{
    [Fact]
    public void A_name_from_before_names_were_checked_becomes_a_colour_everywhere()
    {
        var world = Genesis.Make(11);
        world.Gods.Add(new God("k1", "Rude", 2));
        world.Tell(Sign.Rain, "k1", "Rude made it rain, and Rudeness is no name", 4, 0);

        Names.DropUnchecked(world);

        Assert.Equal("Rose", world.NameOf("k1"));
        Assert.Equal("Rose made it rain, and Rudeness is no name", world.Story[^1].Text);

        // Once is enough: a name that they choose afterwards stays
        Names.Rename(world, "k1", "Mia");
        Names.DropUnchecked(world);
        Assert.Equal("Mia", world.NameOf("k1"));
    }

    [Theory]
    [InlineData("the", true)]
    [InlineData("THE", true)]
    [InlineData("a fish", true)]
    [InlineData("Pim", true)]
    [InlineData("pie", true)]
    [InlineData("Nettle", true)]
    [InlineData("carried", true)]
    [InlineData("12", true)]
    [InlineData("Z", true)]
    [InlineData("!!", true)]
    [InlineData("Zelda", false)]
    [InlineData("Mia the Great", false)]
    [InlineData("Rose", false)]
    public void A_name_that_is_a_word_of_the_world_is_no_name(string name, bool isOrdinary) => Assert.Equal(isOrdinary, Names.IsOrdinaryWord(name));

    [Fact]
    public void A_stored_name_that_is_a_word_of_the_world_is_shown_as_the_colour()
    {
        var world = Genesis.Make(11);
        world.Gods.Add(new God("k1", "Rose", 2, DateTimeOffset.UnixEpoch));
        world.Tell(Sign.Word, "k2", "Pim asked the sky for the pie", 4, 0);

        Names.Rename(world, "k1", "the");

        Assert.Equal("Rose", world.NameOf("k1"));
        Assert.Equal("Pim asked the sky for the pie", world.Story[^1].Text);
    }

    [Fact]
    public void A_new_name_is_also_put_where_a_sentence_began_with_the_old_one()
    {
        var world = Genesis.Make(11);
        world.Gods.Add(new God("k1", "zelda", 2, DateTimeOffset.UnixEpoch));
        Assert.Null(Acts.Light(world, "k1", Land.VillageAt));
        world.Tell(Sign.Word, "k2", "Pim asked zelda why Zeldas are loud", 4, 0);

        Names.Rename(world, "k1", "mia");

        Assert.Equal(["Mia lit a star that was not there before", "Pim asked mia why Zeldas are loud"], world.Story.Select(h => h.Text));
    }

    [Fact]
    public void Somebody_who_is_forgotten_is_named_nowhere_however_the_name_was_written()
    {
        var world = Genesis.Make(11);
        world.Gods.Add(new God("k1", "zelda", 2, DateTimeOffset.UnixEpoch));
        world.Tell(Sign.Word, "k2", "Zelda and ZELDA and zelda's hat, but not Zeldas", 4, 0);

        Forget.God(world, "k1");

        Assert.Equal("Somebody and somebody and somebody's hat, but not Zeldas", world.Story[^1].Text);
    }
}

public class AllowanceTests
{
    [Theory]
    [InlineData(Costly.Talk)]
    [InlineData(Costly.Thought)]
    [InlineData(Costly.Voice)]
    [InlineData(Costly.Name)]
    public void The_last_one_of_a_day_is_allowed_and_the_next_is_not(Costly what)
    {
        Assert.Null(Allowance.WhyNot(what, Allowance.Most(what)));
        Assert.NotNull(Allowance.WhyNot(what, Allowance.Most(what) + 1));
    }

    [Fact]
    public void A_quarrel_passes_and_hate_does_not()
    {
        Assert.True(Fitness.IsForAllAges([("violence", 0.6), ("harassment", 0.5), ("hate", 0.1)]));
        Assert.False(Fitness.IsForAllAges([("hate/threatening", 0.3)]));
        Assert.False(Fitness.IsForAllAges([("violence", 0.9)]));
        Assert.False(Fitness.IsForAllAges([("violence", double.NaN)]));
    }
}
