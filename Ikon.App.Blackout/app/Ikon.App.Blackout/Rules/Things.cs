/// <summary>What a thing is made for or made of. Clues are made of these, so each has to be beyond argument: where people could argue about a kind of thing, the kind is unsure of the trait.</summary>
[Flags]
public enum Trait
{
    None = 0,
    GivesLight = 1 << 0,
    HasScreen = 1 << 1,
    SitOn = 1 << 2,
    KeepsThings = 1 << 3,
    Grows = 1 << 4,
    Soft = 1 << 5,
    TellsTime = 1 << 6,
    MakesSound = 1 << 7,
    Opens = 1 << 8,
    HoldsWater = 1 << 9,
    Electric = 1 << 10,
    SeeThrough = 1 << 11,
    Read = 1 << 12,
    OnFloor = 1 << 13,
    OnWall = 1 << 14,
}

/// <summary>The main colour of a thing, as somebody who looks at it would say it. Unsure when it has several or none to speak of.</summary>
public enum Colour
{
    Unsure, White, Black, Grey, Brown, Beige, Red, Orange, Yellow, Green, Blue, Purple, Pink,
}

/// <summary>What a thing is mostly made of, as far as it can be seen.</summary>
public enum Material
{
    Unsure, Wood, Metal, Fabric, Glass, Plastic, Ceramic, Paper, Leather, Stone, Leaves,
}

/// <summary>How big a thing is, in steps that nobody mixes up.</summary>
public enum Size
{
    Unsure,

    /// <summary>Fits in one hand.</summary>
    Hand,

    /// <summary>Carried with two hands or under an arm.</summary>
    Arms,

    /// <summary>One person can just move it.</summary>
    Heavy,

    /// <summary>Bigger than a person, or takes two to move.</summary>
    Huge,
}

/// <summary>Whether something is true of a thing, as far as whoever looked could tell.</summary>
public enum Sure
{
    Unsure, Yes, No,
}

/// <summary>What a model saw of one thing in somebody's photos. Everything but the kind may be unsure.</summary>
/// <param name="Photo">Which photo it is in, from 1, or 0 when that is not known.</param>
/// <param name="Left">Its left edge in that photo, from 0 to 1000 of the photo's width.</param>
public sealed record Seen(Kind Kind, string? Detail = null, Colour Colour = default, Material Material = default, Size Size = default, Sure OnFloor = default, Sure OnWall = default, Sure GivesLight = default,
    Sure KeepsThings = default, Sure Soft = default, int Photo = 0, int Left = 0, int Right = 0);

/// <summary>The kinds of things a puzzle may be hidden on. A model that looks at a room only chooses among these, so it never names a thing in its own words.</summary>
public enum Kind
{
    /// <summary>Nothing in this list, or nothing clear.</summary>
    None,
    Lamp, Candle, Fireplace, Window, Door, Curtain, Sofa, Armchair, Chair, Stool, Bed, Pillow, Blanket, Rug, Table, Desk, Bookshelf, Shelf, Cupboard, Wardrobe, Drawers, Box, Basket, Backpack, Suitcase, Book, Magazine,
    Picture, Poster, Mirror, Whiteboard, Television, Laptop, Monitor, Keyboard, Speaker, Headphones, Radio, Guitar, Piano, Clock, Plant, Flowers, Vase, Mug, Glass, Bottle, Kettle, Teapot, Bowl, Fridge, Oven, Microwave,
    Toaster, Sink, Fan, Radiator, Bin, Shoes, Coat, Hat, Umbrella, Teddy, Ball, Bicycle, Globe, Printer, Vacuum, WashingMachine, Towel,
}

public static class Kinds
{
    // For each kind: what it is called, what is true of every such thing, and what is true of some and not of others, so that the kind alone gives no clue about it
    private static readonly Dictionary<Kind, (string Name, Trait Traits, Trait Unsure)> All = new()
    {
        [Kind.Lamp] = ("lamp", Trait.GivesLight | Trait.Electric, Trait.None),
        [Kind.Candle] = ("candle", Trait.GivesLight, Trait.Electric),
        [Kind.Fireplace] = ("fireplace", Trait.None, Trait.GivesLight | Trait.Electric),
        [Kind.Window] = ("window", Trait.SeeThrough, Trait.Opens | Trait.GivesLight),
        [Kind.Door] = ("door", Trait.Opens, Trait.SeeThrough),
        [Kind.Curtain] = ("curtain", Trait.Soft | Trait.Opens, Trait.SeeThrough),
        [Kind.Sofa] = ("sofa", Trait.SitOn | Trait.Soft, Trait.None),
        [Kind.Armchair] = ("armchair", Trait.SitOn | Trait.Soft, Trait.None),
        [Kind.Chair] = ("chair", Trait.SitOn, Trait.Soft),
        [Kind.Stool] = ("stool", Trait.SitOn, Trait.Soft),
        [Kind.Bed] = ("bed", Trait.SitOn | Trait.Soft, Trait.KeepsThings),
        [Kind.Pillow] = ("pillow", Trait.Soft, Trait.SitOn),
        [Kind.Blanket] = ("blanket", Trait.Soft, Trait.SitOn),
        [Kind.Rug] = ("rug", Trait.Soft, Trait.SitOn),
        [Kind.Table] = ("table", Trait.None, Trait.KeepsThings),
        [Kind.Desk] = ("desk", Trait.None, Trait.KeepsThings),
        [Kind.Bookshelf] = ("bookshelf", Trait.KeepsThings, Trait.None),
        [Kind.Shelf] = ("shelf", Trait.KeepsThings, Trait.None),
        [Kind.Cupboard] = ("cupboard", Trait.KeepsThings | Trait.Opens, Trait.None),
        [Kind.Wardrobe] = ("wardrobe", Trait.KeepsThings | Trait.Opens, Trait.None),
        [Kind.Drawers] = ("chest of drawers", Trait.KeepsThings | Trait.Opens, Trait.None),
        [Kind.Box] = ("box", Trait.KeepsThings, Trait.Opens | Trait.SitOn),
        [Kind.Basket] = ("basket", Trait.KeepsThings, Trait.Soft),
        [Kind.Backpack] = ("backpack", Trait.KeepsThings | Trait.Opens, Trait.Soft),
        [Kind.Suitcase] = ("suitcase", Trait.KeepsThings | Trait.Opens, Trait.Soft),
        [Kind.Book] = ("book", Trait.Read | Trait.Opens, Trait.None),
        [Kind.Magazine] = ("magazine", Trait.Read | Trait.Opens, Trait.Soft),
        [Kind.Picture] = ("picture", Trait.None, Trait.Read),
        [Kind.Poster] = ("poster", Trait.None, Trait.Read | Trait.Soft),
        [Kind.Mirror] = ("mirror", Trait.None, Trait.SeeThrough | Trait.Opens),
        [Kind.Whiteboard] = ("whiteboard", Trait.None, Trait.Read),
        [Kind.Television] = ("television", Trait.HasScreen | Trait.Electric | Trait.MakesSound, Trait.TellsTime | Trait.Read | Trait.GivesLight),
        [Kind.Laptop] = ("laptop", Trait.HasScreen | Trait.Electric | Trait.Opens, Trait.TellsTime | Trait.Read | Trait.MakesSound | Trait.GivesLight),
        [Kind.Monitor] = ("monitor", Trait.HasScreen | Trait.Electric, Trait.TellsTime | Trait.Read | Trait.MakesSound | Trait.GivesLight),
        [Kind.Keyboard] = ("keyboard", Trait.None, Trait.Electric | Trait.MakesSound),
        [Kind.Speaker] = ("speaker", Trait.MakesSound | Trait.Electric, Trait.HasScreen | Trait.TellsTime),
        [Kind.Headphones] = ("headphones", Trait.MakesSound, Trait.Electric | Trait.Soft),
        [Kind.Radio] = ("radio", Trait.MakesSound | Trait.Electric, Trait.HasScreen | Trait.TellsTime),
        [Kind.Guitar] = ("guitar", Trait.MakesSound, Trait.Electric),
        [Kind.Piano] = ("piano", Trait.MakesSound, Trait.Electric | Trait.Opens | Trait.HasScreen),
        [Kind.Clock] = ("clock", Trait.TellsTime, Trait.Electric | Trait.MakesSound | Trait.HasScreen | Trait.Read),
        [Kind.Plant] = ("plant", Trait.Grows, Trait.Soft),
        [Kind.Flowers] = ("flowers", Trait.None, Trait.Grows | Trait.Soft),
        [Kind.Vase] = ("vase", Trait.HoldsWater, Trait.SeeThrough | Trait.KeepsThings),
        [Kind.Mug] = ("mug", Trait.HoldsWater, Trait.None),
        [Kind.Glass] = ("glass", Trait.HoldsWater | Trait.SeeThrough, Trait.None),
        [Kind.Bottle] = ("bottle", Trait.HoldsWater, Trait.SeeThrough | Trait.Opens | Trait.KeepsThings),
        [Kind.Kettle] = ("kettle", Trait.HoldsWater, Trait.Electric | Trait.Opens | Trait.MakesSound),
        [Kind.Teapot] = ("teapot", Trait.HoldsWater, Trait.Opens),
        [Kind.Bowl] = ("bowl", Trait.None, Trait.HoldsWater | Trait.KeepsThings | Trait.SeeThrough),
        [Kind.Fridge] = ("fridge", Trait.KeepsThings | Trait.Opens | Trait.Electric, Trait.HasScreen | Trait.HoldsWater),
        [Kind.Oven] = ("oven", Trait.Opens | Trait.Electric, Trait.HasScreen | Trait.TellsTime | Trait.SeeThrough | Trait.KeepsThings),
        [Kind.Microwave] = ("microwave", Trait.Opens | Trait.Electric, Trait.HasScreen | Trait.TellsTime | Trait.SeeThrough | Trait.MakesSound),
        [Kind.Toaster] = ("toaster", Trait.Electric, Trait.None),
        [Kind.Sink] = ("sink", Trait.HoldsWater, Trait.None),
        [Kind.Fan] = ("fan", Trait.Electric, Trait.MakesSound),
        [Kind.Radiator] = ("radiator", Trait.None, Trait.Electric | Trait.HoldsWater),
        [Kind.Bin] = ("bin", Trait.None, Trait.KeepsThings | Trait.Opens),
        [Kind.Shoes] = ("shoes", Trait.None, Trait.Soft),
        [Kind.Coat] = ("coat", Trait.Soft, Trait.None),
        [Kind.Hat] = ("hat", Trait.Soft, Trait.None),
        [Kind.Umbrella] = ("umbrella", Trait.Opens, Trait.Soft),
        [Kind.Teddy] = ("teddy", Trait.Soft, Trait.SitOn),
        [Kind.Ball] = ("ball", Trait.None, Trait.Soft | Trait.SitOn),
        [Kind.Bicycle] = ("bicycle", Trait.None, Trait.SitOn | Trait.Electric),
        [Kind.Globe] = ("globe", Trait.None, Trait.Read | Trait.GivesLight | Trait.Electric),
        [Kind.Printer] = ("printer", Trait.Electric, Trait.Opens | Trait.HasScreen | Trait.MakesSound),
        [Kind.Vacuum] = ("vacuum cleaner", Trait.Electric, Trait.MakesSound | Trait.KeepsThings),
        [Kind.WashingMachine] = ("washing machine", Trait.Electric | Trait.Opens, Trait.HoldsWater | Trait.HasScreen | Trait.MakesSound | Trait.SeeThrough | Trait.KeepsThings),
        [Kind.Towel] = ("towel", Trait.Soft, Trait.None),
    };

    /// <summary>The traits a clue may be about, with what it says when a thing has it and when it hasn't.</summary>
    public static readonly IReadOnlyList<(Trait Trait, string Has, string HasNot)> Sayings =
    [
        (Trait.GivesLight, "It is made to light a room.", "It is not made to give light."),
        (Trait.HasScreen, "It has a screen.", "It has no screen."),
        (Trait.SitOn, "It is made to sit or lie on.", "It is not made to sit on."),
        (Trait.KeepsThings, "It is made to store things.", "It is not made to store things."),
        (Trait.Grows, "It grows.", "It doesn't grow."),
        (Trait.Soft, "It is soft.", "It is not soft."),
        (Trait.TellsTime, "It is made to tell the time.", "It is not made to tell the time."),
        (Trait.MakesSound, "It is made to be heard.", "It is not made to be heard."),
        (Trait.Opens, "It opens and closes.", "It doesn't open."),
        (Trait.HoldsWater, "It is made to hold water or a drink.", "It is not made to hold water."),
        (Trait.Electric, "It runs on electricity.", "It needs no electricity."),
        (Trait.SeeThrough, "You can see through it.", "You can't see through it."),
        (Trait.Read, "It is made to be read.", "It is not made to be read."),
        (Trait.OnFloor, "It stands on the floor.", "It does not stand on the floor."),
        (Trait.OnWall, "It hangs on a wall or is part of one.", "It is not on a wall."),
    ];

    public static bool IsKnown(Kind kind) => All.ContainsKey(kind);

    public static string Name(Kind kind) => All[kind].Name;

    public static Trait Traits(Kind kind) => All[kind].Traits;

    /// <summary>The traits that some things of this kind have and others don't.</summary>
    public static Trait Unsure(Kind kind) => All[kind].Unsure | Where;

    /// <summary>Where a thing stands is not a matter of its kind: only a look at the room tells.</summary>
    public const Trait Where = Trait.OnFloor | Trait.OnWall;

    public static IEnumerable<Kind> Known => All.Keys;
}

/// <summary>One thing in a room that a puzzle may be hidden on.</summary>
/// <param name="Id">Its place in the room's list.</param>
/// <param name="Label">How it is called on the page, such as "green mug". Checked words only.</param>
/// <param name="Traits">What is true of it.</param>
/// <param name="Unsure">What may or may not be true of it, because nobody could tell. When this thing is the answer, no clue is about any of these, and a clue about another thing never rules this one out by them.</param>
/// <param name="Photo">Which photo it was seen in, from 1, or 0 when its place is not known.</param>
/// <param name="Left">Its left edge in that photo, from 0 to 1000 of the photo's width.</param>
public sealed record Thing(int Id, Kind Kind, string Label, Trait Traits, Trait Unsure, Colour Colour = default, Material Material = default, Size Size = default, int Photo = 0, int Left = 0, int Right = 0)
{
    /// <summary>Two things are clearly beside each other only with this much of the photo's width between them.</summary>
    public const int Gap = 40;

    public bool Has(Trait trait) => (Traits & trait) != 0;

    public bool IsUnsureOf(Trait trait) => (Unsure & trait) != 0;

    public bool HasPlace => Photo > 0 && Left >= 0 && Right > Left && Right <= 1000;

    /// <summary>Whether this thing is clearly to the left of another one, in the same photo and with room between them.</summary>
    public bool IsLeftOf(Thing other) => HasPlace && other.HasPlace && Photo == other.Photo && Right + Gap <= other.Left;
}

/// <summary>Turns what a model saw in somebody's photos into the list of things a game is built on.</summary>
public static class Rooms
{
    /// <summary>A chain needs this many things to choose from.</summary>
    public const int Fewest = 5;

    public const int Most = 9;

    private const int LongestDetail = 18;

    /// <summary>One thing of each kind, in the order they were seen, and no more than a game uses.</summary>
    /// <param name="withDetails">False when the details could not be checked, so that every thing is called by its kind alone.</param>
    public static IReadOnlyList<Thing> From(IEnumerable<Seen> seen, bool withDetails)
    {
        var things = new List<Thing>();

        foreach (var one in seen)
        {
            var kind = one.Kind;

            if (!Kinds.IsKnown(kind) || things.Any(t => t.Kind == kind) || things.Count >= Most)
            {
                continue;
            }

            var name = Kinds.Name(kind);
            var words = withDetails ? Detail(one.Detail, kind) : "";
            var (traits, unsure) = (Kinds.Traits(kind), Kinds.Unsure(kind));

            // A look settles what the kind alone leaves open, and never what the kind is sure of
            foreach (var (trait, sure) in new[] { (Trait.OnFloor, one.OnFloor), (Trait.OnWall, one.OnWall), (Trait.GivesLight, one.GivesLight), (Trait.KeepsThings, one.KeepsThings), (Trait.Soft, one.Soft) })
            {
                if ((unsure & trait) != 0 && sure != Sure.Unsure)
                {
                    unsure &= ~trait;
                    traits = sure == Sure.Yes ? traits | trait : traits & ~trait;
                }
            }

            things.Add(new Thing(things.Count, kind, words.Length > 0 ? $"{words} {name}" : name, traits, unsure, one.Colour, one.Material, one.Size, one.Photo, one.Left, one.Right));
        }

        return things;
    }

    /// <summary>The words about a thing that may be shown: at most two short lower-case words of plain letters, and not its kind again. Anything else gives no words.</summary>
    public static string Detail(string? detail, Kind kind)
    {
        var text = (detail ?? "").Trim().ToLowerInvariant();

        if (text.Length == 0 || text.Length > LongestDetail || !text.All(c => c is >= 'a' and <= 'z' or ' '))
        {
            return "";
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var name = Kinds.Name(kind);
        return words.Length is 1 or 2 && !words.Any(w => name.Contains(w, StringComparison.Ordinal)) ? string.Join(' ', words) : "";
    }
}

/// <summary>The room that is always there, for playing without a camera. The page draws these nine things (frontend-node/src/lib/blackout/sample-room.tsx), so all their traits are known. Their colour, material, size and place are not set, so no clue is about those.</summary>
public static class Sample
{
    public static readonly IReadOnlyList<Thing> Things =
    [
        Drawn(0, Kind.Lamp, Trait.GivesLight | Trait.Electric | Trait.OnFloor),
        Drawn(1, Kind.Bookshelf, Trait.KeepsThings | Trait.OnFloor),
        Drawn(2, Kind.Mug, Trait.HoldsWater),
        Drawn(3, Kind.Plant, Trait.Grows | Trait.OnFloor),
        Drawn(4, Kind.Clock, Trait.TellsTime | Trait.OnWall),
        Drawn(5, Kind.Armchair, Trait.SitOn | Trait.Soft | Trait.OnFloor),
        Drawn(6, Kind.Window, Trait.SeeThrough | Trait.Opens | Trait.OnWall),
        Drawn(7, Kind.Guitar, Trait.MakesSound | Trait.OnFloor),
        Drawn(8, Kind.Radio, Trait.MakesSound | Trait.Electric),
    ];

    private static Thing Drawn(int id, Kind kind, Trait traits) => new(id, kind, Kinds.Name(kind), traits, Trait.None);
}
