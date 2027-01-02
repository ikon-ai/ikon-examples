public enum Block
{
    /// <summary>Lies on the floor or hangs on a wall.</summary>
    None,

    /// <summary>Stands in the way, and a guard sees over it.</summary>
    Low,

    /// <summary>Nobody sees through it.</summary>
    Tall,
}

/// <param name="W">Tiles from side to side, for a prop that isn't turned.</param>
/// <param name="D">Tiles from front to back.</param>
public sealed record Form(int W, int D, Block Block, bool AtWall = false, bool Hides = false, float Light = 0);

/// <summary>What can be in a building. Each kind has a model in frontend-node/src/lib/job/props.ts. To add one, write it in both places.</summary>
public static class Catalog
{
    public static readonly IReadOnlyDictionary<string, Form> Forms = new Dictionary<string, Form>
    {
        ["pendant"] = new(1, 1, Block.None, Light: 5.4f),
        ["lamp"] = new(1, 1, Block.Low, Light: 4.6f),
        ["lantern"] = new(1, 1, Block.Low, Light: 4.4f),
        ["rug"] = new(4, 3, Block.None),
        ["runner"] = new(1, 5, Block.None),
        ["painting"] = new(2, 1, Block.None, AtWall: true),
        ["mirror"] = new(1, 1, Block.None, AtWall: true),

        ["bookcase"] = new(2, 1, Block.Tall, AtWall: true),
        ["shelf"] = new(2, 1, Block.Tall, AtWall: true),
        ["wardrobe"] = new(2, 1, Block.Tall, AtWall: true, Hides: true),
        ["clock"] = new(1, 1, Block.Tall, AtWall: true),
        ["fridge"] = new(1, 1, Block.Tall, AtWall: true),
        ["column"] = new(1, 1, Block.Tall),
        ["statue"] = new(1, 1, Block.Tall),
        ["armour"] = new(1, 1, Block.Tall, AtWall: true),
        ["crates"] = new(2, 1, Block.Tall),
        ["screen"] = new(2, 1, Block.Tall),
        ["vat"] = new(2, 2, Block.Tall),
        ["machine"] = new(2, 1, Block.Tall),
        ["tree"] = new(1, 1, Block.Tall),
        ["rocket"] = new(2, 2, Block.Tall),
        ["lens"] = new(3, 3, Block.Tall, Light: 6),

        ["lift"] = new(1, 1, Block.Tall),
        ["stairs"] = new(1, 1, Block.Low),

        ["desk"] = new(2, 1, Block.Low),
        ["table"] = new(2, 1, Block.Low),
        ["cafe"] = new(1, 1, Block.Low),
        ["counter"] = new(2, 1, Block.Low),
        ["stove"] = new(1, 1, Block.Low, AtWall: true),
        ["sink"] = new(1, 1, Block.Low, AtWall: true),
        ["sofa"] = new(2, 1, Block.Low),
        ["armchair"] = new(1, 1, Block.Low),
        ["bench"] = new(2, 1, Block.Low),
        ["bed"] = new(2, 2, Block.Low, AtWall: true),
        ["bath"] = new(2, 1, Block.Low),
        ["case"] = new(1, 1, Block.Low),
        ["plant"] = new(1, 1, Block.Low),
        ["globe"] = new(1, 1, Block.Low),
        ["telescope"] = new(1, 1, Block.Low),
        ["piano"] = new(2, 2, Block.Low),
        ["barrel"] = new(1, 1, Block.Low, Hides: true),
        ["basket"] = new(1, 1, Block.Low, Hides: true),
        ["sacks"] = new(1, 1, Block.Low),
        ["cake"] = new(1, 1, Block.Low),
        ["conveyor"] = new(3, 1, Block.Low),
        ["fountain"] = new(2, 2, Block.Low),
        ["aquarium"] = new(2, 1, Block.Low, Light: 2.6f),
        ["boat"] = new(4, 2, Block.Low),
        ["dinosaur"] = new(6, 2, Block.Low),
        ["trolley"] = new(1, 1, Block.Low),
        ["bell"] = new(1, 1, Block.Low),
    };

    /// <summary>What an errand can be about.</summary>
    public static readonly IReadOnlyList<string> Things = ["painting", "cat", "book", "cake", "teapot", "statuette", "violin", "letter", "egg", "plant", "robot", "hat"];

    /// <summary>What a sneaker can pick up, and what a guard sees in their hands.</summary>
    public static readonly IReadOnlyDictionary<string, string> Items = new Dictionary<string, string>
    {
        ["mop"] = "a mop and a bucket",
        ["clipboard"] = "a clipboard with forms",
        ["toolbox"] = "a red toolbox",
        ["flowers"] = "a bunch of flowers",
        ["parcel"] = "a parcel with a label",
        ["tray"] = "a tray with a silver cover",
    };

    public static readonly IReadOnlyList<string> Grounds = ["wood", "tiles", "checker", "carpet", "stone", "metal", "grass"];
    public static readonly IReadOnlyList<string> Shapes = ["tall", "round", "small", "broad"];

    /// <summary>Voices of the speech model, with what the AI is told about each.</summary>
    public static readonly IReadOnlyDictionary<string, string> Voices = new Dictionary<string, string>
    {
        ["Bill"] = "old man, kind",
        ["Alice"] = "middle-aged British woman, crisp",
        ["Charlie"] = "young Australian man, easygoing",
        ["Lily"] = "middle-aged British woman, warm",
        ["Callum"] = "middle-aged man, gravelly",
        ["Jessica"] = "young woman, lively",
        ["Daniel"] = "middle-aged British man, formal",
        ["Laura"] = "young woman, upbeat",
        ["Brian"] = "middle-aged man, very deep",
        ["George"] = "middle-aged British man, warm",
    };

    public static Form Of(string kind) => Forms[kind];
}
