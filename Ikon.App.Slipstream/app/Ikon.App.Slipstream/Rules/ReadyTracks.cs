/// <summary>The tracks that are there from the start and need no AI. Add your own here: the numbers mean what Track.cs says.</summary>
public static class ReadyTracks
{
    private static readonly ConcurrentDictionary<string, Road> _roads = new();

    public static IReadOnlyList<Track> All { get; } =
    [
        Make("coral-coast", "Coral Coast", seed: 7, width: 14,
            [(0, 0, 3), (0, 140, 3), (10, 260, 6), (90, 330, 11), (190, 300, 11), (220, 210, 6), (170, 140, 3), (210, 60, 4), (300, 20, 8), (310, -90, 11), (220, -160, 7), (90, -150, 3), (20, -90, 3)],
            new Surface(RoadKind.Asphalt, "#63636C", "#FFF6E6", "#FF5A3C", "#FFF6EA", Wet: 0),
            new Ground(GroundKind.Water, "#17A5A8", "#0B5E7C", Hills: 0),
            new Walls("#FFF1DC", "#FF5A3C", Glow: 0),
            new Sky("#1673DC", "#C9EAF2", "#FFE3AE", "#5C7CD0", SunHeight: 27, SunSide: 118, Light: 1, Haze: 0.22, Clouds: 0.5, Stars: 0),
            new Weather(WeatherKind.Clear, 0),
            new Lamps("#FFE2B0", 0),
            [
                new Thing("Palm island", Place.Around, 34, 0.6,
                [
                    new(Shape.Dome, 0, 0, 0, 20, 3.4, 17, 0, "#F2D7A0", 0, 0.05),
                    new(Shape.Pill, 0.6, 2, 0, 0.9, 11, 0.9, 9, "#9C7350", 0, 0.1),
                    new(Shape.Dome, -1, 11.4, 0, 8.4, 1.7, 2.6, 0, "#3E9A5B", 0, 0.15),
                    new(Shape.Dome, -1, 11.4, 0, 2.6, 1.7, 8.4, 0, "#2F8450", 0, 0.15),
                    new(Shape.Pill, -5, 1.6, 3, 0.7, 7.6, 0.7, -12, "#A87C56", 0, 0.1),
                    new(Shape.Dome, -4, 8.2, 3, 6.4, 1.4, 2.2, 0, "#4FAE68", 0, 0.15),
                    new(Shape.Dome, -4, 8.2, 3, 2.2, 1.4, 6.4, 0, "#3E9A5B", 0, 0.15),
                    new(Shape.Ball, 6, 0.6, -3, 4.6, 3.6, 4, 0, "#C98F73", 0, 0.05),
                ]),
                new Thing("Sailboat", Place.Around, 14, 0.4,
                [
                    new(Shape.Pill, 0, 0, 0, 9, 2.2, 3, 0, "#FFFFFF", 0, 0.7),
                    new(Shape.Box, 0, 1.5, 0, 6.6, 0.3, 2, 0, "#C58B57", 0, 0.3),
                    new(Shape.Cylinder, 0, 1.6, 0, 0.25, 12.6, 0.25, 0, "#EDE6DA", 0, 0.5),
                    new(Shape.Cone, 1.9, 2.6, 0, 5, 10.6, 0.3, 0, "#FF7A54", 0, 0.05),
                    new(Shape.Cone, -1.7, 2.6, 0, 3, 8, 0.3, 0, "#FFF4E2", 0, 0.05),
                ]),
                new Thing("Beach umbrella", Place.Beside, 16, 0.2,
                [
                    new(Shape.Cylinder, 0, 0, 0, 0.25, 5, 0.25, 0, "#FFF6EA", 0, 0.4),
                    new(Shape.Cone, 0, 4.2, 0, 6, 1.7, 6, 0, "#FFC23D", 0, 0.05),
                    new(Shape.Cone, 0, 4.7, 0, 3.6, 1.3, 3.6, 0, "#FFF6EA", 0, 0.05),
                ]),
                new Thing("Sea stack", Place.Far, 11, 0.7,
                [
                    new(Shape.Dome, 0, 0, 0, 180, 150, 130, 0, "#C98A72", 0, 0),
                    new(Shape.Dome, 70, 0, 20, 130, 84, 110, 0, "#B97862", 0, 0),
                    new(Shape.Dome, -66, 0, -10, 110, 60, 100, 0, "#D69A7E", 0, 0),
                ]),
                new Thing("Shell gate", Place.Over, 2, 0,
                [
                    new(Shape.Cylinder, -15, 0, 0, 1.6, 12, 1.6, 0, "#FFF1DC", 0, 0.3),
                    new(Shape.Cylinder, 15, 0, 0, 1.6, 12, 1.6, 0, "#FFF1DC", 0, 0.3),
                    new(Shape.Box, 0, 10, 0, 33, 2.8, 1.2, 0, "#FF5A3C", 0, 0.35),
                    new(Shape.Ball, -15, 11.6, 0, 3, 3, 3, 0, "#FFC23D", 0, 0.6),
                    new(Shape.Ball, 15, 11.6, 0, 3, 3, 3, 0, "#FFC23D", 0, 0.6),
                ]),
            ]),

        Make("neon-harbour", "Neon Harbour", seed: 23, width: 14,
            [(0, 0, 0), (0, 160, 0), (40, 250, 0), (130, 260, 0), (170, 190, 0), (250, 170, 0), (330, 210, 0), (400, 160, 0), (390, 60, 0), (300, 20, 0), (270, -70, 0), (170, -100, 0), (60, -100, 0)],
            new Surface(RoadKind.Asphalt, "#32364A", "#F4F1FF", "#FF2E7E", "#F4F1FF", Wet: 1),
            new Ground(GroundKind.Tiles, "#2A2D3A", "#20222D", Hills: 0),
            new Walls("#2E3242", "#23E5D0", Glow: 1),
            new Sky("#0B1030", "#4B2A5E", "#9FB4FF", "#26264E", SunHeight: 34, SunSide: 60, Light: 0.35, Haze: 0.5, Clouds: 0.7, Stars: 0.1),
            new Weather(WeatherKind.Rain, 0.7),
            new Lamps("#FFB45E", 0.55),
            [
                new Thing("Containers", Place.Beside, 30, 0.15,
                [
                    new(Shape.Box, 0, 0, 0, 11, 3.6, 4, 0, "#D9502F", 0, 0.3),
                    new(Shape.Box, -0.6, 3.6, 0.2, 11, 3.6, 4, 0, "#1E8FA6", 0, 0.3),
                    new(Shape.Box, 0.8, 7.2, -0.2, 11, 3.6, 4, 0, "#E0A32E", 0, 0.3),
                    new(Shape.Box, 0, 5, 2.3, 7, 0.4, 0.3, 0, "#FF2E7E", 1, 0),
                ]),
                new Thing("Neon sign", Place.Beside, 22, 0.25,
                [
                    new(Shape.Cylinder, 0, 0, 0, 0.5, 9, 0.5, 0, "#4A4F63", 0, 0.7),
                    new(Shape.Ring, 0, 8.6, 0, 6, 6, 0.5, 0, "#23E5D0", 1, 0),
                    new(Shape.Ring, 0, 9.6, 0, 4, 4, 0.4, 0, "#FF2E7E", 1, 0),
                    new(Shape.Ball, 0, 10.8, 0, 1.6, 1.6, 1.6, 0, "#FFE36E", 1, 0),
                ]),
                new Thing("Crane", Place.Around, 9, 0.2,
                [
                    new(Shape.Box, -8, 0, 0, 1.6, 34, 1.6, 0, "#E8552E", 0, 0.4),
                    new(Shape.Box, 8, 0, 0, 1.6, 34, 1.6, 0, "#E8552E", 0, 0.4),
                    new(Shape.Box, 0, 32, 0, 46, 2.2, 2.6, 0, "#E8552E", 0, 0.4),
                    new(Shape.Box, 6, 34, 0, 5, 4, 4, 0, "#2E3242", 0, 0.5),
                    new(Shape.Box, 6, 35, 2.1, 4, 1.8, 0.2, 0, "#FFD98A", 1, 0),
                    new(Shape.Ball, -22, 34, 0, 1.4, 1.4, 1.4, 0, "#FF3B3B", 1, 0),
                    new(Shape.Ball, 22, 34, 0, 1.4, 1.4, 1.4, 0, "#FF3B3B", 1, 0),
                ]),
                new Thing("Ship", Place.Around, 5, 0.2,
                [
                    new(Shape.Box, 0, 0, 0, 50, 9, 13, 0, "#7A2436", 0, 0.4),
                    new(Shape.Box, 0, 9, 0, 48, 1, 12, 0, "#D8D4E6", 0, 0.4),
                    new(Shape.Box, -17, 10, 0, 9, 12, 10, 0, "#D8D4E6", 0, 0.4),
                    new(Shape.Box, -12.4, 13, 0, 0.3, 1.4, 8, 0, "#FFD98A", 1, 0),
                    new(Shape.Box, -12.4, 17, 0, 0.3, 1.4, 8, 0, "#FFD98A", 1, 0),
                    new(Shape.Cylinder, -18, 22, 0, 4, 6, 4, 0, "#23E5D0", 0.35, 0.3),
                ]),
                new Thing("Tower", Place.Far, 16, 0.7,
                [
                    new(Shape.Box, 0, 0, 0, 60, 210, 50, 0, "#1D2140", 0, 0.5),
                    new(Shape.Box, 0, 40, 25.5, 44, 3, 1, 0, "#FFB45E", 0.9, 0),
                    new(Shape.Box, 0, 90, 25.5, 44, 3, 1, 0, "#23E5D0", 0.9, 0),
                    new(Shape.Box, 0, 140, 25.5, 44, 3, 1, 0, "#FF2E7E", 0.9, 0),
                    new(Shape.Box, 52, 0, 10, 40, 130, 40, 0, "#232850", 0, 0.5),
                    new(Shape.Box, 52, 60, 30.5, 26, 3, 1, 0, "#9FB4FF", 0.9, 0),
                    new(Shape.Box, 52, 100, 30.5, 26, 3, 1, 0, "#FFB45E", 0.9, 0),
                ]),
                new Thing("Light gate", Place.Over, 4, 0,
                [
                    new(Shape.Box, -14.5, 0, 0, 0.9, 10, 0.9, 0, "#2E3242", 0, 0.6),
                    new(Shape.Box, 14.5, 0, 0, 0.9, 10, 0.9, 0, "#2E3242", 0, 0.6),
                    new(Shape.Box, 0, 9.4, 0, 30, 0.5, 0.5, 0, "#FF2E7E", 1, 0),
                    new(Shape.Box, 0, 10.6, 0, 30, 0.5, 0.5, 0, "#23E5D0", 1, 0),
                ]),
            ]),

        Make("breakfast-table", "Breakfast Table", seed: 41, width: 14.5,
            [(0, 0, 0), (0, 130, 0), (50, 220, 2), (150, 220, 7), (190, 140, 9), (260, 90, 6), (350, 120, 2), (420, 60, 0), (400, -50, 0), (300, -80, 2), (230, -20, 4), (150, -20, 3), (110, -110, 0), (30, -110, 0)],
            new Surface(RoadKind.Planks, "#C98F55", "#FFF7E8", "#E23D3D", "#FFFFFF", Wet: 0),
            new Ground(GroundKind.Checks, "#FFFFFF", "#7FB6E6", Hills: 0),
            new Walls("#FFF3D6", "#E23D3D", Glow: 0),
            new Sky("#FFE7BE", "#FFF3DC", "#FFE3A6", "#A98FC0", SunHeight: 30, SunSide: 55, Light: 1, Haze: 0.35, Clouds: 0, Stars: 0),
            new Weather(WeatherKind.Clear, 0),
            new Lamps("#FFE2B0", 0),
            [
                new Thing("Mug", Place.Around, 13, 0.3,
                [
                    new(Shape.Cylinder, 0, 0, 0, 24, 27, 24, 0, "#E8583E", 0, 0.85),
                    new(Shape.Cylinder, 0, 26.6, 0, 21, 0.6, 21, 0, "#4A2A1A", 0, 0.9),
                    new(Shape.Ring, 15, 5, 0, 15, 17, 3.4, 0, "#E8583E", 0, 0.85),
                    new(Shape.Cylinder, 0, 10, 0, 24.3, 5, 24.3, 0, "#FFF3D6", 0, 0.85),
                ]),
                new Thing("Toast", Place.Around, 10, 0.25,
                [
                    new(Shape.Box, 0, 0, 0, 26, 4, 24, 0, "#B9793F", 0, 0.05),
                    new(Shape.Box, 0, 3.9, 0, 23, 0.6, 21, 0, "#F0C987", 0, 0.05),
                    new(Shape.Box, 2, 4.4, 1, 8, 2.4, 8, 0, "#FFE48A", 0, 0.7),
                    new(Shape.Dome, -5, 4.3, -3, 13, 1.6, 11, 0, "#C4204A", 0, 0.95),
                ]),
                new Thing("Egg", Place.Beside, 14, 0.2,
                [
                    new(Shape.Cylinder, 0, 0, 0, 5, 1, 5, 0, "#5AA9A0", 0, 0.8),
                    new(Shape.Cylinder, 0, 1, 0, 2, 2, 2, 0, "#5AA9A0", 0, 0.8),
                    new(Shape.Cylinder, 0, 3, 0, 6, 3, 6, 0, "#5AA9A0", 0, 0.8),
                    new(Shape.Ball, 0, 3.6, 0, 6.4, 8.6, 6.4, 0, "#F3D9BC", 0, 0.4),
                ]),
                new Thing("Orange", Place.Around, 13, 0.4,
                [
                    new(Shape.Ball, 0, 0, 0, 20, 19, 20, 0, "#FF9422", 0, 0.45),
                    new(Shape.Cylinder, 0, 18.4, 0, 1.4, 1.6, 1.4, 0, "#5B7F3A", 0, 0.1),
                    new(Shape.Dome, 3.4, 18.8, 0, 7, 0.9, 3, 0, "#5FA046", 0, 0.3),
                ]),
                new Thing("Spoon", Place.Beside, 9, 0.2,
                [
                    new(Shape.Dome, 0, 0, 0, 6, 1.6, 9, 0, "#D8DDE3", 0, 1),
                    new(Shape.Box, 0, 0.6, -9, 1.4, 0.8, 10, 0, "#D8DDE3", 0, 1),
                ]),
                new Thing("Milk", Place.Around, 5, 0.1,
                [
                    new(Shape.Box, 0, 0, 0, 20, 34, 20, 0, "#FFFFFF", 0, 0.5),
                    new(Shape.Box, 0, 8, 0, 20.4, 12, 20.4, 0, "#3E8FD0", 0, 0.5),
                    new(Shape.Box, 0, 34, 0, 20, 8, 5, 0, "#F2F6FA", 0, 0.5),
                    new(Shape.Cylinder, 0, 38, 4, 7, 4, 7, 0, "#E23D3D", 0, 0.6),
                ]),
                new Thing("Kitchen wall", Place.Far, 14, 0.2,
                [
                    new(Shape.Box, 0, 0, 0, 230, 90, 60, 0, "#8FBFA8", 0, 0.3),
                    new(Shape.Box, 0, 90, 0, 240, 8, 74, 0, "#E9D3B0", 0, 0.6),
                    new(Shape.Box, 0, 170, -10, 230, 90, 40, 0, "#A9D2BC", 0, 0.3),
                    new(Shape.Ball, -50, 48, 31, 9, 9, 9, 0, "#E9B84A", 0, 1),
                    new(Shape.Ball, 50, 48, 31, 9, 9, 9, 0, "#E9B84A", 0, 1),
                    new(Shape.Cylinder, 60, 98, 0, 46, 50, 46, 0, "#E8583E", 0, 0.9),
                ]),
            ]),

        Make("pine-pass", "Pine Pass", seed: 12, width: 13.5,
            [(0, 0, 0), (0, 150, 4), (-60, 240, 10), (-20, 330, 16), (90, 340, 17), (150, 260, 12), (120, 170, 7), (180, 100, 5), (290, 120, 9), (350, 40, 12), (300, -60, 8), (190, -50, 3), (110, -120, 0), (20, -100, 0)],
            new Surface(RoadKind.Asphalt, "#555A6A", "#FFF1D6", "#E33B4E", "#FFFFFF", Wet: 0.25),
            new Ground(GroundKind.Snow, "#EEF3FF", "#D5E0F7", Hills: 0.8),
            new Walls("#6B4A3A", "#FFC23D", Glow: 0.25),
            new Sky("#3B5FA8", "#FFB59A", "#FFC890", "#5C6FBF", SunHeight: 10, SunSide: -35, Light: 0.9, Haze: 0.45, Clouds: 0.6, Stars: 0.25),
            new Weather(WeatherKind.Snow, 0.4),
            new Lamps("#FFC06A", 0.4),
            [
                new Thing("Pine", Place.Around, 60, 0.6,
                [
                    new(Shape.Cylinder, 0, 0, 0, 1.4, 4, 1.4, 0, "#5B4034", 0, 0),
                    new(Shape.Cone, 0, 3, 0, 10, 9, 10, 0, "#2C5A50", 0, 0.05),
                    new(Shape.Cone, 0, 8, 0, 8, 8, 8, 0, "#336A5C", 0, 0.05),
                    new(Shape.Cone, 0, 13, 0, 5.6, 8, 5.6, 0, "#EAF2FF", 0, 0.15),
                ]),
                new Thing("Roadside pine", Place.Beside, 44, 0.4,
                [
                    new(Shape.Cylinder, 0, 0, 0, 0.8, 2.4, 0.8, 0, "#5B4034", 0, 0),
                    new(Shape.Cone, 0, 1.6, 0, 5.4, 6, 5.4, 0, "#2C5A50", 0, 0.05),
                    new(Shape.Cone, 0, 5, 0, 4.2, 6, 4.2, 0, "#EAF2FF", 0, 0.15),
                ]),
                new Thing("Cabin", Place.Around, 9, 0.2,
                [
                    new(Shape.Box, 0, 0, 0, 14, 7, 11, 0, "#8A4B34", 0, 0.05),
                    new(Shape.Box, -3.9, 7.4, 0, 10.4, 1, 13, 38, "#F4F8FF", 0, 0.1),
                    new(Shape.Box, 3.9, 7.4, 0, 10.4, 1, 13, -38, "#F4F8FF", 0, 0.1),
                    new(Shape.Box, -3.6, 2.4, 5.6, 2.6, 2.6, 0.2, 0, "#FFC76B", 1, 0),
                    new(Shape.Box, 3.6, 2.4, 5.6, 2.6, 2.6, 0.2, 0, "#FFC76B", 1, 0),
                    new(Shape.Box, 4, 8, -3, 1.8, 6, 1.8, 0, "#6A5A58", 0, 0),
                ]),
                new Thing("Peak", Place.Far, 14, 0.6,
                [
                    new(Shape.Cone, 0, 0, 0, 300, 250, 260, 0, "#6E7FB4", 0, 0),
                    new(Shape.Cone, 0, 150, 0, 122, 102, 106, 0, "#F4F6FF", 0, 0.05),
                    new(Shape.Cone, 110, 0, 20, 210, 160, 200, 0, "#7F8FC2", 0, 0),
                ]),
                new Thing("Ski gate", Place.Over, 2, 0,
                [
                    new(Shape.Cylinder, -14.6, 0, 0, 1.2, 11, 1.2, 0, "#8A4B34", 0, 0),
                    new(Shape.Cylinder, 14.6, 0, 0, 1.2, 11, 1.2, 0, "#8A4B34", 0, 0),
                    new(Shape.Box, 0, 9, 0, 32, 2, 1, 0, "#E33B4E", 0, 0.2),
                    new(Shape.Box, 0, 11, 0, 32, 0.6, 1.6, 0, "#F4F8FF", 0, 0.1),
                ]),
            ]),
    ];

    public static Track? Find(string id) => All.FirstOrDefault(t => t.Id == id);

    /// <summary>A ready track with its road, which is worked out only once.</summary>
    public static Road? Road(string id) => Find(id) is { } track ? _roads.GetOrAdd(id, _ => new Road(track)) : null;

    private static Track Make(string id, string name, int seed, double width, (double X, double Z, double Y)[] points, Surface road, Ground ground, Walls walls, Sky sky, Weather weather, Lamps lamps, Thing[] things) =>
        TrackRules.Check(new Track(id, name, seed, [.. points.Select(p => new RoadPoint(p.X, p.Z, p.Y, width))], road, ground, walls, sky, weather, lamps, things));
}
