using Xunit;

public class IslandTests
{
    // Sea, then beach, grass and beach, and sea again; 60 pixels each way
    private static readonly Island Ground = new(new Painting("Ground", "land", 180, 60,
        [string.Concat(Enumerable.Repeat(new string('.', 60) + new string('e', 20) + new string('k', 20) + new string('e', 20) + new string('.', 60), 60))]));

    private static Painting Thing(string lives, int width = 12) => new("Thing", lives, width, 12, [new string('A', width * 12)]);

    [Theory]
    [InlineData("land", 90, true)]
    [InlineData("walks", 90, true)]
    [InlineData("land", 30, false)]
    [InlineData("land", 62, false)] // half of it would hang over the water
    [InlineData("water", 30, true)]
    [InlineData("water", 57, true)] // one end on the shore
    [InlineData("swims", 57, false)]
    [InlineData("swims", 90, false)]
    [InlineData("flies", 90, true)]
    [InlineData("flies", 30, true)]
    [InlineData("flies", 900, false)]
    public void A_thing_stays_where_it_lives(string lives, int x, bool fits) => Assert.Equal(fits, Ground.Fits(Thing(lives), x, 40));

    [Fact]
    public void A_new_thing_goes_where_nothing_stands_yet()
    {
        var first = Ground.FindPlace(Thing("land"), [])!.Value;
        var second = Ground.FindPlace(Thing("land"), [(Thing("land"), first.X, first.Y)])!.Value;

        Assert.True(Ground.Fits(Thing("land"), second.X, second.Y));
        Assert.True(Math.Abs(first.X - second.X) >= 12 || Math.Abs(first.Y - second.Y) >= 12);
    }

    [Fact]
    public void Something_wider_than_the_land_has_no_place() => Assert.Null(Ground.FindPlace(Thing("land", 96), []));
}
