/// <summary>What the browser sends while the start is dragged and when it is let go.</summary>
public sealed class PlaceData
{
    [JsonPropertyName("lat")]
    public double Lat { get; set; }

    [JsonPropertyName("lon")]
    public double Lon { get; set; }

    [JsonPropertyName("done")]
    public bool Done { get; set; }
}

/// <summary>The map, drawn in the browser by frontend-node/src/lib/reach. The browser loads the timetable itself from public/city.</summary>
public static class ReachNodes
{
    private const ushort Unreached = ushort.MaxValue;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <param name="answer">How far you get, from <see cref="ToAnswer"/>.</param>
    /// <param name="network">What runs otherwise than in the real timetable, from <see cref="ToNetwork"/>.</param>
    public static void ReachMap(
        this UIView view,
        string answer,
        string network,
        Func<PlaceData, Task> onPlace,
        string[]? style = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "reach-map",
            new Dictionary<string, object?>
            {
                ["answer"] = answer,
                ["network"] = network,
                ["placeId"] = view.CreateAction<PlaceData>(args => onPlace(args.Value)),
            },
            style: style,
            file: file,
            line: lineNumber);

    /// <param name="moving">The person is still dragging, so the map shows the whole area at once.</param>
    public static string ToAnswer(Trip trip, int[] today, int[]? now, bool moving) => JsonSerializer.Serialize(new
    {
        trip.Lat,
        trip.Lon,
        start = trip.Start,
        limit = trip.Minutes * 60,
        today = Pack(today),
        now = now == null ? null : Pack(now),
        metresPerSecond = Timetable.MetresPerSecond,
        longestWalk = Timetable.LongestWalk,
        moving,
    }, Json);

    public static string ToNetwork(Timetable timetable) => JsonSerializer.Serialize(new { timetable.Gone, timetable.Extras }, Json);

    // Seconds to each stop as 16 bits each, because there are 8,000 stops and the start moves under the finger
    private static string Pack(int[] seconds)
    {
        var bytes = new byte[seconds.Length * 2];

        for (var i = 0; i < seconds.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2 * i), seconds[i] == Timetable.Never ? Unreached : (ushort)seconds[i]);
        }

        return Convert.ToBase64String(bytes);
    }
}
