/// <summary>A value that a rule puts into something said on the radio. The phrasebook says it in the listener's language.</summary>
public abstract record Word
{
    /// <summary>A name, said as it is.</summary>
    public sealed record Name(string Text) : Word;

    /// <summary>A word that every phrasebook has, such as "left".</summary>
    public sealed record Term(string Key) : Word;

    /// <summary>A heading, said digit by digit.</summary>
    public sealed record Heading(float Degrees) : Word;

    public sealed record Number(int Value) : Word;

    /// <summary>Metres, said as kilometres when there are many.</summary>
    public sealed record Metres(float Value) : Word;

    public sealed record Minutes(int Value) : Word;

    /// <summary>Metres a second, said as kilometres an hour.</summary>
    public sealed record Speed(float Value) : Word;

    public sealed record Wind(Weather Weather) : Word;

    /// <summary>An hour of the pilot's day, such as 14:20.</summary>
    public sealed record Clock(double Hour) : Word;

    public static Word Of(Airfield airfield) => new Name(airfield.Name);

    public static Word Of(Place place) => place.Name.Length > 0 ? new Name(place.Name) : new Term($"place.{place.Id}");

    /// <summary>Which way to turn, or straight on.</summary>
    /// <param name="straight">A smaller turn than this many degrees is "straight on".</param>
    public static Word Turn(float degrees, float straight = 12) => new Term(MathF.Abs(degrees) < straight ? "straight" : degrees < 0 ? "left" : "right");

    /// <summary>Where something is, seen from the seat.</summary>
    public static Word Side(float degrees) => new Term(MathF.Abs(degrees) switch
    {
        < 30 => "ahead",
        > 140 => "behind",
        _ => degrees < 0 ? "onleft" : "onright",
    });
}
