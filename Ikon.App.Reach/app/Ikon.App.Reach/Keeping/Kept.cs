/// <summary>Where and when a person starts, and how long they travel.</summary>
/// <param name="Start">Seconds after midnight.</param>
public sealed record Trip(double Lat, double Lon, int Start, int Minutes);

/// <summary>What is kept of a person: their trip and the changes they made to the city.</summary>
public sealed record Kept(Trip Trip, IReadOnlyList<Change> Changes)
{
    // The railway station, at eight in the morning
    public static readonly Kept First = new(new Trip(60.17115, 24.94144, 8 * 3600, 30), []);

    /// <summary>Whether it is what everybody starts with, which nobody needs to keep.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFirst => Trip == First.Trip && Changes.Count == 0;
}
