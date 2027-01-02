/// <summary>The picture of a room that a browser sends to be made into a photograph. A browser can send anything, so it is checked before an image model gets it.</summary>
public static class RoomPicture
{
    public const int LargestBytes = 3 * 1024 * 1024;

    private const string JpegUrl = "data:image/jpeg;base64,";

    /// <returns>The JPEG, or null when what came is no JPEG of a usable size.</returns>
    public static byte[]? Read(string url)
    {
        if (!url.StartsWith(JpegUrl, StringComparison.Ordinal) || url.Length - JpegUrl.Length > LargestBytes / 3 * 4 + 4)
        {
            return null;
        }

        var data = new byte[LargestBytes + 3];

        if (!Convert.TryFromBase64Chars(url.AsSpan(JpegUrl.Length), data, out var length) || length < 4 || length > LargestBytes)
        {
            return null;
        }

        // Every JPEG begins with these three bytes
        return data is [0xFF, 0xD8, 0xFF, ..] ? data[..length] : null;
    }

    /// <summary>Whether a moderation model's scores, each from 0 to 1, let the picture through.</summary>
    /// <returns>Null when the answer says nothing, which is not a pass: it names no category, or a category without a number.</returns>
    public static bool? IsHarmless(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();

        if (found.Count == 0 || found.Any(s => double.IsNaN(s.Score)))
        {
            return null;
        }

        return found.All(s => s.Score < 0.35);
    }

    /// <summary>What a model that looked at the picture must have seen: the app's own drawing of a room, and nobody in it.</summary>
    public static bool IsRoom(bool drawnRoom, bool people, bool photograph) => drawnRoom && !people && !photograph;
}
