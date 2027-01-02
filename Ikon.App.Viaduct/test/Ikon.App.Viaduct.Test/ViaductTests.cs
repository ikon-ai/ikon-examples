public class ViaductTests
{
    private static readonly Spot Middle = FlatLand.Middle;

    private static bool Says(Viaduct viaduct, string words) => viaduct.Problems.Any(p => p.Text.Contains(words, StringComparison.Ordinal));

    [Fact]
    public void Over_empty_land_the_cheapest_girder_carries_the_whole_line()
    {
        var viaduct = new Viaduct(new FlatLand().Build(), new Plan());

        Assert.All(viaduct.Spans, s => Assert.Equal("beam", s.Girder.Name));
        Assert.DoesNotContain(viaduct.Piers, p => p.Bad);
        Assert.Empty(viaduct.InTheWay);
    }

    [Fact]
    public void A_line_may_pass_over_a_low_shed_but_not_through_homes()
    {
        var homes = new Viaduct(new FlatLand().Building(Middle, 15, 12).Build(), new Plan());
        var shed = new Viaduct(new FlatLand().Building(Middle, 15, 4, "garage").Build(), new Plan());

        Assert.Equal([0], homes.InTheWay);
        Assert.True(Says(homes, "runs through a block of flats in Middle"));
        Assert.Empty(shed.InTheWay);
    }

    [Theory]
    [InlineData(80, "box", false)]
    [InlineData(150, "cable", false)]
    [InlineData(400, "cable", true)]
    public void A_bay_is_crossed_in_one_span_when_it_is_narrow_enough(double width, string girder, bool piersInBay)
    {
        var viaduct = new Viaduct(new FlatLand().BirdBay(3000, 3000 + width).Build(), new Plan());

        Assert.Contains(viaduct.Spans, s => s.Girder.Name == girder);
        Assert.Equal(piersInBay, viaduct.Piers.Any(p => p.Bad));
        Assert.Equal(piersInBay, Says(viaduct, "in the protected bird bay"));
    }

    [Fact]
    public void A_bend_with_no_room_for_a_wide_curve_is_a_problem()
    {
        var gentle = new Viaduct(new FlatLand().Build(), new Plan { Bends = [new(Middle.X + 300, Middle.Y)] });
        var sharp = new Viaduct(new FlatLand().Build(), new Plan { Bends = [Middle, new(Middle.X + 150, Middle.Y), new(Middle.X + 150, Middle.Y - 150)] });

        Assert.False(Says(gentle, "too tight"));
        Assert.True(Says(sharp, "too tight"));
    }

    [Fact]
    public void A_station_stands_where_there_are_homes_and_a_street()
    {
        var home = new Spot(Middle.X + 200, Middle.Y);
        var beside = new Viaduct(new FlatLand().Building(home, 60, 60).Street(new(0, Middle.Y), new(5000, Middle.Y)).Build(), new Plan());
        var noStreet = new Viaduct(new FlatLand().Building(home, 60, 60).Build(), new Plan());

        Assert.Equal(3, beside.Stations.Count);
        Assert.True(beside.Homes > 0);
        Assert.Equal(2, noStreet.Stations.Count);
        Assert.Equal(0, noStreet.Homes);
    }

    [Fact]
    public void A_higher_sea_lifts_the_line_over_water()
    {
        var site = new FlatLand().Water(Middle, 300).Build();
        var later = new Viaduct(site, new Plan().Toggle(WhatIf.Sea));

        var inWater = later.Piers.Where(p => p.InWater).ToList();
        Assert.NotEmpty(inWater);
        Assert.All(inWater, p => Assert.True(p.Top >= 10 + Rules.OverWater + Rules.SeaRise - 0.001, $"the pier at {p.Ch} ends at {p.Top}"));
    }

    [Fact]
    public void Less_money_makes_the_same_line_too_dear_sooner()
    {
        // Its long bridges make this line cost about 555 million
        var site = new FlatLand().BirdBay(2500, 3900).Build();

        Assert.False(Says(new Viaduct(site, new Plan()), "over the budget"));
        Assert.True(Says(new Viaduct(site, new Plan().Toggle(WhatIf.Budget)), "over the budget"));
        Assert.False(Says(new Viaduct(site, new Plan().Toggle(WhatIf.Budget).Toggle(WhatIf.Budget)), "over the budget"));
    }
}
