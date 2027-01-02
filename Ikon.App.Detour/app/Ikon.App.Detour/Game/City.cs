/// <summary>A place that a clue can lead to. scripts/places.json is where they are chosen and described.</summary>
/// <param name="Look">What a rider sees there. The only facts the AI gets about the place.</param>
/// <param name="X">Metres east of the city's south-west corner.</param>
/// <param name="Y">Metres north of it.</param>
/// <param name="Reach">How near a rider has to come, in metres.</param>
public sealed record Place(string Id, string Name, string Kind, string Look, float X, float Y, float Reach, bool NearSea);

public readonly record struct Spot(float X, float Y)
{
    public float To(Spot other) => MathF.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y));
}

/// <summary>The places of the city and how far it is to ride between them. scripts/build_city.py checked that a bicycle gets to each.</summary>
public sealed class City
{
    // Streets are not straight lines
    private const float Detours = 1.3f;

    private readonly Dictionary<string, int> _index;
    private readonly int[][] _ride;

    public City(IReadOnlyList<Place> places, int[][] ride)
    {
        Places = places;
        _ride = ride;
        _index = places.Select((place, i) => (place.Id, i)).ToDictionary(p => p.Id, p => p.i);
    }

    public IReadOnlyList<Place> Places { get; }

    public Place? Find(string id) => _index.TryGetValue(id, out var i) ? Places[i] : null;

    /// <summary>Metres to ride from one place to another.</summary>
    public float Ride(Place from, Place to) => _ride[_index[from.Id]][_index[to.Id]];

    /// <summary>About how many metres it is to ride from anywhere to a place.</summary>
    public static float Ride(Spot from, Place to) => from.To(new Spot(to.X, to.Y)) * Detours;

    private sealed record Stored(List<Place> Places, int[][] Ride);

    public static City Read(string json)
    {
        var stored = JsonSerializer.Deserialize<Stored>(json, JsonSerializerOptions.Web)!;
        return new City(stored.Places, stored.Ride);
    }
}
