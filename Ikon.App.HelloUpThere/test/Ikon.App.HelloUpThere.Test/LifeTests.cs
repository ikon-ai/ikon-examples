public class LifeTests
{
    private static void Run(World world, double seconds, bool isWatched = false)
    {
        for (var t = 0.0; t < seconds; t += 0.5)
        {
            Life.Step(world, 0.5, isWatched);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(22)]
    [InlineData(333)]
    [InlineData(4444)]
    [InlineData(55555)]
    [InlineData(987654)]
    public void Every_land_has_room_for_the_village_and_a_shore(int seed)
    {
        var world = Genesis.Make(seed);
        Assert.InRange(world.Land.Home.Count, 90, 330);
        Assert.Equal(5, world.Things.Count(t => t.Kind == Kind.Hut));
        Assert.Equal(2, world.Things.Count(t => t.Kind == Kind.Field));
        Assert.True(world.Things.Count(t => t.Kind == Kind.Tree) >= 18);
        Assert.Contains(world.Land.Home, world.Land.IsShore);
        Assert.All(world.People, p => Assert.Contains(p.Place, world.Land.Home));
        Assert.Equal(world.Things.Count, world.Things.Select(t => t.Place).Distinct().Count());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(22)]
    [InlineData(333)]
    public void The_village_feeds_itself_and_builds_without_any_god(int seed)
    {
        var world = Genesis.Make(seed);
        var lowest = world.Food;

        for (var day = 0; day < 12; day++)
        {
            Run(world, World.DayLength);
            lowest = Math.Min(lowest, world.Food);
        }

        Assert.InRange(world.Food, 4, 90);
        Assert.All(world.People, p => Assert.True(p.Hunger < 1, $"{p.Who.Name} starves"));
        Assert.True(world.Things.Count(t => t.Kind == Kind.Tree) >= 15);
        Assert.Contains(world.Things, t => t is { Kind: Kind.Hut, Look: 6, Size: 1 });
        Assert.All(world.People, p => Assert.True(world.Land.IsLand(p.Place)));
        Assert.All(world.People, p => Assert.True(p.Memories.Count <= World.MostMemories));
    }

    [Fact]
    public void A_world_that_is_kept_and_opened_goes_on_the_same_way()
    {
        var one = Genesis.Make(7);
        Run(one, 100, isWatched: true);
        one.Cues.Clear();
        var two = JsonSerializer.Deserialize<World>(JsonSerializer.Serialize(one))!;
        Run(one, 200, isWatched: true);
        Run(two, 200, isWatched: true);
        Assert.Equal(JsonSerializer.Serialize(one), JsonSerializer.Serialize(two));
    }

    [Fact]
    public void Nobody_prays_while_nobody_looks()
    {
        var world = Genesis.Make(3);
        Run(world, 1);

        for (var i = 0; i < 600; i++)
        {
            Run(world, 1);
            Assert.Null(world.Prayer);
        }

        Run(world, 5, isWatched: true);
        Assert.NotNull(world.Prayer);
    }

    [Fact]
    public void A_long_absence_passes_a_few_days_and_ends_in_the_morning()
    {
        var world = Genesis.Make(5);
        var day = world.Day;
        var told = Away.Pass(world, TimeSpan.FromDays(400));
        Assert.InRange(world.Day - day, 3, 6);
        Assert.InRange(world.Hour, 8, 10);
        Assert.NotEmpty(told);

        var time = world.Time;
        Assert.Empty(Away.Pass(world, TimeSpan.FromMinutes(3)));
        Assert.Equal(time, world.Time);
    }

    [Fact]
    public void The_same_thing_is_remembered_once_a_day()
    {
        var world = Genesis.Make(5);
        var kip = world.Find(Cast.Kip);
        var before = kip.Memories.Count;
        Life.Remember(world, kip, new Memory(1, "It rained on me", "", 2));
        Life.Remember(world, kip, new Memory(1, "It rained on me", "", 2));
        Life.Remember(world, kip, new Memory(2, "It rained on me", "", 2));
        Assert.Equal(before + 2, kip.Memories.Count);
    }
}
