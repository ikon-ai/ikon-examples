/// <summary>The mountains that are there from the start. Add your own here: the numbers mean what Mountain.cs says.</summary>
public static class ReadyMountains
{
    public static IReadOnlyList<Mountain> All { get; } =
    [
        Make("first-light", "First Light", seed: 11, length: 1350, bumps: 0.45,
            shape: [new(17, 38, 0), new(22, 34, 14), new(19, 30, -12), new(26, 34, 8), new(20, 32, -14), new(23, 36, 6), new(17, 40, 0)],
            gates: [0.5, -0.5, 0.6, -0.3, 0.2, -0.6, 0.5, -0.5, 0.4, -0.5, 0.6, -0.4, 0.2, 0],
            jumps: [new(0.24, 0.1, 0.4), new(0.5, -0.1, 0.8), new(0.78, 0, 1)],
            new Trees(TreeKind.Pine, "#2F5A50", 0.62, 0.14),
            new Look(SunHeight: 11, SunSide: -20, Sun: "#FFC078", Light: 1, Sky: "#4F7FC9", Horizon: "#FFB08C", Shade: "#6E86D8", Snow: "#FBF8FF", Accent: "#E8215B",
                Glow: "#FFFFFF", GlowAmount: 0, Haze: 0.34, Clouds: 0.75, Stars: 0.12, Aurora: 0, PeakKind.Alps),
            new Weather(WeatherKind.Snow, 0.16, 0.2)),

        Make("night-fire", "Night Fire", seed: 29, length: 1400, bumps: 0.6,
            shape: [new(20, 36, 0), new(26, 30, -16), new(22, 28, 10), new(28, 34, 18), new(21, 30, -8), new(25, 36, -4), new(18, 40, 0)],
            gates: [-0.4, 0.5, -0.6, 0.4, 0, 0.6, -0.5, 0.5, -0.6, 0.3, -0.3, 0.6, -0.4, 0],
            jumps: [new(0.3, 0, 0.6), new(0.56, 0.2, 0.9), new(0.82, 0, 1)],
            new Trees(TreeKind.Bare, "#2B2028", 0.45, 0.12),
            new Look(SunHeight: 26, SunSide: 30, Sun: "#A9B8FF", Light: 0.5, Sky: "#0A0F2C", Horizon: "#6E2A34", Shade: "#2A2350", Snow: "#8C839C", Accent: "#FFB52E",
                Glow: "#FF5418", GlowAmount: 1, Haze: 0.42, Clouds: 0.3, Stars: 0.9, Aurora: 0, PeakKind.Volcano),
            new Weather(WeatherKind.Embers, 0.75, 0.25)),

        Make("sugar-bowl", "Sugar Bowl", seed: 5, length: 1300, bumps: 0.8,
            shape: [new(18, 40, 0), new(23, 38, -10), new(20, 40, 12), new(25, 38, -8), new(20, 42, 8), new(18, 44, 0)],
            gates: [0.3, -0.3, 0, 0.3, 0, -0.3, 0.2, 0, 0.3, 0, -0.2, 0.2, 0],
            jumps: [new(0.19, 0, 0.7), new(0.41, 0.1, 0.9), new(0.63, -0.1, 1), new(0.86, 0, 1)],
            new Trees(TreeKind.Candy, "#FF5C8D", 0.5, 0.1),
            new Look(SunHeight: 30, SunSide: 34, Sun: "#FFF0CF", Light: 1, Sky: "#63B9F0", Horizon: "#FFD9EA", Shade: "#B08DE8", Snow: "#FFE9F4", Accent: "#0F9E95",
                Glow: "#FFFFFF", GlowAmount: 0, Haze: 0.1, Clouds: 0.5, Stars: 0, Aurora: 0, PeakKind.Domes),
            new Weather(WeatherKind.Petals, 0.4, 0.3)),

        Make("northern-quiet", "Northern Quiet", seed: 47, length: 1300, bumps: 0.35,
            shape: [new(16, 34, 0), new(20, 28, 12), new(23, 26, -14), new(19, 28, 14), new(24, 30, -6), new(17, 36, 0)],
            gates: [-0.5, 0.5, -0.4, 0.6, -0.6, 0.4, -0.5, 0.5, -0.3, 0.5, -0.5, 0.3, 0],
            jumps: [new(0.38, 0, 0.5), new(0.7, 0.1, 0.8)],
            new Trees(TreeKind.Pine, "#21463F", 0.95, 0.34),
            new Look(SunHeight: 20, SunSide: -32, Sun: "#C4D6FF", Light: 0.55, Sky: "#081633", Horizon: "#215066", Shade: "#243F78", Snow: "#E4EEFF", Accent: "#FFC93A",
                Glow: "#8FFFD2", GlowAmount: 0, Haze: 0.3, Clouds: 0.25, Stars: 1, Aurora: 1, PeakKind.Alps),
            new Weather(WeatherKind.Snow, 0.4, -0.15)),
    ];

    public static Mountain? Find(string id) => All.FirstOrDefault(m => m.Id == id);

    private static Mountain Make(string id, string name, int seed, int length, double bumps, Bend[] shape, double[] gates, Jump[] jumps, Trees trees, Look look, Weather weather) =>
        MountainRules.Check(new Mountain(id, name, seed, length, bumps, shape, Spread(gates), jumps, trees, look, weather));

    /// <summary>Gates at even distances down the run, each on its side.</summary>
    public static IReadOnlyList<Gate> Spread(IReadOnlyList<double> sides) => [.. sides.Select((side, i) => new Gate(0.06 + 0.9 * i / Math.Max(1, sides.Count - 1), side))];
}
