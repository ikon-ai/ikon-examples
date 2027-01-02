/// <summary>The wall with all the pieces of a campaign, drawn in the browser by frontend-node/src/lib/wall.</summary>
public static class WallNodes
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <param name="OnPiece">A piece was opened, or none.</param>
    /// <param name="OnRewrite">A line was written over by hand.</param>
    /// <param name="OnTaken">The files that <see cref="Wall"/> was asked for are made, or why they aren't.</param>
    public sealed record Actions(Func<PieceId?, Task> OnPiece, Func<Slot, string, Task> OnRewrite, Func<string, Task> OnTaken);

    public sealed record Rewriting(string Slot, string Text);

    /// <param name="scenes">The generated pictures of the campaign as it is now.</param>
    /// <param name="order">The files to make on this page.</param>
    /// <param name="making">The photo whose product is still being cut out, or null.</param>
    public static void Wall(this UIView view, Campaign campaign, string language, IEnumerable<Scene> scenes, Project? project, PieceId? open, ShopfrontApp.Order? order, string me, Making? making, Actions actions, string[]? style = null, string? key = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("campaign-wall", new Dictionary<string, object?>
        {
            ["photo"] = making?.Photo?.Url ?? "",
            ["campaign"] = ToScreen(campaign, campaign.CopyIn(language), scenes),
            ["others"] = order is { IsReady: true, Piece: null } ? JsonSerializer.Serialize(campaign.Copies.Select(c => new { c.Language, Words = WordsOf(c) }), Json) : "",
            ["marks"] = JsonSerializer.Serialize(Piece.All.Select(p => new { p.Id, Picks = project?.Picks.GetValueOrDefault(p.Id)?.Count ?? 0, IsMine = project?.Picks.GetValueOrDefault(p.Id)?.Contains(me) == true, Notes = project?.Notes.Count(n => n.Piece == p.Id) ?? 0 }), Json),
            ["longest"] = JsonSerializer.Serialize(Enum.GetValues<Slot>().ToDictionary(s => s.ToString(), Copy.LongestOf), Json),
            ["open"] = open?.ToString() ?? "",
            ["order"] = order is { IsReady: true } ? order.Number : 0,
            ["orderPiece"] = order?.Piece?.ToString() ?? "",
            ["content"] = InWords(campaign, campaign.CopyIn(language)),
            ["onPieceId"] = view.CreateAction<string>(args => actions.OnPiece(Enum.TryParse<PieceId>(args.Value, out var piece) ? piece : null)),
            ["onRewriteId"] = view.CreateAction<Rewriting>(args => args.Value is { } said && Enum.TryParse<Slot>(said.Slot, out var slot) ? actions.OnRewrite(slot, said.Text) : Task.CompletedTask),
            ["onTakenId"] = view.CreateAction<string>(args => actions.OnTaken(args.Value ?? ""), unattended: true),
        }, key: key, style: style, file: file, line: line);

    /// <summary>The photo while the product is lifted out of it, on a wall that is still empty.</summary>
    public static void WallInMaking(this UIView view, Making making, string[]? style = null, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("campaign-wall", new Dictionary<string, object?>
        {
            ["photo"] = making.Photo?.Url ?? "",
            ["campaign"] = making is { Product: { } product, Look: { } look }
                ? ToScreen(new Campaign(product, new Idea("", "", ""), look, [new Copy("en", new Dictionary<Slot, string>())], new Dictionary<PieceId, string>(), [], ""), new Copy("en", new Dictionary<Slot, string>()), [])
                : "",
            ["content"] = making.Words,
        }, key: key, style: style, file: file, line: line);

    private static Dictionary<string, string> WordsOf(Copy copy) => copy.Words.ToDictionary(w => w.Key.ToString(), w => w.Value);

    private static string ToScreen(Campaign campaign, Copy copy, IEnumerable<Scene> scenes) => JsonSerializer.Serialize(new
    {
        copy.Language,
        Words = WordsOf(copy),
        campaign.Price,
        Idea = campaign.Idea.Line,
        campaign.Idea.Tone,
        campaign.Look,
        Product = new
        {
            campaign.Product.Cutout.Url,
            campaign.Product.Cutout.Width,
            campaign.Product.Cutout.Height,
            Photo = campaign.Product.Photo.Url,
            PhotoWidth = campaign.Product.Photo.Width,
            PhotoHeight = campaign.Product.Photo.Height,
            campaign.Product.Box,
            campaign.Product.Foot,
            campaign.Product.Light,
            campaign.Product.Angle,
        },
        Scenes = scenes.ToDictionary(s => s.Piece.ToString(), s => new { Url = s.Small?.Url ?? "", Large = s.Large?.Url ?? "", s.FarEdge, s.NearEdge, s.IsLost }),
    }, Json);

    /// <summary>What a screen reader gets.</summary>
    private static string InWords(Campaign campaign, Copy copy) =>
        $"{copy[Slot.Name]}. The idea: {campaign.Idea.Line} {string.Join(' ', Piece.All.Select(p => $"{p.Name}: {string.Join(". ", p.Slots.Select(s => copy[s]).Where(t => t.Length > 0))}."))}";
}
