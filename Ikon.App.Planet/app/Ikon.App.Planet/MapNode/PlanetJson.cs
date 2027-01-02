namespace Planet.MapNode;

public static class PlanetJson
{
    // The map node's props cross into JavaScript, so they are serialised the way JavaScript reads
    // them. Every payload the client parses goes through these options — a PascalCase field arrives
    // as undefined on the other side and draws nothing, with no error anywhere to say why.
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value, Options);
    }
}
