/// <summary>
/// The workshop itself, one minute at a time. The floor on the wall and every promised date come from this one
/// method: a date is this same workshop run ahead, so a machine that is down or paint that runs out shows in it.
/// </summary>
public static class Simulation
{
    /// <summary>Pieces that fit between two stations. A full one stops the station before it.</summary>
    public const int Room = 4;
    public const int ColourChange = 25;

    // More than the fullest books take at the slowest station
    private const int LongestForecast = 250 * Clock.Day;

    private static readonly ImmutableDictionary<Product, Recipe> Recipes = new Dictionary<Product, Recipe>
    {
        [Product.Stool] = new(1, 3, 2, [4, 6, 5, 5, 3]),
        [Product.Bench] = new(2, 4, 4, [6, 9, 8, 8, 5]),
        [Product.Table] = new(3, 4, 6, [8, 12, 10, 10, 6]),
    }.ToImmutableDictionary();

    public static Recipe RecipeOf(Product product) => Recipes[product];

    public static Material MaterialOf(Paint paint) => Material.Red + (int)paint;

    public static Factory Run(Factory factory, int minutes) => Run(factory, minutes, untilDone: false);

    /// <summary>When each open order will be finished. An order that lacks material has none.</summary>
    public static IReadOnlyDictionary<int, int?> Forecast(Factory factory) =>
        Run(factory, LongestForecast, untilDone: true).Orders.ToDictionary(o => o.Number, o => o.FinishedAt);

    /// <summary>What must be bought for the orders that are open, beyond the stock and what is on its way.</summary>
    public static IReadOnlyDictionary<Material, int> Short(Factory factory)
    {
        var needed = new Dictionary<Material, int>();

        foreach (var order in factory.Open)
        {
            var recipe = RecipeOf(order.Product);
            var pieces = order.Quantity - order.Started;
            Need(Material.Boards, recipe.Boards * pieces);
            Need(Material.Legs, recipe.Legs * pieces);
            Need(MaterialOf(order.Paint), recipe.Paint * pieces);
        }

        return needed
            .Select(n => (n.Key, Missing: n.Value - factory.Stock[n.Key] - factory.Deliveries.Where(d => d.Material == n.Key).Sum(d => d.Amount)))
            .Where(n => n.Missing > 0)
            .ToDictionary(n => n.Key, n => n.Missing);

        void Need(Material material, int amount) => needed[material] = needed.GetValueOrDefault(material) + amount;
    }

    private static Factory Run(Factory factory, int minutes, bool untilDone)
    {
        var now = factory.Now;
        var orders = factory.Orders.ToArray();
        var stock = factory.Stock.ToDictionary();
        var deliveries = factory.Deliveries.ToList();
        var stations = factory.Stations.Select(s => new Machine(s)).ToArray();
        var diary = factory.Diary;
        var (paintOn, lastPiece) = (factory.PaintOn, factory.LastPiece);

        for (var i = 0; i < minutes && (!untilDone || orders.Any(o => o.IsOpen)); i++)
        {
            now++;

            foreach (var delivery in deliveries.Where(d => d.ArrivesAt <= now).ToList())
            {
                stock[delivery.Material] += delivery.Amount;
                deliveries.Remove(delivery);
                diary = diary.Add(new Entry(now, $"{Names.Of(delivery.Material, delivery.Amount)} arrived"));
            }

            // From the last station to the first, so a piece moves on into the room made in the same minute
            for (var s = stations.Length - 1; s >= 0; s--)
            {
                var station = stations[s];

                if (station.BackAt > now)
                {
                    continue;
                }

                if (station.At != null && station.Left > 0)
                {
                    station.Left--;
                }

                if (station.At is { } ready && station.Left == 0)
                {
                    if (s == (int)Station.Pack)
                    {
                        var at = Array.FindIndex(orders, o => o.Number == ready.Order);
                        orders[at] = orders[at] with { Packed = orders[at].Packed + 1 };
                        station.At = null;

                        if (!orders[at].IsOpen)
                        {
                            orders[at] = orders[at] with { FinishedAt = now };
                            diary = diary.Add(new Entry(now, $"Order {ready.Order} for {orders[at].Customer} is packed"));
                        }
                    }
                    else if (stations[s + 1].Waiting.Count < Room)
                    {
                        stations[s + 1].Waiting.Add(ready);
                        station.At = null;
                    }
                }

                if (station.At == null && Next(s) is { } next)
                {
                    var order = orders.First(o => o.Number == next.Order);
                    station.At = next;
                    station.Takes = RecipeOf(order.Product).Minutes[s];

                    if (s == (int)Station.Paint && order.Paint != paintOn)
                    {
                        paintOn = order.Paint;
                        station.Takes += ColourChange;
                    }

                    station.Left = station.Takes;
                }
            }

            // Nothing on the line, nothing on its way and nothing the saw could start: the remaining orders lack material that is not coming
            if (untilDone && deliveries.Count == 0 && stations[0].BackAt <= now && stations.All(s => s.At == null && s.Waiting.Count == 0))
            {
                break;
            }
        }

        return factory with
        {
            Now = now,
            Orders = [.. orders],
            Stock = stock.ToImmutableDictionary(),
            Deliveries = [.. deliveries],
            Stations = [.. stations.Select(s => new StationState(s.At, s.Left, s.Takes, [.. s.Waiting], s.BackAt))],
            Diary = diary,
            PaintOn = paintOn,
            LastPiece = lastPiece,
        };

        Piece? Next(int s)
        {
            if (s > 0)
            {
                var waiting = stations[s].Waiting;

                if (waiting.Count == 0)
                {
                    return null;
                }

                var first = waiting[0];
                waiting.RemoveAt(0);
                return first;
            }

            // The first order with pieces left to start and everything they need. One that waits for material lets the next one pass
            for (var i = 0; i < orders.Length; i++)
            {
                var order = orders[i];
                var recipe = RecipeOf(order.Product);
                var paint = MaterialOf(order.Paint);

                if (order.Started < order.Quantity && stock[Material.Boards] >= recipe.Boards && stock[Material.Legs] >= recipe.Legs && stock[paint] >= recipe.Paint)
                {
                    stock[Material.Boards] -= recipe.Boards;
                    stock[Material.Legs] -= recipe.Legs;
                    stock[paint] -= recipe.Paint;
                    orders[i] = order with { Started = order.Started + 1 };
                    return new Piece(++lastPiece, order.Number);
                }
            }

            return null;
        }
    }

    private sealed class Machine(StationState state)
    {
        public Piece? At = state.At;
        public int Left = state.Left;
        public int Takes = state.Takes;
        public readonly List<Piece> Waiting = [.. state.Waiting];
        public readonly int BackAt = state.BackAt;
    }
}
