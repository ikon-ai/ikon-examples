/// <summary>What people and agents may change in the books. Each rule takes a factory and gives the next one, or says why not.</summary>
public static class Rules
{
    public const int LargestOrder = 500;
    public const int LongestCustomer = 40;
    public const int LongestSentence = 160;
    public const int MostOpenOrders = 12;
    public const int LongestRepair = 5 * Clock.Day;
    public const int DeliveryTime = Clock.Day / 2;
    private const int DiaryKept = 40;
    private const int FinishedKept = 4;

    public static Factory Opening { get; } = Simulation.Run(
        new Factory(
            0,
            [
                new Order(101, "Café Linden", Product.Stool, Paint.Red, 40, Clock.Day),
                new Order(102, "Hotel Marea", Product.Bench, Paint.Blue, 18, 2 * Clock.Day),
                new Order(103, "Osk Library", Product.Stool, Paint.Yellow, 60, 3 * Clock.Day),
                new Order(104, "Bar Tuuli", Product.Table, Paint.Red, 12, 3 * Clock.Day),
                new Order(105, "Studio Nord", Product.Stool, Paint.Black, 30, 5 * Clock.Day),
            ],
            [.. Enum.GetValues<Station>().Select(_ => StationState.Empty)],
            new Dictionary<Material, int> { [Material.Boards] = 260, [Material.Legs] = 640, [Material.Red] = 200, [Material.Yellow] = 140, [Material.Blue] = 90, [Material.Green] = 60, [Material.Black] = 40 }.ToImmutableDictionary(),
            [], [], LastNumber: 105),
        75);

    /// <summary>
    /// What the opening workshop lacks for its orders, which its ready-made plan buys. No model is asked for that
    /// plan, so opening a new workshop costs nothing.
    /// </summary>
    public static IReadOnlyList<(Material Material, int Amount)> OpeningPurchases { get; } = [.. Simulation.Short(Opening).OrderBy(m => m.Key).Select(m => (m.Key, m.Value))];

    /// <summary>The running order that, with those purchases, makes the opening workshop least late. Empty when the one it has is as good.</summary>
    public static IReadOnlyList<int> OpeningSequence { get; } = BestSequence(OpeningPurchases.Aggregate(Opening, (f, p) => Buy(f, p.Material, p.Amount)));

    private static IReadOnlyList<int> BestSequence(Factory factory)
    {
        var best = Orderings([.. factory.Open.Select(o => o.Number)]).MinBy(sequence => Lateness(Sequence(factory, sequence)))!;
        return Lateness(Sequence(factory, best)) < Lateness(factory) ? best : [];
    }

    private static IEnumerable<ImmutableList<int>> Orderings(ImmutableList<int> numbers) =>
        numbers.Count <= 1 ? [numbers] : numbers.SelectMany(first => Orderings(numbers.Remove(first)).Select(rest => rest.Insert(0, first)));

    public static string? WhyNotOrder(Factory factory, string customer, int quantity) =>
        Clean(customer).Length == 0 ? "Say who the order is for."
        : quantity is < 1 or > LargestOrder ? $"An order has 1 to {LargestOrder} pieces."
        : factory.Open.Count() >= MostOpenOrders ? $"The books are full with {MostOpenOrders} open orders."
        : null;

    /// <summary>
    /// What a moderation model's answer means. An answer that names no category says nothing about the words, and neither
    /// does a score that is not a number, so both count as not checked and never as a pass.
    /// </summary>
    /// <returns>True when the words are fit to show, false when they are not, and null when the answer says nothing.</returns>
    public static bool? IsFit(IEnumerable<(bool IsFlagged, double Score)> categories)
    {
        var found = categories.ToList();

        if (found.Any(c => c.IsFlagged))
        {
            return false;
        }

        return found.Count == 0 || found.Any(c => double.IsNaN(c.Score)) ? null : true;
    }

    /// <summary>What two checks of the same words say together: refused when either refuses, and not checked when either did not work.</summary>
    public static bool? Both(bool? first, bool? second) => first == false || second == false ? false : first == null || second == null ? null : true;

    /// <param name="isFit">What the check of the name said, or null when it did not work.</param>
    /// <returns>Why a customer's name is not written into the books, or null.</returns>
    public static string? WhyNotName(bool? isFit) => isFit switch
    {
        true => null,
        false => "That name can't go on the books. Ask for another name.",
        null => "The name couldn't be checked just now, so the order was not written. Ask the person to try again in a moment.",
    };

    /// <summary>
    /// What a plan says on the screens. A sentence that a model wrote is used only when its check passed. Otherwise the
    /// plan says in the app's own words what it does, with names that were checked when their orders were taken.
    /// </summary>
    public static string Sentence(string written, bool? isFit, Factory factory, IReadOnlyList<int> sequence, IReadOnlyList<string> purchases)
    {
        var words = Clean(written, LongestSentence);

        if (isFit == true && words.Length > 0)
        {
            return words;
        }

        var first = sequence.Select(factory.Find).OfType<Order>().Select(o => o.Customer).Distinct().Take(3).ToList();
        string[] parts = [first.Count > 0 ? $"Make the orders for {string.Join(", ", first)} first" : "", purchases.Count > 0 ? $"{(first.Count > 0 ? "buy" : "Buy")} {string.Join(", ", purchases)}" : ""];
        return string.Join(" and ", parts.Where(p => p.Length > 0));
    }

    /// <param name="days">Working days from today. 0 is the end of today.</param>
    public static Factory Take(Factory factory, string customer, Product product, Paint paint, int quantity, int days)
    {
        Refuse(WhyNotOrder(factory, customer, quantity));
        var order = new Order(factory.LastNumber + 1, Clean(customer), product, paint, quantity, Clock.EndOf(factory.Now, Math.Clamp(days, 0, 60)));
        return Note(factory with { Orders = factory.Orders.Add(order), LastNumber = order.Number }, $"Order {order.Number}: {Names.Of(order)} for {order.Customer}");
    }

    /// <summary>Puts the open orders in this order. Those left out keep their places after them.</summary>
    public static Factory Sequence(Factory factory, IReadOnlyList<int> numbers)
    {
        Refuse(numbers.FirstOrDefault(n => factory.Find(n) is not { IsOpen: true }) is var missing and not 0 ? $"There is no open order {missing}." : null);
        var first = numbers.Distinct().Select(n => factory.Find(n)!).ToList();
        return Note(factory with { Orders = [.. factory.Orders.Where(o => !o.IsOpen), .. first, .. factory.Open.Where(o => !first.Contains(o))] }, $"Orders now run as: {string.Join(", ", first.Select(o => $"{o.Customer} ({o.Number})"))}");
    }

    /// <summary>Changes how many or by when. Pieces that have gone to the saw are made in any case.</summary>
    public static Factory Change(Factory factory, int number, int? quantity, int? days)
    {
        var order = OpenOrder(factory, number);
        Refuse(quantity is < 1 or > LargestOrder ? $"An order has 1 to {LargestOrder} pieces." : null);
        var changed = Settle(order with { Quantity = Math.Max(quantity ?? order.Quantity, order.Started), Due = days is { } d ? Clock.EndOf(factory.Now, Math.Clamp(d, 0, 60)) : order.Due }, factory.Now);
        return Note(factory with { Orders = factory.Orders.Replace(order, changed) }, $"Order {number} for {order.Customer} is now {Names.Of(changed)} by {Clock.Text(changed.Due)}");
    }

    /// <summary>Takes an order off the books. Pieces that have gone to the saw stay as a smaller order.</summary>
    public static Factory Cancel(Factory factory, int number)
    {
        var order = OpenOrder(factory, number);
        return Note(factory with { Orders = Without(factory.Orders, order, factory.Now) }, order.Started == 0 ? $"Order {number} for {order.Customer} was cancelled" : $"Order {number} for {order.Customer} was cancelled. The {order.Started} pieces already started will be finished");
    }

    public static Factory Break(Factory factory, Station station, int minutes)
    {
        Refuse(minutes is < 1 or > LongestRepair ? "Say how long the repair takes, up to five days." : null);
        return Note(BackAt(factory, station, factory.Now + minutes), $"{Names.Of(station)} is down for {Clock.Length(minutes)}");
    }

    public static Factory Fix(Factory factory, Station station)
    {
        Refuse(factory.IsDown(station) ? null : $"{Names.Of(station)} is running already.");
        return Note(BackAt(factory, station, 0), $"{Names.Of(station)} runs again");
    }

    /// <summary>Sets the stock to what somebody counted on the shelf.</summary>
    public static Factory Count(Factory factory, Material material, int amount)
    {
        Refuse(amount is < 0 or > 100000 ? "That is not an amount." : null);
        return Note(factory with { Stock = factory.Stock.SetItem(material, amount) }, $"Counted {Names.Of(material, amount)}");
    }

    public static Factory Buy(Factory factory, Material material, int amount)
    {
        Refuse(amount is < 1 or > 5000 ? "One purchase can be up to 5000 boards or legs, or 500 litres of paint." : null);
        var delivery = new Delivery(factory.LastDelivery + 1, material, amount, factory.Now + DeliveryTime);
        return Note(factory with { Deliveries = factory.Deliveries.Add(delivery), LastDelivery = delivery.Id }, $"Bought {Names.Of(material, amount)}, arriving {Clock.Text(delivery.ArrivesAt)}");
    }

    /// <summary>
    /// Puts back what a change wrote, with the workshop having gone on since. What has been made stays made, what has
    /// arrived stays on the shelf, and only what the change itself touched is set back.
    /// </summary>
    public static Factory Undo(Factory factory, Factory before, Factory after)
    {
        var orders = factory.Orders;

        foreach (var added in after.Orders.Where(o => before.Find(o.Number) == null))
        {
            if (orders.Find(o => o.Number == added.Number) is { IsOpen: true } order)
            {
                orders = Without(orders, order, factory.Now);
            }
        }

        foreach (var was in before.Orders)
        {
            var changed = after.Find(was.Number);
            var at = orders.FindIndex(o => o.Number == was.Number);

            if (changed == null)
            {
                orders = orders.Add(was);
            }
            else if (at >= 0 && (changed.Quantity, changed.Due) != (was.Quantity, was.Due))
            {
                orders = orders.SetItem(at, Settle(orders[at] with { Quantity = Math.Max(was.Quantity, orders[at].Started), Due = was.Due }, factory.Now));
            }
        }

        if (!before.Orders.Select(o => o.Number).SequenceEqual(after.Orders.Select(o => o.Number)))
        {
            var places = before.Orders.Select(o => o.Number).ToList();
            orders = [.. orders.OrderBy(o => places.IndexOf(o.Number) is var place and >= 0 ? place : int.MaxValue)];
        }

        var stock = factory.Stock;

        foreach (var (material, amount) in before.Stock.Where(s => after.Stock[s.Key] != s.Value))
        {
            stock = stock.SetItem(material, Math.Max(0, stock[material] + amount - after.Stock[material]));
        }

        return Note(factory with
        {
            Orders = orders,
            Stock = stock,
            Deliveries = factory.Deliveries.RemoveAll(d => d.Id > before.LastDelivery && d.Id <= after.LastDelivery),
            Stations = [.. factory.Stations.Select((s, i) => before.Stations[i].BackAt == after.Stations[i].BackAt ? s : s with { BackAt = before.Stations[i].BackAt })],
        }, "The last change was undone");
    }

    /// <summary>Removes old diary entries and orders finished long ago.</summary>
    public static Factory Tidy(Factory factory)
    {
        var finished = factory.Orders.Where(o => !o.IsOpen).OrderByDescending(o => o.FinishedAt).Skip(FinishedKept).ToList();
        return finished.Count == 0 && factory.Diary.Count <= DiaryKept ? factory : factory with { Orders = factory.Orders.RemoveRange(finished), Diary = [.. factory.Diary.TakeLast(DiaryKept)] };
    }

    /// <summary>Minutes late, all open orders together. An order that can't be finished counts as many days.</summary>
    public static int Lateness(Factory factory) => LateOrders(factory).Minutes;

    public static Late LateOrders(Factory factory)
    {
        var ready = Simulation.Forecast(factory);
        var late = factory.Open.Select(o => LateBy(o, ready[o.Number]) ?? 20 * Clock.Day).Where(minutes => minutes > 0).ToList();
        return new Late(late.Count, late.Sum());
    }

    /// <returns>Minutes late, 0 when in time, or null when it can't be finished.</returns>
    public static int? LateBy(Order order, int? ready) => ready is { } at ? Math.Max(0, at - order.Due) : null;

    public static string Clean(string? text, int longest = LongestCustomer)
    {
        var words = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return words.Length <= longest ? words : words[..(char.IsHighSurrogate(words[longest - 1]) ? longest - 1 : longest)].TrimEnd();
    }

    private static Order OpenOrder(Factory factory, int number)
    {
        var order = factory.Find(number);
        Refuse(order is { IsOpen: true } ? null : $"There is no open order {number}.");
        return order!;
    }

    private static ImmutableList<Order> Without(ImmutableList<Order> orders, Order order, int now) =>
        order.Started == 0 ? orders.Remove(order) : orders.Replace(order, Settle(order with { Quantity = order.Started }, now));

    // An order that shrinks to what is packed already is finished then
    private static Order Settle(Order order, int now) => order.IsOpen ? order with { FinishedAt = null } : order with { FinishedAt = order.FinishedAt ?? now };

    private static Factory BackAt(Factory factory, Station station, int minute) =>
        factory with { Stations = factory.Stations.SetItem((int)station, factory.Stations[(int)station] with { BackAt = minute }) };

    private static Factory Note(Factory factory, string text) => factory with { Diary = factory.Diary.Add(new Entry(factory.Now, text)) };

    private static void Refuse(string? reason)
    {
        if (reason != null)
        {
            throw new RefusedException(reason);
        }
    }
}

/// <param name="Orders">Orders that will be late.</param>
/// <param name="Minutes">Minutes late, all of them together.</param>
public readonly record struct Late(int Orders, int Minutes);

/// <summary>The books can't be changed like that. The message is for the person.</summary>
public sealed class RefusedException(string reason) : Exception(reason);

public static class Names
{
    public static string Of(Station station) => station switch
    {
        Station.Paint => "The paint booth",
        Station.Pack => "Packing",
        _ => $"The {station.ToString().ToLowerInvariant()}",
    };

    public static string Of(Material material, int amount) => material switch
    {
        Material.Boards => amount == 1 ? "1 board" : $"{amount} boards",
        Material.Legs => amount == 1 ? "1 leg" : $"{amount} legs",
        _ => $"{Litres(amount)} l of {material.ToString().ToLowerInvariant()} paint",
    };

    public static string Of(Order order) => $"{order.Quantity} {order.Paint.ToString().ToLowerInvariant()} {(order.Quantity == 1 ? order.Product.ToString() : Plural(order.Product)).ToLowerInvariant()}";

    public static string Plural(Product product) => product == Product.Bench ? "Benches" : $"{product}s";

    private static string Litres(int decilitres) => (decilitres / 10.0).ToString("0.#", CultureInfo.InvariantCulture);
}
