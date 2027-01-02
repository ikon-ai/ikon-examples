/// <summary>One piece of furniture where a person or a decorator put it.</summary>
/// <param name="X">Centre, in cm from the room's left wall.</param>
/// <param name="Y">Centre, in cm from the room's back wall towards the open front.</param>
/// <param name="Turn">Degrees clockwise seen from above. At 0 it faces the open front, at 90 the left wall.</param>
/// <param name="Color">Its cloth, or its wood when it has no cloth. Null keeps the model's own.</param>
public sealed record Piece(string Id, string Kind, double X, double Y, double Turn, string? Color = null);

public sealed record Room(string Name, string Wall, string Floor, IReadOnlyList<Piece> Pieces);

/// <summary>All that is saved: four rooms, two above two, open at the front like a dollhouse.</summary>
/// <param name="Rooms">Upstairs left, upstairs right, downstairs left, downstairs right.</param>
public sealed record House(string Outside, IReadOnlyList<Room> Rooms, bool Evening = false)
{
    public const int RoomCount = 4;

    public House With(int index, Room room) => this with { Rooms = [.. Rooms.Select((r, i) => i == index ? room : r)] };
}

/// <summary>What every room has in common, in centimetres. The browser gets these with the house.</summary>
public static class Shell
{
    public const double Width = 480;
    public const double Depth = 400;
    public const double Height = 265;

    // The window is in the back wall, and the door in the wall between the two rooms of a floor
    public const double WindowLeft = 165;
    public const double WindowRight = 315;
    public const double WindowSill = 95;
    public const double WindowTop = 220;
    public const double DoorBack = 255;
    public const double DoorFront = 345;
    public const double DoorHeight = 205;

    public static bool DoorOnRight(int room) => room % 2 == 0;
}
