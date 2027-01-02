/// <summary>A generated picture that the product is placed in.</summary>
/// <param name="FarEdge">Where the empty surface begins, in fractions of the height.</param>
/// <param name="NearEdge">Where it ends towards the viewer.</param>
/// <param name="Small">Null until it is painted and checked.</param>
/// <param name="Large">The same picture with more pixels, made when somebody downloads.</param>
/// <param name="IsLost">It couldn't be painted. The piece is then drawn in the campaign's colours.</param>
public sealed record Scene(string Id, PieceId Piece, double FarEdge = 0.65, double NearEdge = 1, Picture? Small = null, Picture? Large = null, bool IsLost = false);

/// <param name="Who">The person, hashed.</param>
public sealed record Note(string Id, PieceId Piece, string Who, string Name, string Text, DateTimeOffset At);

/// <summary>A campaign that people work on, with what they said about it.</summary>
/// <param name="Id">Names its files. The link to work on it has another name, so that somebody who sees only the shop page can't get in.</param>
/// <param name="Owner">Who made it, hashed.</param>
/// <param name="Picks">Whose favourites each piece is.</param>
/// <param name="PageId">The address of the shop page, when it is online.</param>
/// <param name="IsPriceAsked">The one question was answered or skipped.</param>
/// <param name="StartedAt">Before a person deleted their data, it goes with it. After that it is a new campaign.</param>
public sealed record Project(string Id, string Owner, History History, IReadOnlyDictionary<string, Scene> Scenes, IReadOnlyList<Note> Notes, IReadOnlyDictionary<PieceId, IReadOnlyList<string>> Picks, string PageId = "", bool IsPriceAsked = false, DateTimeOffset StartedAt = default)
{
    public const int MostNotes = 200;

    public static Project Of(string id, string owner, Campaign campaign, IEnumerable<Scene> scenes, DateTimeOffset startedAt) =>
        new(id, owner, History.Of(campaign), scenes.ToDictionary(s => s.Id), [], new Dictionary<PieceId, IReadOnlyList<string>>(), StartedAt: startedAt);

    [JsonIgnore]
    public Campaign Now => History.Now;

    public Scene? SceneOf(PieceId piece) => Now.Scenes.TryGetValue(piece, out var id) ? Scenes.GetValueOrDefault(id) : null;

    public Project With(Scene scene) => this with { Scenes = new Dictionary<string, Scene>(Scenes) { [scene.Id] = scene } };

    public Project Say(Note note) => this with { Notes = [.. Notes.Append(note).TakeLast(MostNotes)] };

    /// <summary>Picks a piece as a favourite, or takes the pick back.</summary>
    public Project Pick(PieceId piece, string who)
    {
        var now = Picks.GetValueOrDefault(piece, []);
        return this with { Picks = new Dictionary<PieceId, IReadOnlyList<string>>(Picks) { [piece] = now.Contains(who) ? [.. now.Where(p => p != who)] : [.. now, who] } };
    }

    /// <summary>The campaign without what a person did in it before they deleted their data.</summary>
    /// <returns>The same campaign when they did nothing in it, or null when it was theirs.</returns>
    public Project? Without(string who, DateTimeOffset at)
    {
        if (Owner == who && StartedAt <= at)
        {
            return null;
        }

        return !Notes.Any(IsTheirs) && !Picks.Values.Any(p => p.Contains(who)) ? this : this with
        {
            Notes = [.. Notes.Where(n => !IsTheirs(n))],
            Picks = Picks.ToDictionary(p => p.Key, IReadOnlyList<string> (p) => [.. p.Value.Where(w => w != who)]),
        };

        bool IsTheirs(Note note) => note.Who == who && note.At <= at;
    }
}

/// <summary>What a shop page shows, as it was when the page was put online. Anybody can open it, so it holds nothing else: not the photo, and not what the maker told.</summary>
/// <param name="Copies">Only the lines in <see cref="Shown"/>.</param>
/// <param name="Cutout">The address of the product's picture.</param>
/// <param name="Place">The address of the picture behind the headline. Empty when there is none.</param>
public sealed record ShopPage(string Id, Look Look, IReadOnlyList<Copy> Copies, string Price, string Cutout, bool IsCleaned, string Place)
{
    private static readonly Slot[] Shown = [Slot.Name, Slot.About, Slot.PointOne, Slot.PointTwo, Slot.PointThree, Slot.Headline];

    public static ShopPage Of(string id, Project project)
    {
        var now = project.Now;
        return new ShopPage(id, now.Look, [.. now.Copies.Select(c => c with { Words = Shown.ToDictionary(s => s, s => c[s]) })], now.Price, now.Product.Cutout.Url, now.Product.Truth == Truth.Cleaned, project.SceneOf(PieceId.Hero)?.Small?.Url ?? "");
    }

    public Copy CopyIn(string? language) => Copies.FirstOrDefault(c => c.Language == language) ?? Copies[0];
}

/// <summary>A photo on its way to a campaign.</summary>
/// <param name="Words">What is being done, in one or two words.</param>
/// <param name="Problem">Why it stopped.</param>
public sealed record Making(string Words, Picture? Photo = null, Product? Product = null, Look? Look = null, string Problem = "");
