public class WorksTest
{
    private static readonly Factory Bare = new(
        0, [], [.. Enum.GetValues<Station>().Select(_ => StationState.Empty)],
        Enum.GetValues<Material>().ToImmutableDictionary(m => m, _ => 1000), [], []);

    private static Factory With(params (Paint Paint, int Quantity, int Days)[] orders) =>
        orders.Aggregate(Bare, (f, o) => Rules.Take(f, "Somebody", Product.Stool, o.Paint, o.Quantity, o.Days));

    private static int OnTheFloor(Factory factory, int order) =>
        factory.Stations.Sum(s => (s.At?.Order == order ? 1 : 0) + s.Waiting.Count(p => p.Order == order));

    [Fact]
    public void Run_NoPieceIsLostOrMadeTwice()
    {
        var factory = Rules.Opening;

        for (var i = 0; i < 40; i++)
        {
            factory = Simulation.Run(factory, 37);
            Assert.All(factory.Orders, o => Assert.Equal(o.Started, o.Packed + OnTheFloor(factory, o.Number)));
            Assert.All(factory.Stations, s => Assert.InRange(s.Waiting.Count, 0, Simulation.Room));
            Assert.All(factory.Stock.Values, amount => Assert.True(amount >= 0));
        }
    }

    [Fact]
    public void Forecast_IsWhenTheOrderIsReallyFinished()
    {
        var factory = Rules.Opening;
        var ready = Simulation.Forecast(factory);
        var later = Simulation.Run(factory, ready.Values.Max()!.Value - factory.Now + 5 * Clock.Day);

        Assert.All(later.Orders, o => Assert.Equal(ready[o.Number], o.FinishedAt));
    }

    [Fact]
    public void Forecast_FullestBooksWithMaterial_EveryOrderHasADate()
    {
        var stocked = Bare with { Stock = Bare.Stock.ToImmutableDictionary(s => s.Key, _ => 100_000) };
        var full = Enumerable.Range(0, Rules.MostOpenOrders).Aggregate(stocked, (f, i) => Rules.Take(f, "Somebody", Product.Table, (Paint)(i % 5), Rules.LargestOrder, 5));

        Assert.All(Simulation.Forecast(full).Values, ready => Assert.NotNull(ready));
    }

    [Fact]
    public void Changes_SomebodyElseChangedInTheMiddle_CannotBeUndone()
    {
        var (mine, theirs) = (Guid.NewGuid(), Guid.NewGuid());
        var first = Changes.Next(null, mine, isFirst: true, Bare, Bare);

        Assert.Equal(2, Changes.Next(first, mine, isFirst: false, Bare, Bare)!.Steps.Count);

        var between = Changes.Next(first, theirs, isFirst: true, Bare, Bare);
        Assert.Null(Changes.Next(between, mine, isFirst: false, Bare, Bare));
    }

    [Fact]
    public void Run_OneMinuteAtATime_IsTheSameAsAllAtOnce()
    {
        var inSteps = Enumerable.Range(0, 300).Aggregate(Rules.Opening, (f, _) => Simulation.Run(f, 1));
        var atOnce = Simulation.Run(Rules.Opening, 300);

        Assert.Equal(atOnce.Orders, inSteps.Orders);
        Assert.Equal(atOnce.LastPiece, inSteps.LastPiece);
    }

    [Fact]
    public void Run_ChangingColour_TakesTime()
    {
        var one = Simulation.Forecast(With((Paint.Red, 20, 1), (Paint.Red, 20, 1)));
        var two = Simulation.Forecast(With((Paint.Red, 20, 1), (Paint.Blue, 20, 1)));

        Assert.True(two[2] > one[2]);
        Assert.Equal(one[1], two[1]);
    }

    [Fact]
    public void Break_DelaysByAboutTheRepair_AndFixPutsItBack()
    {
        var factory = Simulation.Run(With((Paint.Red, 40, 1)), 60);
        var ready = Simulation.Forecast(factory)[1]!.Value;
        var broken = Rules.Break(factory, Station.Lathe, 120);

        Assert.True(broken.IsDown(Station.Lathe));
        Assert.InRange(Simulation.Forecast(broken)[1]!.Value - ready, 110, 121);
        Assert.Equal(ready, Simulation.Forecast(Rules.Fix(broken, Station.Lathe))[1]);
    }

    [Fact]
    public void Run_OrderWithoutPaint_LetsTheNextOnePass_UntilADeliveryComes()
    {
        var factory = With((Paint.Green, 10, 1), (Paint.Red, 10, 1));
        factory = factory with { Stock = factory.Stock.SetItem(Material.Green, 6) };
        var ready = Simulation.Forecast(factory);

        Assert.Null(ready[1]);
        Assert.NotNull(ready[2]);
        Assert.Equal(14, Simulation.Short(factory)[Material.Green]);

        var bought = Rules.Buy(factory, Material.Green, 14);
        Assert.Empty(Simulation.Short(bought));
        Assert.True(Simulation.Forecast(bought)[1] > factory.Now + Rules.DeliveryTime);
    }

    [Fact]
    public void Sequence_PutsAnUrgentOrderFirst()
    {
        var factory = With((Paint.Red, 80, 5), (Paint.Red, 20, 0));
        Assert.True(Rules.Lateness(factory) > 0);

        var better = Rules.Sequence(factory, [2]);
        Assert.Equal([2, 1], better.Orders.Select(o => o.Number));
        Assert.Equal(0, Rules.Lateness(better));
        Assert.Throws<RefusedException>(() => Rules.Sequence(factory, [9]));
    }

    [Fact]
    public void Cancel_KeepsPiecesThatHaveBeenStarted()
    {
        var factory = Simulation.Run(With((Paint.Red, 40, 1), (Paint.Red, 10, 1)), 30);
        var started = factory.Find(1)!.Started;
        Assert.True(started > 0);

        factory = Rules.Cancel(Rules.Cancel(factory, 1), 2);
        Assert.Equal(started, factory.Find(1)!.Quantity);
        Assert.Null(factory.Find(2));
        Assert.NotNull(Simulation.Forecast(factory)[1]);
    }

    [Fact]
    public void Undo_AfterTheWorkshopHasGoneOn_KeepsWhatWasMade()
    {
        var before = Simulation.Run(With((Paint.Red, 40, 1), (Paint.Blue, 10, 1)), 30);
        var after = Rules.Take(Rules.Sequence(before, [2, 1]), "New", Product.Stool, Paint.Black, 5, 2);
        var later = Simulation.Run(after, 20);
        var undone = Rules.Undo(later, before, after);

        Assert.Equal([1, 2], undone.Orders.Select(o => o.Number));
        Assert.Equal(later.Find(2)!.Started, undone.Find(2)!.Started);
        Assert.Equal(later.Now, undone.Now);
        Assert.All(undone.Orders, o => Assert.Equal(o.Started, o.Packed + OnTheFloor(undone, o.Number)));
    }

    [Fact]
    public void Undo_OfEachChange_GivesTheSameDatesAsBefore()
    {
        var before = Simulation.Run(With((Paint.Red, 40, 1), (Paint.Blue, 10, 1)), 30);
        Func<Factory, Factory>[] changes =
        [
            f => Rules.Take(f, "New", Product.Table, Paint.Green, 5, 2),
            f => Rules.Cancel(f, 2),
            f => Rules.Change(f, 1, 90, 4),
            f => Rules.Sequence(f, [2, 1]),
            f => Rules.Break(f, Station.Press, 200),
            f => Rules.Count(f, Material.Red, 3),
            f => Rules.Buy(f, Material.Legs, 50),
        ];

        Assert.All(changes, change =>
        {
            var after = change(before);
            var undone = Rules.Undo(after, before, after);
            Assert.Equal(before.Orders, undone.Orders);
            Assert.Equal(before.Deliveries, undone.Deliveries);
            Assert.Equal(before.Stock.OrderBy(s => s.Key), undone.Stock.OrderBy(s => s.Key));
            Assert.Equal(Simulation.Forecast(before), Simulation.Forecast(undone));
        });
    }

    [Theory]
    [InlineData(0, "Mon 8:00")]
    [InlineData(200, "Mon 11:20")]
    [InlineData(480, "Mon 16:00")]
    [InlineData(481, "Tue 8:01")]
    [InlineData(2400, "Fri 16:00")]
    [InlineData(2410, "Mon 8:10")]
    public void Clock_ReadsAsWorkingTime(int minute, string text) => Assert.Equal(text, Clock.Text(minute));
}
