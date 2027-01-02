/// <summary>
/// The sample trip on the first screen: six receipts from three days in Gothenburg, written here and drawn by the page, with invented merchants.
/// One has a line that does not multiply, one is there twice, and one dinner is over the limit and has wine on it. They go through the same checks as a photographed receipt, and no model has seen them.
/// </summary>
public static class Samples
{
    public const string Prefix = "sample-";

    /// <summary>The Monday of the week before this one, so that the trip is always a recent one on working days.</summary>
    public static DateOnly Monday(DateOnly today) => today.AddDays(-(((int)today.DayOfWeek + 6) % 7) - 7);

    public static IReadOnlyList<Receipt> Trip(DateOnly today)
    {
        var monday = Monday(today);
        string Day(int offset) => Dates.Plain(monday.AddDays(offset));
        var taxi = new Reading("Taxi Västkust", "SE556071889201", Day(2), "SEK", true, Categories.Transport,
            [new ReadLine("Trip 14.2 km, airport", "1", "412.00", "412.00", "6", false)],
            "", [new ReadVat("6", "388.68", "23.32")], "412.00");

        Reading[] readings =
        [
            new("Kestrel Air", "FI29481736", Day(0), "EUR", true, Categories.Transport,
            [
                new ReadLine("Fare HEL-GOT return", "1", "189.00", "189.00", "0", false),
                new ReadLine("Seat 14C", "1", "12.00", "12.00", "0", false),
                new ReadLine("Checked bag", "1", "24.00", "24.00", "0", false),
            ],
            "", [new ReadVat("0", "225.00", "0.00")], "225.00"),

            new("Hotell Stenbron", "SE559012345601", Day(2), "SEK", false, Categories.Lodging,
            [
                new ReadLine("Single room, night", "2", "1 062.50", "2 125.00", "12", false),
            ],
            "2 125.00", [new ReadVat("12", "2 125.00", "255.00")], "2 380.00"),

            new("Östra Kök", "SE556482019301", Day(1), "SEK", true, Categories.Meals,
            [
                new ReadLine("Catch of the day", "2", "245.00", "490.00", "12", false),
                new ReadLine("Mineral water", "2", "39.00", "78.00", "12", false),
                new ReadLine("House wine, glass", "2", "115.00", "230.00", "25", true),
            ],
            "", [new ReadVat("12", "507.14", "60.86"), new ReadVat("25", "184.00", "46.00")], "798.00"),

            new("Brygga Kaffe", "SE556913340701", Day(2), "SEK", true, Categories.Meals,
            [
                new ReadLine("Cappuccino", "2", "42.00", "94.00", "12", false),
                new ReadLine("Cheese sandwich", "1", "68.00", "68.00", "12", false),
                new ReadLine("Cinnamon bun", "1", "35.00", "35.00", "12", false),
            ],
            "", [new ReadVat("12", "175.89", "21.11")], "197.00"),

            taxi,
            taxi,
        ];

        return [.. readings.Select((read, index) => new Receipt($"{Prefix}{index + 1}", read, new Dictionary<string, string>()))];
    }
}
