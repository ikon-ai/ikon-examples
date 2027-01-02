/// <summary>The app's own parts of the page. They are drawn in frontend-node/src/lib/place.</summary>
public static class PlaceNodes
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>What stands over one version.</summary>
    /// <param name="Lift">How much higher its stand is than usual.</param>
    public sealed record Sign(string Title, string Result, string About, double Lift);

    /// <summary>The little world of the business, once or twice.</summary>
    /// <param name="content">The picture in words.</param>
    /// <param name="onReady">The page can receive the days now.</param>
    public static void Place(this UIView view, Business business, IReadOnlyList<Sign> signs, string date, bool canPoint, string content, Func<Task> onReady, string[] style, string key, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var look = business.Look;
        view.AddNode("whatif-place", new Dictionary<string, object?>
        {
            ["look"] = JsonSerializer.Serialize(new { business.Name, business.Mode, look.Premises, look.Ground, look.Goods, look.Awning, look.Wall }, Json),
            ["sides"] = JsonSerializer.Serialize(signs, Json),
            ["money"] = MoneyOf(business),
            ["date"] = date,
            ["sold"] = "today",
            ["lostWord"] = LostWord(business.Mode),
            ["canPoint"] = canPoint,
            ["content"] = content,
            ["onReadyId"] = view.CreateAction<string>(_ => onReady(), unattended: true),
        }, key: key, style: style, file: file, line: line);
    }

    /// <summary>Every day of the season as a bar.</summary>
    public static void Season(this UIView view, WhatIfApp.Season season, int day, Func<int, Task> onDay, string[] style, string key, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("whatif-season", new Dictionary<string, object?>
        {
            ["days"] = JsonSerializer.Serialize(new
            {
                From = season.Now.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Now = season.NowResult.Days.Select(d => d.Till),
                Then = season.Then?.From == season.Now.From ? season.ThenResult?.Days.Take(season.NowResult.Days.Count).Select(d => d.Till) : null,
                Rain = string.Concat(season.NowResult.Days.Select(d => d.Weather.IsRainy ? '1' : '0')),
                ThenRain = season.ThenResult == null ? null : string.Concat(season.ThenResult.Days.Select(d => d.Weather.IsRainy ? '1' : '0')),
            }, Json),
            ["money"] = MoneyOf(season.Now),
            ["day"] = day,
            ["onDayId"] = view.CreateAction<int>(args => onDay(args.Value)),
        }, key: key, style: style, file: file, line: line);

    /// <summary>The results of many seasons, one dot for each.</summary>
    public static void Range(this UIView view, Business business, Outlook outlook, string[] style, string key, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("whatif-range", new Dictionary<string, object?>
        {
            ["now"] = JsonSerializer.Serialize(outlook.Now.Results, Json),
            ["then"] = JsonSerializer.Serialize(outlook.Then?.Results ?? [], Json),
            ["money"] = MoneyOf(business),
            ["content"] = $"Of {outlook.Now.Seasons} seasons {outlook.Now.Losing} lose money. One in ten leaves less than {business.Money.Round(outlook.Now.Low)} and one in ten more than {business.Money.Round(outlook.Now.High)}.",
        }, key: key, style: style, file: file, line: line);

    public static string LostWord(Mode mode) => mode switch { Mode.Orders => "cancelled", Mode.Classes or Mode.Stays => "found no place", _ => "walked away" };

    private static string MoneyOf(Business business) => JsonSerializer.Serialize(new { business.Money.Symbol, business.Money.Digits, business.Money.IsBefore }, Json);
}
