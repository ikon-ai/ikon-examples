/// <summary>The city, the bicycles and the small map, drawn by frontend-node/src/lib/detour. Riders move by messages (schema/), not through here.</summary>
public static class RideNode
{
    public static void CityRide(this UIView view, int me, Placement placement, IReadOnlyList<Rider> riders, Run run, City city, bool isQuiet, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode(
            "city-ride",
            new Dictionary<string, object?>
            {
                ["me"] = me,
                ["placement"] = JsonSerializer.Serialize(placement, JsonSerializerOptions.Web),
                ["riders"] = JsonSerializer.Serialize(riders, JsonSerializerOptions.Web),
                ["area"] = JsonSerializer.Serialize(Rules.AreaOf(city, run), JsonSerializerOptions.Web),
                ["found"] = JsonSerializer.Serialize(run.Found.Select(f => new { f.Rider, city.Find(f.PlaceId)!.Name, city.Find(f.PlaceId)!.X, city.Find(f.PlaceId)!.Y }), JsonSerializerOptions.Web),
                ["run"] = run.Number,
                ["isDone"] = run.IsDone,
                ["quiet"] = isQuiet,
                ["content"] = run.Clue == null ? "Riding through Helsinki" : $"Riding through Helsinki, looking for place {run.Found.Count + 1} of {run.Hunt.Clues.Count}",
            },
            file: file,
            line: line);

    /// <summary>The hunt's clock, which counts in the browser.</summary>
    /// <param name="elapsed">Seconds since the hunt began, or null before that.</param>
    public static void HuntClock(this UIView view, int run, double? elapsed, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode(
            "hunt-clock",
            new Dictionary<string, object?> { ["run"] = run, ["elapsed"] = elapsed },
            file: file,
            line: line);
}
