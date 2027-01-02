using System.Security.Cryptography;
using System.Text;

namespace Planet.Rooms;

// Whoever has a room's name can enter the room, and a user id says who somebody is. So a log line has
// only a short hash of them, which is enough to find the lines about one room or person.
public static class Short
{
    public static string Hash(string? id)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id ?? "")))[..8].ToLowerInvariant();
    }
}
