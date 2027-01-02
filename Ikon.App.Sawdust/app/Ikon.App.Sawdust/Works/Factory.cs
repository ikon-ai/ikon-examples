public enum Product
{
    Stool,
    Bench,
    Table,
}

public enum Paint
{
    Red,
    Yellow,
    Blue,
    Green,
    Black,
}

/// <summary>The machines, in the order a piece passes them.</summary>
public enum Station
{
    Saw,
    Lathe,
    Press,
    Paint,
    Pack,
}

public enum Material
{
    Boards,
    Legs,
    Red,
    Yellow,
    Blue,
    Green,
    Black,
}

/// <param name="Boards">Boards of birch for one piece.</param>
/// <param name="Paint">Decilitres of paint for one piece.</param>
/// <param name="Minutes">Minutes for one piece at each station.</param>
public sealed record Recipe(int Boards, int Legs, int Paint, ImmutableArray<int> Minutes);

/// <param name="Due">The factory minute it must be packed by.</param>
/// <param name="Started">Pieces that have gone to the saw.</param>
/// <param name="Packed">Pieces that are finished.</param>
/// <param name="FinishedAt">When the last piece was packed, or null.</param>
public sealed record Order(int Number, string Customer, Product Product, Paint Paint, int Quantity, int Due, int Started = 0, int Packed = 0, int? FinishedAt = null)
{
    public bool IsOpen => Packed < Quantity;
}

public sealed record Piece(int Id, int Order);

/// <param name="At">The piece in the machine.</param>
/// <param name="Left">Minutes until that piece is ready. Zero means that it waits for room at the next station.</param>
/// <param name="Takes">Minutes the piece takes in all.</param>
/// <param name="BackAt">The factory minute the station runs again, when it is down.</param>
public sealed record StationState(Piece? At, int Left, int Takes, ImmutableList<Piece> Waiting, int BackAt = 0)
{
    public static StationState Empty { get; } = new(null, 0, 0, []);
}

public sealed record Delivery(int Id, Material Material, int Amount, int ArrivesAt);

/// <summary>Something that happened, for people to read.</summary>
public sealed record Entry(int At, string Text);

/// <summary>The books and the floor at one moment. Everything the app shows or says is worked out from this.</summary>
/// <param name="Now">Factory minutes since the first morning. A working day has <see cref="Clock.Day"/> of them.</param>
/// <param name="Orders">In the order they go to the saw.</param>
/// <param name="Stock">By material: pieces, and decilitres for paint.</param>
/// <param name="PaintOn">The colour in the paint booth.</param>
public sealed record Factory(
    int Now,
    ImmutableList<Order> Orders,
    ImmutableArray<StationState> Stations,
    ImmutableDictionary<Material, int> Stock,
    ImmutableList<Delivery> Deliveries,
    ImmutableList<Entry> Diary,
    Paint PaintOn = Paint.Red,
    int LastPiece = 0,
    int LastNumber = 0,
    int LastDelivery = 0)
{
    public Order? Find(int number) => Orders.FirstOrDefault(o => o.Number == number);

    public IEnumerable<Order> Open => Orders.Where(o => o.IsOpen);

    public bool IsDown(Station station) => Stations[(int)station].BackAt > Now;
}

/// <summary>Working time: Monday to Friday, eight to four.</summary>
public static class Clock
{
    public const int Day = 480;
    private const int Opens = 8 * 60;
    private static readonly string[] Names = ["Mon", "Tue", "Wed", "Thu", "Fri"];

    public static string DayName(int minute) => Names[minute / Day % Names.Length];

    /// <summary>"Thu 11:20". The end of a day is 16:00 of that day and not 8:00 of the next.</summary>
    public static string Text(int minute)
    {
        var isEvening = minute > 0 && minute % Day == 0;
        var time = Opens + (isEvening ? Day : minute % Day);
        return $"{DayName(isEvening ? minute - 1 : minute)} {time / 60}:{time % 60:00}";
    }

    public static string Length(int minutes) => minutes switch
    {
        < 60 => $"{minutes} min",
        < Day => $"{Math.Round(minutes / 60.0)} h",
        _ => $"{Math.Round(minutes / (double)Day, 1).ToString(CultureInfo.InvariantCulture)} days",
    };

    /// <summary>The end of the working day that is some days from now.</summary>
    public static int EndOf(int now, int days) => (now / Day + days + 1) * Day;
}
