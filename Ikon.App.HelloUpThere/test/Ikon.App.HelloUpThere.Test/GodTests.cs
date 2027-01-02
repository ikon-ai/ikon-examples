public class GodTests
{
    private const string Amber = "amber";

    private static World Begin()
    {
        var world = Genesis.Make(11);
        world.Gods.Add(new God(Amber, "Amber", 0));
        return world;
    }

    private static void Run(World world, double seconds)
    {
        for (var t = 0.0; t < seconds; t += 0.25)
        {
            Life.Step(world, 0.25, isWatched: true);
        }
    }

    [Fact]
    public void Rain_on_the_field_answers_the_first_prayer_and_rain_elsewhere_does_not()
    {
        var world = Begin();
        var field = world.Prayer!.Target;
        Assert.Null(Acts.Rain(world, Amber, -Globe.Places[field]));
        Assert.NotNull(world.Prayer);
        Assert.Null(Acts.Rain(world, Amber, Globe.Places[field]));
        Assert.Null(world.Prayer);
        Assert.True(world.Find(Cast.Pim).Trust[Amber] > 10);
        var water = world.At(field)!.Water;
        Run(world, 5);
        Assert.True(world.At(field)!.Water > water + 0.2f);
    }

    [Fact]
    public void Being_nicer_to_a_brother_shows_in_what_both_feel_and_remember()
    {
        var world = Begin();
        var (pim, odd) = (world.Find(Cast.Pim), world.Find(Cast.Odd));
        var before = odd.Likes[Cast.Pim];
        Prayers.Close(world);
        Assert.True(Vows.Make(world, pim, Deed.BringFood, Cast.Odd, Take.Literally, Amber, "be nicer to your brother"));
        Run(world, 200);
        Assert.True(odd.Likes[Cast.Pim] >= before + 18, $"{before} became {odd.Likes[Cast.Pim]}");
        Assert.True(pim.Likes[Cast.Odd] > -30);
        Assert.Contains(odd.Memories, m => m.About == Cast.Pim && m.God == Amber);
        Assert.Single(world.Story, h => h.Text.Contains("be nicer to your brother", StringComparison.Ordinal));
    }

    public static TheoryData<Deed> Deeds => [.. Enum.GetValues<Deed>().Where(d => d != Deed.Nothing)];

    [Theory]
    [MemberData(nameof(Deeds))]
    public void Every_deed_can_be_done_and_comes_to_an_end(Deed deed)
    {
        var world = Begin();
        Prayers.Close(world);
        var bruna = world.Find(Cast.Bruna);
        Assert.True(Vows.Make(world, bruna, deed, 0, Take.Gladly, Amber, "x"));
        var done = 0;

        // Day after day, because nobody keeps a vow in their sleep
        for (var i = 0; i < 900 && bruna.Vow != null; i++)
        {
            done = Math.Max(done, bruna.Vow.Done);
            Run(world, 1);
        }

        Assert.True(bruna.Vow == null, $"{deed} never ended after {done} times");

        // The last time ends the vow, so it is never seen here
        Assert.True(done >= Vows.Times(deed, Take.Gladly) - 1, $"{deed} ended after {done} times");

        if (deed == Deed.StopWorking)
        {
            Assert.True(bruna.LazyUntil > 0);
        }
    }

    [Fact]
    public void Nobody_can_be_told_to_do_something_to_themselves()
    {
        var world = Begin();
        var pim = world.Find(Cast.Pim);
        Vows.Make(world, pim, Deed.Follow, Cast.Pim, Take.Gladly, Amber, "");
        Assert.Equal(Cast.Odd, pim.Vow!.Whom);
        Vows.Make(world, pim, Deed.Follow, 99, Take.Gladly, Amber, "");
        Assert.Equal(Cast.Odd, pim.Vow!.Whom);
    }

    [Fact]
    public void Only_one_god_holds_a_person_and_the_sea_gives_them_back()
    {
        var world = Begin();
        var sea = Globe.Places[Enumerable.Range(0, Globe.Places.Count).First(p => !world.Land.IsLand(p))];
        Assert.Null(Acts.Grab(world, Amber, Cast.Tilo));
        Assert.NotNull(Acts.Grab(world, "teal", Cast.Tilo));
        Acts.Move(world, "teal", Globe.Places[world.Land.Village]);
        Acts.Move(world, Amber, sea);
        Run(world, 3);
        Assert.True(Globe.Apart(sea, Acts.PlaceOf(world.Find(Cast.Tilo))) < 0.01f);
        Acts.LetGo(world, Amber);
        Assert.Contains(world.Find(Cast.Tilo).Place, world.Land.Home);
        Assert.True(world.Find(Cast.Tilo).WetUntil > world.Time);
    }

    [Fact]
    public void Huts_and_trees_stay_where_they_are()
    {
        var world = Begin();
        Assert.NotNull(Acts.Grab(world, Amber, world.Things.First(t => t.Kind == Kind.Hut).Id));
        Assert.NotNull(Acts.Grab(world, Amber, 424242));
    }

    [Fact]
    public void Seeds_need_land_and_a_place_of_their_own()
    {
        var world = Begin();
        // The sea beside a free piece of land, where a seed could be washed ashore
        var sea = Enumerable.Range(0, Globe.Places.Count).First(p => !world.Land.IsLand(p) && Globe.Beside[p].Any(world.IsFree));
        Assert.NotNull(Acts.Seed(world, Amber, Globe.Places[sea]));
        Assert.Null(Acts.Seed(world, Amber, Globe.Places[world.Land.Village]));
        Assert.Equal(world.Things.Count, world.Things.Select(t => t.Place).Distinct().Count());
    }

    [Fact]
    public void A_fish_on_the_head_becomes_a_day_with_a_shrine_and_a_feast()
    {
        var world = Begin();
        Prayers.Close(world);
        var barlo = world.Find(Cast.Barlo);
        Assert.Null(Acts.DropFish(world, Amber, Acts.PlaceOf(barlo)));
        Assert.Contains(barlo.Memories, m => m.Text.Contains("fish", StringComparison.Ordinal));
        Assert.Null(Beliefs.Seed(world));
        world.PrayerAfter = double.MaxValue;
        Run(world, 45);
        var seed = Beliefs.Seed(world);
        Assert.Equal(Sign.Fish, seed!.Sign);
        var (name, saying, rite) = Beliefs.Ready(seed);
        Beliefs.Found(world, seed, name, saying, rite, Cast.Nettle);
        Assert.Null(Beliefs.Seed(world));
        Run(world, 25);
        Assert.True(world.People.Count(p => p.Doing == Doing.Dance) >= 6);
        Run(world, World.DayLength);
        Assert.Contains(world.Things, t => t.Kind == Kind.Shrine && t.Look == (int)Sign.Fish && t.Size >= 1);
    }

    [Fact]
    public void A_fish_lands_on_the_ground_when_everybody_sleeps()
    {
        var world = Begin();
        world.People.ForEach(p => p.Doing = Doing.Sleep);
        var place = world.Land.Home.First(world.IsFree);
        Assert.Null(Acts.DropFish(world, Amber, Globe.Places[place]));
        Assert.Equal(Kind.Fish, world.At(place)?.Kind);
        Assert.DoesNotContain(world.People, p => p.Memories.Any(m => m.God == Amber && m.Text.Contains("my head", StringComparison.Ordinal)));
    }

    [Fact]
    public void News_goes_from_mouth_to_mouth_once()
    {
        var world = Begin();
        var (kip, mab, odd) = (world.Find(Cast.Kip), world.Find(Cast.Mab), world.Find(Cast.Odd));
        kip.Memories.Clear();
        mab.Memories.Clear();
        odd.Memories.Clear();
        kip.Memories.Add(new Memory(world.Day, "Amber lit a star for me", Amber, 5));
        kip.Trust[Amber] = 60;
        Talks.End(world, kip, mab);
        Assert.Contains(mab.Memories, m => m is { IsHearsay: true, About: Cast.Kip });
        Assert.InRange(mab.Trust[Amber], 5, 20);
        Talks.End(world, mab, odd);
        Assert.Empty(odd.Memories);
    }
}
