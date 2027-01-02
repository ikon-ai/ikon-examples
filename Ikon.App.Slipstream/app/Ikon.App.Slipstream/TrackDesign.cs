/// <summary>What the model fills in. TrackRules brings all of it within the limits, and Proof makes sure that it can be raced on.</summary>
[Description("A race track and the world around it")]
public sealed class TrackDesign
{
    [Description("One to three words, in the language of the wish, at most 24 characters")]
    public string Name { get; set; } = "";

    [Description("9 to 14 points that the road goes through, in order, as on a map in metres. The last leads back to the first. The road never crosses itself, and parts beside each other are at least 50 apart. Neighbouring points are 70 to 130 apart, 1000 to 1300 around in all. Begin with a straight of two or three points. Mix fast bends with a hairpin or an S")]
    public List<Spot> Points { get; set; } = [];

    [Description("Metres from edge to edge, 12 to 17")]
    public double Width { get; set; } = 14;

    public RoadKind RoadKind { get; set; }

    [Description("#RRGGBB. Medium or dark, and clearly different from the ground")]
    public string RoadColor { get; set; } = "";

    [Description("#RRGGBB of the lines on the road")]
    public string LineColor { get; set; } = "";

    [Description("#RRGGBB of the kerbs in the corners, strong")]
    public string KerbColor { get; set; } = "";

    [Description("The other colour of the kerbs")]
    public string KerbColor2 { get; set; } = "";

    [Description("How wet the road is, 0 dry to 1 a mirror. 1 in the rain at night looks wonderful with lights")]
    public double Wet { get; set; }

    public GroundKind Ground { get; set; }

    [Description("#RRGGBB of the ground or the water")]
    public string GroundColor { get; set; } = "";

    [Description("The second colour of the ground's pattern")]
    public string GroundColor2 { get; set; } = "";

    [Description("How hilly the land is, 0 flat to 1. 0 for floors, tables and water")]
    public double Hills { get; set; }

    public string WallColor { get; set; } = "";

    [Description("#RRGGBB of the stripe on the walls beside the road, strong")]
    public string WallStripe { get; set; } = "";

    [Description("How much the stripe shines by itself, 0 by day to 1 for neon")]
    public double WallGlow { get; set; }

    [Description("#RRGGBB high in the sky. Indoors this is the light of the room")]
    public string SkyTop { get; set; } = "";

    [Description("#RRGGBB at the horizon and of the haze")]
    public string SkyHorizon { get; set; } = "";

    [Description("#RRGGBB of the sun, the moon or the lamp")]
    public string SunColor { get; set; } = "";

    [Description("#RRGGBB that shadows lean to: a clear blue or violet, never grey")]
    public string ShadeColor { get; set; } = "";

    [Description("Degrees above the horizon, 8 to 50. 10 to 25 gives long shadows and looks best")]
    public double SunHeight { get; set; } = 18;

    [Description("Degrees around the map, -180 to 180")]
    public double SunSide { get; set; } = 20;

    [Description("1 by day, 0.35 at night")]
    public double Light { get; set; } = 1;

    [Description("0 to 1")]
    public double Haze { get; set; } = 0.3;

    [Description("0 to 1, and 0 indoors")]
    public double Clouds { get; set; } = 0.4;

    [Description("0 by day to 1 at night")]
    public double Stars { get; set; }

    [Description("What falls or floats in the air")]
    public WeatherKind Weather { get; set; }

    [Description("0 to 1")]
    public double WeatherAmount { get; set; } = 0.4;

    [Description("#RRGGBB of the lamps along the road")]
    public string LampColor { get; set; } = "";

    [Description("0 none to 1 many. 0.4 to 0.6 at night")]
    public double Lamps { get; set; }

    [Description("5 to 7 kinds of things that make the place what it is, of different sizes: one or two for beside the road, two or three around, one far on the horizon, and maybe one over the road")]
    public List<Object> Things { get; set; } = [];

    [Description("A point of the road")]
    public sealed class Spot
    {
        public double X { get; set; }

        public double Z { get; set; }

        [Description("Height in metres, 0 to 14. Gentle: at most 7 between neighbours")]
        public double Height { get; set; }
    }

    [Description("A thing, built of parts as from toy blocks. A car is 2 wide, 1.2 high and 4.4 long")]
    public sealed class Object
    {
        public string Name { get; set; } = "";

        [Description("Beside: close to the road, up to 7 from its middle and 16 high. Around: up to 26 from its middle and 48 high. Far: huge, up to 170 from its middle and 260 high. Over: a gate across the road, whose posts stand at least 14 from the middle and whose beam is at least 8 high")]
        public Place Place { get; set; }

        [Description("Beside 8 to 40, Around 6 to 50, Far 8 to 14, Over 1 to 4")]
        public int Count { get; set; } = 12;

        [Description("How much their sizes differ, 0 to 1")]
        public double Vary { get; set; } = 0.3;

        [Description("3 to 9 parts")]
        public List<Block> Parts { get; set; } = [];
    }

    [Description("A part. Ring: a hoop that stands upright, W wide, H high and D thick. Dome: the upper half of a ball. Pill: a rod with round ends along its longest side. Cone: a point at the top")]
    public sealed class Block
    {
        public Shape Shape { get; set; }

        [Description("Metres to the side from the middle of the thing")]
        public double X { get; set; }

        [Description("Metres from the ground to the lowest point of the part")]
        public double Y { get; set; }

        [Description("Metres forward, towards the road")]
        public double Z { get; set; }

        [Description("Metres wide")]
        public double W { get; set; } = 1;

        [Description("Metres high")]
        public double H { get; set; } = 1;

        [Description("Metres deep")]
        public double D { get; set; } = 1;

        [Description("Degrees it leans to the right")]
        public double Tilt { get; set; }

        [Description("#RRGGBB")]
        public string Color { get; set; } = "";

        [Description("1 shines like neon or a lit window, 0 doesn't")]
        public double Glow { get; set; }

        [Description("0 is dull like cloth or wood, 0.8 glazed, 1 polished metal or glass")]
        public double Shine { get; set; } = 0.2;
    }

    public Track ToTrack(string id, int seed) => TrackRules.Check(new Track(
        id, Name, seed,
        [.. Points.Select(p => new RoadPoint(p.X, p.Z, p.Height, Width))],
        new Surface(RoadKind, RoadColor, LineColor, KerbColor, KerbColor2, Wet),
        new Ground(Ground, GroundColor, GroundColor2, Hills),
        new Walls(WallColor, WallStripe, WallGlow),
        new Sky(SkyTop, SkyHorizon, SunColor, ShadeColor, SunHeight, SunSide, Light, Haze, Clouds, Stars),
        new Weather(Weather, WeatherAmount),
        new Lamps(LampColor, Lamps),
        [.. Things.Select(t => new Thing(t.Name, t.Place, t.Count, t.Vary, [.. t.Parts.Select(p => new Part(p.Shape, p.X, p.Y, p.Z, p.W, p.H, p.D, p.Tilt, p.Color, p.Glow, p.Shine))]))]));

    public const string Guide =
        """
        You design race tracks for a game that is beautiful to look at and fun for everybody. Somebody wishes for a track,
        and you fill in its road, its light and the things around it. Take the wish literally and push it. In a giant kitchen the cars are
        as small as crumbs, so mugs are 25 metres high and the horizon is cupboards. Whatever the wish doesn't say, choose so that the
        picture is striking.

        The things make the place. Build each so that anybody sees at once what it is: a mug is a cylinder with a ring for its handle and a
        dark disc of coffee on top, a tree is a trunk with cones or balls, a crane is two posts with a long beam. Use different colours
        within a thing, and parts that touch or overlap. Nothing floats without a reason. Things of many sizes make a place feel real.

        Colour makes the picture. Choose a few that belong together, with one light and one shade colour that differ clearly in warmth. By
        day a low warm sun looks best. At night use a deep blue, violet or green sky, never plain black, light of about 0.35, lamps, glowing
        walls and things with lit parts, and if it rains a road with wet 1.

        The road is a loop that is fun to drive: a straight long enough to catch the car ahead, then corners of different kinds.

        A wish that isn't about a place still becomes one: make the track that fits it. If the wish is hateful, sexual, cruel or names a
        real person, make a friendly track of your own instead, with a plain name. The name is in the language of the wish. It never repeats such words, and never uses the
        name of a company, a film or a game. No writing and no logos on the things.
        """;
}
