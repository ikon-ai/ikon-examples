/// <summary>
/// The programme that plays when a studio opens: a quarterly report of a company that does not exist, and two hosts who talk it through.
/// Its lines were written beforehand, and the tests hold every one of them to the passages of its segment, as a model's turn is held.
/// </summary>
public static class Sample
{
    public const string Title = "Quillhaven Logistics: third-quarter report";

    public const string Text = """
        Quillhaven Logistics third-quarter report. Revenue for the quarter was 48.2 million euros, up 6 percent on the same quarter a year earlier. Operating profit fell to 3.1 million euros from 4.0 million, as costs rose faster than sales.

        Parcel volume grew 11 percent to 9.4 million parcels. Most of the growth came from two large retail customers who moved their home deliveries to Quillhaven in the spring. Revenue per parcel fell 4 percent, because the new contracts were priced below the company's average.

        Costs were the main pressure. Fuel cost 14 percent more than a year earlier, and driver pay rose 9 percent after the new wage agreement took effect in July. Together, fuel and pay account for 61 percent of operating costs.

        The new sorting centre in Tarnholt opened in August, six weeks later than planned. Start-up costs of 1.2 million euros were charged to the quarter. Management expects the centre to cut the handling cost of each parcel by 8 percent once it runs at full capacity, which is planned for the second quarter of next year.

        On-time delivery was 93.5 percent, down from 95.1 percent. The company attributes the decline to the move to Tarnholt and to a shortage of drivers in September. Customer complaints rose 18 percent.

        Net debt stood at 22 million euros at the end of September, against 17 million euros at the start of the year. The increase paid for the sorting centre and for 40 electric vans. The board proposes no interim dividend.

        Outlook. Management keeps its forecast for full-year revenue of 190 to 195 million euros, and lowers its forecast for operating profit to 12 to 13 million euros from 14 to 15 million. The forecast assumes that fuel prices stay at the level of September. It does not include any effect of the contract talks with the company's largest customer, which end in December.
        """;

    public static Source Source { get; } = new(Title, "", Sources.Split(Text).Passages);

    public static IReadOnlyList<Segment> Order { get; } =
    [
        new("Sales up, profit down", 55, [1, 2]),
        new("Fuel and pay", 45, [3]),
        new("The sorting centre", 55, [4, 5]),
        new("Debt and outlook", 55, [6, 7]),
    ];

    private static Scripted N(string words) => new(Host.Explainer, words);

    private static Scripted F(string words) => new(Host.Doubter, words);

    public static IReadOnlyList<IReadOnlyList<Scripted>> Script { get; } =
    [
        [
            N("Quillhaven sold more and earned less. Revenue was 48.2 million euros, up 6 percent, but operating profit fell from 4.0 million to 3.1 million."),
            F("Hang on. More parcels, more revenue, less profit. How does a delivery company grow 11 percent in volume and end up with less?"),
            N("Partly price. Two large retail customers moved their home deliveries over, on contracts priced below the average. So revenue per parcel fell 4 percent."),
            F("So they bought the growth. That can be sensible, if the costs behave."),
            N("And that is exactly where the quarter went wrong. Costs rose faster than sales."),
        ],
        [
            F("Which costs? Give me the ones that matter."),
            N("Fuel and pay. Fuel cost 14 percent more than a year earlier, and driver pay rose 9 percent after a new wage agreement took effect in July."),
            F("Are those two big enough to move the whole result?"),
            N("Yes. Together they account for 61 percent of operating costs. When well over half of your costs jump like that, a modest rise in revenue does not cover it."),
            F("What I can't see here is whether the fuel price is fixed in advance. The document doesn't say."),
            N("No, it doesn't. That is a fair gap to notice."),
        ],
        [
            N("Then there is Tarnholt, the new sorting centre. It opened in August, six weeks later than planned, and start-up costs of 1.2 million euros landed in this quarter."),
            F("A one-off, then. What do they get for it?"),
            N("Management expects it to cut the handling cost of each parcel by 8 percent, but only at full capacity, which is planned for the second quarter of next year."),
            F("And meanwhile the service got worse. On-time delivery slipped from 95.1 percent to 93.5, and complaints rose 18 percent."),
            N("The company blames the move to Tarnholt and a shortage of drivers in September. Whether customers accept that explanation, the report can't tell us."),
        ],
        [
            F("Who paid for all this?"),
            N("Borrowing. Net debt was 22 million euros at the end of September, up from 17 million at the start of the year. It paid for the centre and 40 electric vans."),
            F("And no interim dividend, I see. What do they promise for the full year?"),
            N("Revenue of 190 to 195 million euros, unchanged. But the profit forecast comes down, to 12 to 13 million from 14 to 15 million."),
            F("With one large thing left out. The talks with their largest customer end in December, and the forecast ignores them."),
            N("Which is the line I would read twice. Break in and ask us anything about it."),
        ],
    ];
}
