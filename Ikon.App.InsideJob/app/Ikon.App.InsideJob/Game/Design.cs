/// <summary>A building as the AI describes it. <see cref="Architect"/> turns it into a blueprint and refuses what can't be built.</summary>
public sealed class Design
{
    public sealed class DesignedRoom
    {
        [Description("Its letter in the maps")]
        public string Letter { get; set; } = "";

        [Description("Which floor it is on: 0 is the ground floor")]
        public int Floor { get; set; }

        [Description("Two words at most, such as Truffle Kitchen")]
        public string Name { get; set; } = "";

        [Description("One of: wood, tiles, checker, carpet, stone, metal, grass")]
        public string Ground { get; set; } = "";

        [Description("Colour of the floor as #RRGGBB, of medium lightness")]
        public string GroundColor { get; set; } = "";

        [Description("Colour of the walls as #RRGGBB, of medium lightness, and different from the floor")]
        public string WallColor { get; set; } = "";

        [Description("Whether the lamps are on. About a third of the rooms are dark")]
        public bool IsLit { get; set; }

        [Description("Six to nine props from the list, the most telling first. A prop may come twice")]
        public List<string> Props { get; set; } = [];
    }

    public sealed class DesignedGuard
    {
        [Description("A first name, or a title with a short name. Never a real person")]
        public string Name { get; set; } = "";

        [Description("Which floor they guard")]
        public int Floor { get; set; }

        [Description("One of the voices from the list, a different one for each guard")]
        public string Voice { get; set; } = "";

        [Description("One of: tall, round, small, broad")]
        public string Shape { get; set; } = "";

        [Description("Colour of the coat as #RRGGBB, strong and different for each guard")]
        public string Coat { get; set; } = "";

        [Description("0 believes nobody, 10 believes anybody")]
        public int Trust { get; set; }

        [Description("Who they are, in two short sentences with their name in them: a trait, a soft spot, something funny")]
        public string Character { get; set; } = "";

        [Description("Three facts about this night and this place that help a good excuse and trip up a bad one")]
        public string Knows { get; set; } = "";

        [Description("The letters of the rooms on their floor that they go round, two to five of them")]
        public List<string> Rooms { get; set; } = [];
    }

    [Description("Name of the building, two to four words")]
    public string Name { get; set; } = "";

    [Description("return: the sneaker brings a thing back to where it belongs. fetch: the sneaker fetches something of their own")]
    public string Errand { get; set; } = "";

    [Description("One of: painting, cat, book, cake, teapot, statuette, violin, letter, egg, plant, robot, hat")]
    public string Thing { get; set; } = "";

    [Description("What the thing is, with its article, such as: the baker's lost recipe")]
    public string ThingName { get; set; } = "";

    [Description("Why the sneaker is here: one or two short sentences to the sneaker, warm and funny")]
    public string Story { get; set; } = "";

    [Description("What to do, at most eight words, naming the room")]
    public string Task { get; set; } = "";

    [Description("Rows of the ground floor from north to south, such as AABB, CDBB, CDEE. Each room is a rectangle of the same letter. A dot is garden")]
    public List<string> GroundFloor { get; set; } = [];

    [Description("Rows of the upper floor with other letters, as many rows and columns as the ground floor, or empty for a building with one floor. A dot is roof")]
    public List<string> UpperFloor { get; set; } = [];

    public List<DesignedRoom> Rooms { get; set; } = [];

    [Description("Letter of the room where the thing belongs or is kept. Not beside the garden door if it can be helped")]
    public string GoalRoom { get; set; } = "";

    [Description("Two or three things lying about that make an excuse easier to believe. From: mop, clipboard, toolbox, flowers, parcel, tray")]
    public List<string> Items { get; set; } = [];

    [Description("Two guards for one floor, three for two floors, each floor with at least one")]
    public List<DesignedGuard> Guards { get; set; } = [];

    [Description("Six short lines that bored guards say to each other here, at most eight words each")]
    public List<string> Chatter { get; set; } = [];

    /// <summary>Everything in it that somebody will read.</summary>
    public string Words() => string.Join("\n", [Name, ThingName, Story, Task, .. Rooms.Select(r => r.Name), .. Guards.SelectMany(g => new[] { g.Name, g.Character, g.Knows }), .. Chatter]);
}
