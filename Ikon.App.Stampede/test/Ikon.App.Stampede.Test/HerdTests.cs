public class HerdTests
{
    [Fact]
    public void NewAnimalsFillTheSmallestTeam()
    {
        var show = ShowWith(10);

        Assert.Equal([3, 3, 2, 2], show.Herd.Sizes());
    }

    [Fact]
    public void APersonWhoComesBackHasTheSameAnimalAndItsPoints()
    {
        var show = ShowWith(5);
        var animal = show.Person(3);
        animal.Points = 40;

        show.Herd.Leave("p3", tick: 100);
        Assert.Equal(4, show.Herd.Here);
        var back = show.Herd.Join("p3", tick: 300);

        Assert.Same(animal, back);
        Assert.True(back!.IsHere);
        Assert.Equal(40, back.Points);
        Assert.Equal(5, show.Herd.Here);
    }

    [Fact]
    public void AFullHerdTakesNobodyElse()
    {
        var show = ShowWith(Herd.Most);

        Assert.Null(show.Herd.Join("late", 0));
        Assert.Equal(Herd.Most, show.Herd.Here);
    }

    [Fact]
    public void AnAnimalWaitsForItsPersonAndThenGoes()
    {
        var show = ShowWith(3);
        show.Herd.Leave("p1", tick: 10);

        for (var i = 0; i < Show.GoneTicks; i++)
        {
            show.Step();
        }

        Assert.NotNull(show.Herd.Find("p1"));

        for (var i = 0; i < 2 * Show.Rate; i++)
        {
            show.Step();
        }

        Assert.Null(show.Herd.Find("p1"));
        Assert.NotNull(show.Herd.Find("p0"));
    }

    [Fact]
    public void ARemovedAnimalLeavesItsPlaceToTheNext()
    {
        var show = ShowWith(3);
        var place = show.Person(1).Place;
        show.Person(1).Name = "Mia";

        Assert.True(show.Herd.Remove("p1"));
        var next = show.Herd.Join("new", 0)!;

        Assert.Equal(place, next.Place);
        Assert.Null(next.Name);
        Assert.Equal(3, show.Herd.Here);
    }

    [Fact]
    public void TheBigScreenHearsOfEveryChangeToTheHerd()
    {
        var show = ShowWith(2);
        var seen = show.Herd.Revision;

        show.Herd.Name(show.Person(0), "Mia");
        Assert.True(show.Herd.Revision > seen);
        seen = show.Herd.Revision;

        show.Herd.Leave("p1", 5);
        Assert.True(show.Herd.Revision > seen);
    }

    [Fact]
    public void InAFullHerdAPersonTakesThePlaceOfAComputerAnimal()
    {
        var herd = new Herd();

        for (var i = 0; i < Herd.Most - 2; i++)
        {
            herd.Join($"p{i}", 0);
        }

        herd.Join("bot:0", 0, isBot: true);
        herd.Join("bot:1", 0, isBot: true);
        Assert.Null(herd.Join("bot:2", 0, isBot: true));

        var late = herd.Join("late", 0);

        Assert.NotNull(late);
        Assert.Equal((Herd.Most, 1), (herd.All.Count, herd.All.Count(a => a.IsBot)));
        Assert.Same(late, herd.At(late.Place));

        Assert.NotNull(herd.Join("later", 0));
        // Now the herd is full of people
        Assert.Null(herd.Join("too late", 0));
        Assert.Equal(Herd.Most, herd.Here);
    }
}
