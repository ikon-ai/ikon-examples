/// <summary>
/// One change to a campaign, made of only the parts that change. A part that is null or empty stays as it is. The change is applied to the campaign
/// as it is when the change is ready, so that somebody else's edit in the meantime isn't lost.
/// </summary>
/// <param name="Slots">The words that may change in the languages the campaign has.</param>
/// <param name="Rewritten">New words for those languages. Only <paramref name="Slots"/> are taken from them.</param>
/// <param name="Added">Copies in new languages.</param>
public sealed record Change(
    string Name,
    Idea? Idea = null,
    Look? Look = null,
    IReadOnlyList<Slot>? Slots = null,
    IReadOnlyList<Copy>? Rewritten = null,
    IReadOnlyList<Copy>? Added = null,
    IReadOnlyList<string>? Dropped = null,
    IReadOnlyDictionary<PieceId, string>? Scenes = null,
    IReadOnlyList<string>? Facts = null,
    string Price = "")
{
    public const int MostFacts = 16;

    /// <param name="since">The campaign as it was when the change began. A line that somebody has written since then stays theirs.</param>
    public Campaign Apply(Campaign to, Campaign? since = null)
    {
        var copies = to.Copies.Select(c => Rewritten?.FirstOrDefault(r => r.Language == c.Language) is { } fresh ? c.With(fresh, Free(c)) : c).ToList();
        copies.AddRange((Added ?? []).Where(a => copies.All(c => c.Language != a.Language)));

        // A campaign has at least one language, whatever was asked
        if (copies.Where(c => Dropped?.Contains(c.Language) != true).ToList() is { Count: > 0 } left)
        {
            copies = left;
        }

        return to with
        {
            Idea = Idea ?? to.Idea,
            Look = Look ?? to.Look,
            Copies = [.. copies.Take(Languages.MostInCampaign)],
            Scenes = Scenes == null ? to.Scenes : new Dictionary<PieceId, string>(to.Scenes.Where(s => !Scenes.ContainsKey(s.Key)).Concat(Scenes)),
            Told = Facts == null ? to.Told : [.. to.Told.Concat(Facts).Distinct().TakeLast(MostFacts)],
            Price = Price.Length > 0 ? Price : to.Price,
        };

        IReadOnlyCollection<Slot> Free(Copy copy) =>
            since?.Copies.FirstOrDefault(c => c.Language == copy.Language) is { } then ? [.. (Slots ?? []).Where(s => copy[s] == then[s])] : Slots ?? [];
    }

    /// <summary>Turns a model's plan into the parts that may change, without what it made up.</summary>
    /// <param name="wish">The person's own words, the only source of a price or a fact.</param>
    public static Change Of(Script.Plan plan, Campaign campaign, string wish)
    {
        var dropped = plan.DropLanguages.Select(Languages.Read).OfType<Languages.Language>().Select(l => l.Code).ToList();
        var palette = plan.ChangesColours ? Palette.Of(plan.Paper, plan.Ink, plan.Accent, plan.Pop) : null;
        var look = plan.ChangesDesign ? campaign.Look with { Typeface = plan.Typeface, Setting = plan.Setting, Shape = plan.Shape } : campaign.Look;
        var idea = campaign.Idea with
        {
            Line = plan.Idea.Length > 0 ? Copy.Clean(plan.Idea, 120) : campaign.Idea.Line,
            Tone = plan.Tone.Length > 0 ? Copy.Clean(plan.Tone, 40) : campaign.Idea.Tone,
            Place = plan.Pictures.Count > 0 && plan.Place.Length > 0 ? Copy.Clean(plan.Place, 500) : campaign.Idea.Place,
        };
        return new Change(
            Copy.Clean(plan.Name, 32) is { Length: > 0 } name ? name : Copy.Clean(wish, 32),
            Idea: idea,
            Look: look with { Palette = palette ?? campaign.Look.Palette },
            Slots: [.. plan.Words.Distinct()],
            Dropped: dropped,
            Facts: [.. plan.Facts.Select(f => Copy.Clean(f, 120)).Where(f => IsFrom(f, wish))],
            Price: plan.Price.Length > 0 && Claims.IsTold(plan.Price, wish) ? Copy.Clean(plan.Price, 24) : "");
    }

    /// <summary>Whether a fact is in the person's own words: most of its longer words have to be there.</summary>
    public static bool IsFrom(string fact, string words)
    {
        var said = words.ToLowerInvariant();
        var parts = fact.ToLowerInvariant().Split([' ', ',', '.', ';', ':', '-'], StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length > 3 || p.Any(char.IsDigit)).ToList();
        return parts.Count > 0 && parts.Count(p => said.Contains(p, StringComparison.Ordinal)) >= parts.Count * 0.7;
    }
}
