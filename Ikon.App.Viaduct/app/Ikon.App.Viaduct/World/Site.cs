/// <summary>
/// The real place the line is planned over, from public/site and private/ground.bin (scripts/build_site.py). Coordinates are
/// metres east (x) and north (y) of the site's south-west corner; heights are metres above sea level.
/// </summary>
public sealed class Site
{
    private const double BucketSize = 100;
    private const double GroundCell = 20;
    private const double BuiltCell = 2;

    private readonly float[] _terrain;
    private readonly float[] _bedrock;
    private readonly SiteGrid _bedrockGrid;
    private readonly Dictionary<long, List<int>> _buildings = new();
    private readonly Dictionary<long, List<(SiteLine Line, int Segment)>> _ways = new();
    private readonly List<(SiteArea Area, (double X0, double Y0, double X1, double Y1) Bounds)> _water = [];
    private readonly List<(double X, double Y, int Homes)> _homes = [];
    private readonly byte[] _built;
    private readonly int _builtCols;

    public SiteData Data { get; }

    public Site(byte[] site, byte[] terrain, byte[] bedrock)
    {
        Data = JsonSerializer.Deserialize<SiteData>(site, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        _terrain = Floats(terrain);
        _bedrock = Floats(bedrock);
        _bedrockGrid = new SiteGrid { Cell = GroundCell, Cols = (int)(Data.Size.W / GroundCell), Rows = (int)(Data.Size.H / GroundCell) };

        _builtCols = (int)(Data.Size.W / BuiltCell) + 1;
        _built = new byte[_builtCols * ((int)(Data.Size.H / BuiltCell) + 1)];

        for (var i = 0; i < Data.Buildings.Count; i++)
        {
            var building = Data.Buildings[i];
            building.Index = i;
            var (x0, y0, x1, y1) = Geo.Bounds(building.Rings);

            foreach (var key in BucketsOver(x0, y0, x1, y1))
            {
                Bucket(_buildings, key).Add(i);
            }

            if (building.Homes > 0)
            {
                _homes.Add((building.Cx, building.Cy, building.Homes));
            }
        }

        foreach (var way in Data.Roads.Concat(Data.Rails).Where(w => !w.Tunnel))
        {
            way.Rail = way.Cls is "rail" or "subway" or "tram" or "light_rail";

            for (var s = 0; s + 1 < way.Pts.Count; s++)
            {
                var (a, b) = (way.Pts[s], way.Pts[s + 1]);

                foreach (var key in BucketsOver(Math.Min(a[0], b[0]), Math.Min(a[1], b[1]), Math.Max(a[0], b[0]), Math.Max(a[1], b[1])))
                {
                    Bucket(_ways, key).Add((way, s));
                }
            }
        }

        foreach (var water in Data.Water)
        {
            var margin = water.W / 2;
            var (x0, y0, x1, y1) = Geo.Bounds(water.Line != null ? [water.Line] : water.Rings);
            _water.Add((water, (x0 - margin, y0 - margin, x1 + margin, y1 + margin)));
        }
    }

    /// <summary>Ground height. The sea floor is not in the data, so water reads about 0.</summary>
    public double GroundZ(double x, double y) => Bilinear(_terrain, Data.Terrain, x, y);

    /// <summary>Depth from the ground to bedrock, modelled from the soil map.</summary>
    public double BedrockDepth(double x, double y) => Bilinear(_bedrock, _bedrockGrid, x, y);

    public IEnumerable<SiteBuilding> BuildingsNear(double x, double y, double radius)
    {
        var seen = new HashSet<int>();

        foreach (var key in BucketsOver(x - radius, y - radius, x + radius, y + radius))
        {
            foreach (var i in _buildings.GetValueOrDefault(key) ?? [])
            {
                if (seen.Add(i) && Geo.DistanceToRings(Data.Buildings[i].Rings, x, y) <= radius)
                {
                    yield return Data.Buildings[i];
                }
            }
        }
    }

    /// <summary>The buildings a line through the point would hit. It passes over low sheds.</summary>
    public IEnumerable<SiteBuilding> InTheWay(double x, double y) =>
        BuildingsNear(x, y, Rules.DeckHalfWidth + Rules.BesideBuildings).Where(b => !b.LowEnoughToPassOver);

    /// <summary>Whether a line through the point would hit a building, to the nearest two metres and remembered, for searches that ask it a million times.</summary>
    public bool RoughlyBuilt(double x, double y)
    {
        var (col, row) = ((int)(x / BuiltCell), (int)(y / BuiltCell));
        var i = row * _builtCols + col;

        if (x < 0 || y < 0 || col >= _builtCols || i >= _built.Length)
        {
            return false;
        }

        if (_built[i] == 0)
        {
            _built[i] = InTheWay((col + 0.5) * BuiltCell, (row + 0.5) * BuiltCell).Any() ? (byte)2 : (byte)1;
        }

        return _built[i] == 2;
    }

    /// <summary>Streets, paths and tracks near a point, but not those in tunnels.</summary>
    public IReadOnlyDictionary<SiteLine, double> WaysNear(double x, double y, double radius)
    {
        var best = new Dictionary<SiteLine, double>();

        foreach (var key in BucketsOver(x - radius, y - radius, x + radius, y + radius))
        {
            foreach (var (way, segment) in _ways.GetValueOrDefault(key) ?? [])
            {
                var distance = Geo.DistanceToSegment(x, y, way.Pts[segment], way.Pts[segment + 1]);

                if (distance <= radius && distance < best.GetValueOrDefault(way, double.MaxValue))
                {
                    best[way] = distance;
                }
            }
        }

        return best;
    }

    public bool InWater(double x, double y) =>
        _water.Any(w => x >= w.Bounds.X0 && x <= w.Bounds.X1 && y >= w.Bounds.Y0 && y <= w.Bounds.Y1
            && (w.Area.Line != null ? Geo.DistanceToPolyline(w.Area.Line, x, y) <= w.Area.W / 2 : Geo.InRings(w.Area.Rings, x, y) && !Geo.InRings(w.Area.Holes, x, y)));

    /// <summary>The bird bay or a nature reserve at a point.</summary>
    public SiteArea? ProtectedAt(double x, double y) => Data.Protected.FirstOrDefault(p => Geo.InRings(p.Rings, x, y));

    /// <summary>Homes with a station of the given ones within a walk.</summary>
    public int HomesNear(IReadOnlyCollection<(double X, double Y)> stations, double walk) =>
        _homes.Where(h => stations.Any(s => Geo.Dist(h.X, h.Y, s.X, s.Y) <= walk)).Sum(h => h.Homes);

    public string PlaceNear(double x, double y) => Data.Places.MinBy(p => Geo.Dist(p.X, p.Y, x, y))!.Name;

    private static float[] Floats(byte[] bytes)
    {
        var values = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, values, 0, values.Length * 4);
        return values;
    }

    private static double Bilinear(float[] grid, SiteGrid g, double x, double y)
    {
        var fx = Math.Clamp(x / g.Cell - 0.5, 0, g.Cols - 1.001);
        var fy = Math.Clamp(y / g.Cell - 0.5, 0, g.Rows - 1.001);
        int c = (int)fx, r = (int)fy;
        double tx = fx - c, ty = fy - r;
        double v00 = grid[r * g.Cols + c], v10 = grid[r * g.Cols + c + 1];
        double v01 = grid[(r + 1) * g.Cols + c], v11 = grid[(r + 1) * g.Cols + c + 1];
        return (v00 * (1 - tx) + v10 * tx) * (1 - ty) + (v01 * (1 - tx) + v11 * tx) * ty;
    }

    private static List<T> Bucket<T>(Dictionary<long, List<T>> buckets, long key)
    {
        if (!buckets.TryGetValue(key, out var list))
        {
            buckets[key] = list = [];
        }

        return list;
    }

    private static IEnumerable<long> BucketsOver(double x0, double y0, double x1, double y1)
    {
        for (var r = (int)Math.Floor(y0 / BucketSize); r <= (int)Math.Floor(y1 / BucketSize); r++)
        {
            for (var c = (int)Math.Floor(x0 / BucketSize); c <= (int)Math.Floor(x1 / BucketSize); c++)
            {
                yield return ((long)r << 32) | (uint)c;
            }
        }
    }
}

public sealed class SiteData
{
    public SiteSize Size { get; set; } = new();
    public SiteGrid Terrain { get; set; } = new();
    public List<string> Sources { get; set; } = [];
    public List<SiteBuilding> Buildings { get; set; } = [];
    public List<SiteLine> Roads { get; set; } = [];
    public List<SiteLine> Rails { get; set; } = [];
    public List<SiteArea> Water { get; set; } = [];
    public List<SiteArea> Protected { get; set; } = [];
    public List<SitePlace> Places { get; set; } = [];
}

public sealed class SiteSize
{
    public double W { get; set; }
    public double H { get; set; }
}

public sealed class SiteGrid
{
    public double Cell { get; set; }
    public int Cols { get; set; }
    public int Rows { get; set; }
}

public sealed class SiteBuilding
{
    private const double FloorHeight = 3.2;
    private const double FloorAreaPerHome = 85;

    public int Index { get; set; }
    public string? Name { get; set; }
    public string Kind { get; set; } = "";
    public double H { get; set; }
    public double? Levels { get; set; }
    public double Area { get; set; }
    public bool Heritage { get; set; }
    public double Base { get; set; }
    public double Cx { get; set; }
    public double Cy { get; set; }
    public List<List<double[]>> Rings { get; set; } = [];

    public double Top => Math.Max(Base, 0) + H;

    public bool LowEnoughToPassOver => H <= 5 && !Residential;

    public bool Residential => Kind is "apartments" or "residential" or "house" or "detached" or "terrace" or "dormitory" or "semidetached_house";

    /// <summary>Homes in the building, estimated from its floor area.</summary>
    public int Homes => !Residential ? 0
        : Kind is "house" or "detached" ? 1
        : (int)Math.Max(1, Math.Round(Area * Math.Max(1, Levels ?? H / FloorHeight) / FloorAreaPerHome));

    public string Describe => Name is { Length: > 0 } ? Name : Kind switch
    {
        "apartments" or "residential" or "dormitory" => "a block of flats",
        "house" or "detached" or "semidetached_house" or "terrace" or "bungalow" => "a house",
        "allotment_house" => "an allotment cottage",
        "office" or "commercial" => "an office building",
        "retail" => "a shop",
        "industrial" or "warehouse" => "an industrial building",
        "school" or "university" or "college" or "kindergarten" => "a school",
        "garage" or "garages" or "carport" => "a garage",
        "greenhouse" => "a greenhouse",
        _ => "a building",
    };
}

/// <summary>A street, a path or a track.</summary>
public sealed class SiteLine
{
    public string? Name { get; set; }
    public string Cls { get; set; } = "";
    public double W { get; set; }
    public double Clear { get; set; }
    public bool Bridge { get; set; }
    public bool Tunnel { get; set; }
    public bool Rail { get; set; }
    public List<double[]> Pts { get; set; } = [];

    /// <summary>Whether a pier's foundation may not stand on it.</summary>
    public bool NeedsItsWidth => !Bridge && Cls is not ("cycleway" or "pedestrian" or "service" or "living_street");

    public double HalfWidth => Rail ? 3 : W / 2;
}

/// <summary>Water or a protected area: rings with holes, or a stream as a line with a width.</summary>
public sealed class SiteArea
{
    public string Kind { get; set; } = "";
    public string? Name { get; set; }
    public double W { get; set; }
    public List<List<double[]>> Rings { get; set; } = [];
    public List<List<double[]>> Holes { get; set; } = [];
    public List<double[]>? Line { get; set; }

    /// <summary>The bay kept for its birds. The other protected water is the river, which every line has to cross.</summary>
    public bool IsBirdBay => Kind == "natura" && Name?.Contains("lintuvesi", StringComparison.Ordinal) == true;
}

public sealed class SitePlace
{
    public string Name { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
}
