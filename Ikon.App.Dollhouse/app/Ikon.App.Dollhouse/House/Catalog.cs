/// <summary>Where a piece goes, which decides the rules it follows.</summary>
public enum Place
{
    Floor,

    /// <summary>Lies flat, so anything may stand on it.</summary>
    Rug,

    /// <summary>Stands on another piece.</summary>
    Small,

    Wall,
    Ceiling,
}

/// <summary>A kind of furniture. Sizes are real, in centimetres, and the picture stretches the model to them.</summary>
/// <param name="Top">How high something can stand on it, or 0 when nothing can.</param>
/// <param name="Hang">How high its lower edge is, for a piece on a wall.</param>
/// <param name="Use">A person has to be able to walk up to it.</param>
/// <param name="Tucks">May slide under a table.</param>
public sealed record Item(string Kind, string Name, string Group, int Width, int Depth, int Height, Place Place = Place.Floor, int Top = 0, int Hang = 0, bool Use = false, bool Tucks = false);

/// <summary>Every piece there is. The models in public/furniture are Kenney's Furniture Kit (CC0).</summary>
public static class Catalog
{
    public static readonly IReadOnlyList<Item> All =
    [
        new("loungeSofa", "sofa", "Seats", 200, 86, 84, Top: 42, Use: true),
        new("loungeSofaLong", "sofa with a chaise", "Seats", 220, 160, 84, Top: 42, Use: true),
        new("loungeSofaCorner", "corner sofa", "Seats", 220, 220, 84, Top: 42, Use: true),
        new("loungeDesignSofa", "low modern sofa", "Seats", 210, 84, 72, Top: 40, Use: true),
        new("loungeChair", "armchair", "Seats", 92, 80, 84, Top: 42, Use: true),
        new("loungeChairRelax", "recliner", "Seats", 86, 118, 108, Top: 45, Use: true),
        new("loungeDesignChair", "modern armchair", "Seats", 110, 80, 72, Top: 40, Use: true),
        new("loungeSofaOttoman", "footstool", "Seats", 70, 70, 42, Top: 42),
        new("chair", "wooden chair", "Seats", 44, 46, 90, Tucks: true, Use: true),
        new("chairCushion", "dining chair", "Seats", 44, 46, 90, Tucks: true, Use: true),
        new("chairRounded", "round-backed chair", "Seats", 44, 46, 88, Tucks: true, Use: true),
        new("chairModernFrameCushion", "modern chair", "Seats", 46, 48, 86, Tucks: true, Use: true),
        new("chairDesk", "desk chair", "Seats", 60, 60, 105, Tucks: true, Use: true),
        new("stoolBar", "bar stool", "Seats", 40, 40, 78, Tucks: true, Use: true),
        new("stoolBarSquare", "square bar stool", "Seats", 34, 34, 76, Tucks: true, Use: true),
        new("benchCushionLow", "bench", "Seats", 100, 42, 45, Top: 45, Tucks: true, Use: true),

        new("table", "dining table", "Tables", 170, 88, 74, Top: 74),
        new("tableCross", "trestle table", "Tables", 180, 88, 74, Top: 74),
        new("tableCloth", "table with a cloth", "Tables", 170, 88, 74, Top: 74),
        new("tableRound", "round table", "Tables", 110, 110, 74, Top: 74),
        new("tableCoffee", "coffee table", "Tables", 110, 60, 42, Top: 42),
        new("tableCoffeeGlass", "glass coffee table", "Tables", 110, 60, 42, Top: 42),
        new("tableCoffeeSquare", "small square table", "Tables", 60, 60, 44, Top: 44),
        new("sideTable", "side table", "Tables", 90, 36, 74, Top: 74),
        new("sideTableDrawers", "side table with drawers", "Tables", 90, 36, 74, Top: 74),
        new("cabinetBedDrawerTable", "bedside table", "Tables", 46, 38, 50, Top: 50),
        new("desk", "desk", "Tables", 140, 70, 74, Top: 74),
        new("deskCorner", "corner desk", "Tables", 170, 170, 74, Top: 74),

        new("bedDouble", "double bed", "Beds", 165, 210, 70, Top: 50, Use: true),
        new("bedSingle", "single bed", "Beds", 100, 210, 70, Top: 50, Use: true),
        new("bedBunk", "bunk bed", "Beds", 105, 212, 165, Use: true),

        new("bookcaseOpen", "tall open bookcase", "Storage", 84, 34, 190, Top: 190, Use: true),
        new("bookcaseClosed", "tall bookcase", "Storage", 84, 34, 180, Top: 180, Use: true),
        new("bookcaseClosedWide", "wide bookcase", "Storage", 165, 34, 170, Top: 170, Use: true),
        new("bookcaseClosedDoors", "wardrobe", "Storage", 100, 56, 195, Use: true),
        new("bookcaseOpenLow", "low bookcase", "Storage", 90, 34, 84, Top: 84, Use: true),
        new("cabinetTelevision", "low cabinet", "Storage", 160, 40, 48, Top: 48),
        new("cabinetTelevisionDoors", "low cabinet with doors", "Storage", 160, 42, 48, Top: 48),
        new("coatRackStanding", "coat stand", "Storage", 45, 45, 170),
        new("coatRack", "coat hooks", "Storage", 90, 16, 40, Place.Wall, Hang: 160),
        new("cardboardBoxClosed", "cardboard box", "Storage", 42, 42, 42, Top: 42),
        new("trashcan", "bin", "Storage", 30, 32, 55),

        new("kitchenCabinet", "kitchen cupboard", "Kitchen", 60, 62, 90, Top: 90, Use: true),
        new("kitchenCabinetDrawer", "kitchen drawers", "Kitchen", 60, 62, 90, Top: 90, Use: true),
        new("kitchenSink", "kitchen sink", "Kitchen", 60, 62, 98, Use: true),
        new("kitchenStove", "gas cooker", "Kitchen", 60, 62, 90, Use: true),
        new("kitchenStoveElectric", "electric cooker", "Kitchen", 60, 62, 90, Use: true),
        new("kitchenBar", "breakfast bar", "Kitchen", 90, 46, 96, Top: 96),
        new("kitchenCabinetUpper", "wall cupboard", "Kitchen", 60, 34, 70, Place.Wall, Hang: 145),
        new("kitchenCabinetUpperDouble", "double wall cupboard", "Kitchen", 80, 34, 70, Place.Wall, Hang: 145),
        new("hoodModern", "cooker hood", "Kitchen", 60, 42, 75, Place.Wall, Hang: 150),
        new("kitchenFridge", "fridge", "Kitchen", 66, 64, 185, Use: true),
        new("kitchenFridgeSmall", "small fridge", "Kitchen", 58, 58, 120, Top: 120, Use: true),
        new("kitchenMicrowave", "microwave", "Kitchen", 48, 36, 28, Place.Small),
        new("kitchenCoffeeMachine", "coffee machine", "Kitchen", 28, 34, 34, Place.Small),
        new("kitchenBlender", "blender", "Kitchen", 18, 16, 38, Place.Small),
        new("toaster", "toaster", "Kitchen", 30, 18, 20, Place.Small),

        new("bathtub", "bathtub", "Bathroom", 170, 80, 60, Use: true),
        new("showerRound", "corner shower", "Bathroom", 90, 90, 210, Use: true),
        new("toilet", "toilet", "Bathroom", 42, 68, 78, Use: true),
        new("bathroomSink", "washbasin", "Bathroom", 60, 48, 92, Use: true),
        new("bathroomSinkSquare", "square washbasin", "Bathroom", 64, 48, 92, Use: true),
        new("bathroomCabinetDrawer", "bathroom drawers", "Bathroom", 60, 46, 80, Top: 80, Use: true),
        new("bathroomMirror", "mirror", "Bathroom", 60, 6, 85, Place.Wall, Hang: 115),
        new("washer", "washing machine", "Bathroom", 60, 60, 85, Top: 85, Use: true),
        new("dryer", "tumble dryer", "Bathroom", 60, 60, 85, Top: 85, Use: true),

        new("lampRoundFloor", "round floor lamp", "Lamps", 36, 40, 160),
        new("lampSquareFloor", "square floor lamp", "Lamps", 32, 32, 160),
        new("lampRoundTable", "round table lamp", "Lamps", 26, 30, 52, Place.Small),
        new("lampSquareTable", "square table lamp", "Lamps", 24, 24, 52, Place.Small),
        new("lampWall", "wall lamp", "Lamps", 34, 24, 20, Place.Wall, Hang: 165),
        new("lampSquareCeiling", "hanging lamp", "Lamps", 38, 38, 70, Place.Ceiling),
        new("ceilingFan", "ceiling fan", "Lamps", 110, 124, 36, Place.Ceiling),

        new("rugRectangle", "large rug", "Things", 240, 160, 1, Place.Rug),
        new("rugRounded", "rug with round ends", "Things", 240, 150, 1, Place.Rug),
        new("rugRound", "round rug", "Things", 180, 180, 1, Place.Rug),
        new("rugSquare", "square rug", "Things", 170, 170, 1, Place.Rug),
        new("rugDoormat", "doormat", "Things", 70, 42, 1, Place.Rug),
        new("pottedPlant", "tall plant", "Things", 42, 46, 135),
        new("plantSmall1", "small cactus", "Things", 18, 18, 28, Place.Small),
        new("plantSmall2", "small leafy plant", "Things", 20, 20, 30, Place.Small),
        new("plantSmall3", "small plant", "Things", 20, 18, 30, Place.Small),
        new("books", "books", "Things", 30, 20, 22, Place.Small),
        new("pillow", "cushion", "Things", 44, 18, 42, Place.Small),
        new("bear", "teddy bear", "Things", 40, 28, 48, Place.Small),
        new("televisionModern", "television", "Things", 125, 24, 80, Place.Small),
        new("televisionVintage", "old television", "Things", 70, 46, 50, Place.Small),
        new("laptop", "laptop", "Things", 34, 30, 22, Place.Small),
        new("computerScreen", "computer screen", "Things", 60, 18, 46, Place.Small),
        new("computerKeyboard", "keyboard", "Things", 42, 16, 3, Place.Small),
        new("radio", "radio", "Things", 40, 16, 30, Place.Small),
        new("speaker", "tall speaker", "Things", 30, 30, 105),
        new("speakerSmall", "small speaker", "Things", 20, 18, 36, Place.Small),
    ];

    private static readonly Dictionary<string, Item> ByKind = All.ToDictionary(i => i.Kind);

    public static Item? Find(string kind) => ByKind.GetValueOrDefault(kind);

    public static Item Of(Piece piece) => ByKind[piece.Kind];
}
