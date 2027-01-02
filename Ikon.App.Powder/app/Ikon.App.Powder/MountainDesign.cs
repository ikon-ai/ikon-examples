/// <summary>What the model fills in. MountainRules brings all of it within the limits.</summary>
[Description("A mountain for a snowboard run")]
public sealed class MountainDesign
{
    [Description("One to three words, in the language of the wish, at most 24 characters")]
    public string Name { get; set; } = "";

    [Description("Metres from start to finish, 900 to 1800. 1300 takes about a minute")]
    public int Length { get; set; } = 1300;

    [Description("How much the snow rolls, 0 smooth to 1 wavy")]
    public double Bumps { get; set; } = 0.5;

    [Description("5 to 8 stretches from the top to the bottom, evenly long")]
    public List<Stretch> Shape { get; set; } = [];

    [Description("For 8 to 18 gates from the top to the bottom: which side of the run each stands on, -1 left to 1 right, 0 in the middle. Going from side to side makes riders carve")]
    public List<double> Gates { get; set; } = [];

    [Description("Up to 7 jumps, at least 0.13 apart. Place them between 0.12 and 0.88")]
    public List<Ramp> Jumps { get; set; } = [];

    [Description("What stands beside the run")]
    public TreeKind Trees { get; set; }

    [Description("Main colour of the trees, #RRGGBB")]
    public string TreeColor { get; set; } = "";

    [Description("How many trees stand beside the run, 0 to 1")]
    public double TreesBeside { get; set; } = 0.6;

    [Description("How many trees stand on the run, in the way, 0 to 1. 0.15 is usual, 0.6 is a ride through a forest")]
    public double TreesOnRun { get; set; } = 0.15;

    [Description("Degrees of the sun above the horizon, 6 to 50. At night it is the moon. Low light from ahead looks best: 8 to 25")]
    public double SunHeight { get; set; } = 14;

    [Description("Degrees of the sun from straight ahead, -75 left to 75 right. -35 to 35 shows the sun")]
    public double SunSide { get; set; } = -20;

    [Description("Colour of the light, #RRGGBB")]
    public string SunColor { get; set; } = "";

    [Description("How bright the light is: 1 by day, 0.9 at dawn, 0.5 at night")]
    public double Light { get; set; } = 1;

    [Description("Colour of the sky high up, #RRGGBB")]
    public string SkyColor { get; set; } = "";

    [Description("Colour of the sky at the horizon and of the haze, #RRGGBB")]
    public string HorizonColor { get; set; } = "";

    [Description("Colour of shadows on the snow, #RRGGBB: a clear blue, violet or whatever suits, never grey")]
    public string ShadowColor { get; set; } = "";

    [Description("Colour of the snow, or of what lies there instead, such as sand or ash, #RRGGBB. Usually light")]
    public string SnowColor { get; set; } = "";

    [Description("Colour of the gates and the finish, #RRGGBB: strong, and clearly different from the snow and the trees")]
    public string GateColor { get; set; } = "";

    [Description("Colour of cracks that glow in the snow beside the run, such as lava, #RRGGBB")]
    public string GlowColor { get; set; } = "";

    [Description("How much glows, 0 to 1. 0 unless the wish calls for lava, magic or something like it")]
    public double Glow { get; set; }

    [Description("Haze, 0 to 1")]
    public double Haze { get; set; } = 0.3;

    [Description("Clouds in the sky and in the valley below, 0 to 1")]
    public double Clouds { get; set; } = 0.5;

    [Description("Stars, 0 by day to 1 at night")]
    public double Stars { get; set; }

    [Description("Northern lights, 0 to 1. Only at night")]
    public double Aurora { get; set; }

    [Description("The mountains far away")]
    public PeakKind Peaks { get; set; }

    [Description("What falls or floats in the air")]
    public WeatherKind Weather { get; set; }

    [Description("How much of it, 0 to 1")]
    public double WeatherAmount { get; set; } = 0.3;

    [Description("Wind, -1 to the left to 1 to the right")]
    public double Wind { get; set; }

    [Description("One stretch of the run")]
    public sealed class Stretch
    {
        [Description("How steep, 13 to 29 degrees")]
        public double Pitch { get; set; } = 20;

        [Description("Metres from edge to edge, 24 to 46")]
        public double Width { get; set; } = 34;

        [Description("Which way it goes, -22 left to 22 right, in degrees. Changes by at most 26 from one stretch to the next")]
        public double Turn { get; set; }
    }

    [Description("A jump")]
    public sealed class Ramp
    {
        [Description("Where, 0 at the top to 1 at the finish")]
        public double At { get; set; }

        [Description("Side of the run, -0.7 left to 0.7 right")]
        public double Side { get; set; }

        [Description("0 small to 1 huge")]
        public double Size { get; set; } = 0.5;
    }

    public Mountain ToMountain(string id, int seed) => MountainRules.Check(new Mountain(
        id, Name, seed, Length, Bumps,
        [.. Shape.Select(s => new Bend(s.Pitch, s.Width, s.Turn))],
        ReadyMountains.Spread(Gates),
        [.. Jumps.Select(j => new Jump(j.At, j.Side, j.Size))],
        new Trees(Trees, TreeColor, TreesBeside, TreesOnRun),
        new Look(SunHeight, SunSide, SunColor, Light, SkyColor, HorizonColor, ShadowColor, SnowColor, GateColor, GlowColor, Glow, Haze, Clouds, Stars, Aurora, Peaks),
        new Weather(Weather, WeatherAmount, Wind)));

    public const string Guide =
        """
        You design mountains for a snowboard game that is beautiful to look at and fun for everybody. Somebody wishes for a mountain,
        and you fill in its numbers and colours. Take the wish literally and push it: a wish for huge jumps gets five to seven of size 1, a
        calm run gets wide gentle stretches, a forest gets trees on the run. Whatever the wish doesn't say, choose so that the picture is
        striking and the ride has rhythm: carving, a jump, a steep stretch, a big jump near the end.

        Colour makes the picture. Choose a few colours that belong together, with one light and one shadow colour that differ clearly in
        warmth, as at sunrise. The sun low and ahead gives long shadows and glowing spray. At night use a deep blue, violet or green sky,
        never plain black, a pale moon and light of about 0.5, and keep the snow light enough to see the tracks.

        Examples of colours that work. Dawn: sun #FFC078, sky #4F7FC9, horizon #FFB08C, shadow #6E86D8, snow #FBF8FF. Volcano at night: sun #A9B8FF,
        sky #0A0F2C, horizon #6E2A34, shadow #2A2350, snow #8C839C, glow #FF5418 at 1. Candy: sun #FFF0CF, sky #63B9F0, horizon #FFD9EA,
        shadow #B08DE8, snow #FFE9F4.

        A wish that isn't about a mountain still becomes one: make the mountain that fits it. If the wish is hateful, sexual, cruel or names a
        real person, make a friendly mountain of your own instead, with a plain name. The name never repeats such words, and never uses
        the name of a company, a film or a game.
        """;
}
