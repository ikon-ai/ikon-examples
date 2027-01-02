public class WordTests
{
    private const string Amber = "amber";

    private static World Begin()
    {
        var world = Genesis.Make(11);
        world.Gods.Add(new God(Amber, "Amber", 0));
        return world;
    }

    [Theory]
    [InlineData("Kip, who is better?", Cast.Kip)]
    [InlineData("hey Bruna", Cast.Bruna)]
    [InlineData("Come here, Odd!", Cast.Odd)]
    [InlineData("Be nicer to Odd", 0)]
    [InlineData("", 0)]
    public void A_name_calls_somebody_only_when_it_is_said_to_them(string words, int who) => Assert.Equal(who, Cast.Called(words));

    [Fact]
    public void What_a_model_answers_changes_a_world_only_within_the_rules()
    {
        var world = Begin();
        var pim = world.Find(Cast.Pim);
        var reply = new Reply { Does = Deed.BringFood, Whom = "Zeus", Takes = Take.TooSeriously, Feels = Turn.Closer, Says = "x", Opinion = new string('o', 500), Remembers = new string('r', 500), Language = "Finnish" };
        Reply.Settle(world, pim, Amber, "tuo ruokaa", reply);
        Assert.Null(world.Prayer);
        Assert.InRange(pim.Trust[Amber], 1, 15);
        Assert.InRange(pim.Thinks[Amber].Length, 1, 70);
        Assert.InRange(pim.Memories.Max(m => m.Text.Length), 1, 110);
        Assert.Equal("Finnish", world.Language);
        // Food needs somebody to get it, so they choose one, and never themselves
        Assert.NotNull(pim.Vow);
        Assert.InRange(pim.Vow.Whom, 2, Cast.All.Count);
    }

    [Theory]
    [InlineData("Odd, say sorry to your brother", false)]
    [InlineData("Pim, ole kiltimpi veljellesi", true)]
    public void The_device_says_something_about_the_language_only_when_the_words_are_not_English(string words, bool isDevice) => Assert.Equal(isDevice, Tongue.Hint(words, "fi-FI").Contains("fi-FI", StringComparison.Ordinal));

    [Fact]
    public void One_word_does_not_change_the_language_of_the_world()
    {
        var world = Begin();
        Reply.Settle(world, world.Find(Cast.Kip), Amber, "Moi", new Reply { Says = "x", Language = "Finnish" });
        Assert.Equal("English", world.Language);
    }

    [Fact]
    public void A_card_tells_what_somebody_thinks_of_the_god_who_looks()
    {
        var world = Begin();
        world.Gods.Add(new God("teal", "Bear", 1));
        var kip = world.Find(Cast.Kip);
        kip.Thinks[Amber] = "Is sure you are a big sheep";
        kip.Trust[Amber] = 90;
        kip.Trust["teal"] = 40;
        var card = Cards.Of(world, kip, Amber);
        Assert.Equal("Is sure you are a big sheep", card.AboutMe);
        Assert.Equal(["Bear"], card.AboutOthers.Select(o => o.Name));
    }

    [Fact]
    public void Nothing_of_a_forgotten_god_is_left_in_a_world()
    {
        var world = Begin();
        Assert.Null(Acts.Rain(world, Amber, Land.VillageAt));
        Assert.Null(Acts.Light(world, Amber, Land.VillageAt));
        Assert.Null(Acts.Seed(world, Amber, Globe.Places[world.Land.Home.First(world.IsFree)]));
        Reply.Settle(world, world.Find(Cast.Bruna), Amber, "sing for me", new Reply { Says = "x", Does = Deed.Sing, Opinion = "Thinks Amber is loud" });
        Forget.God(world, Amber);
        Assert.DoesNotContain(Amber, JsonSerializer.Serialize(world), StringComparison.OrdinalIgnoreCase);
    }
}
