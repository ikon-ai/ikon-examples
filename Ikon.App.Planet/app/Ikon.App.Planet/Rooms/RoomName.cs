using System.Security.Cryptography;

namespace Planet.Rooms;

// Whoever has a room's name can enter the room, so the name is long and random. Any other name is
// refused. The page makes the same kind of name before it connects (frontend-node/src/room.ts).
public static class RoomName
{
    public const int Length = 12;

    // No 0, 1, i, l or o, so a name read aloud or copied by hand stays the same name.
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    public static string New()
    {
        return RandomNumberGenerator.GetString(Letters, Length);
    }

    public static bool IsValid(string? name)
    {
        return name is { Length: Length } && name.All(Letters.Contains);
    }
}
