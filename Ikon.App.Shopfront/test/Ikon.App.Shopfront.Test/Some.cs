/// <summary>A small campaign and small photos for the tests.</summary>
internal static class Some
{
    public static Look Look { get; } = new(Typeface.Fraunces, Setting.Calm, Shape.Arch, Palette.Of("#FFF6E5", "#2A1A1A", "#205040", "#F0A030")!);

    public static Campaign Campaign(params string[] languages) => new(
        new Product(new Picture("photo.jpg", "/photo.jpg", 100, 100), new Picture("cutout.png", "/cutout.png", 50, 50), new Area(0.2, 0.2, 0.7, 0.7), new Span(0.1, 0.9), Light.Left, Angle.Level, Truth.Photo, "mug", ["a white mug", "one round handle"], "Aamu 3 dl"),
        new Idea("A quiet morning.", "calm", "A table by a window"),
        Look,
        [.. (languages.Length == 0 ? ["en"] : languages).Select(Copy)],
        new Dictionary<PieceId, string> { [PieceId.Hero] = "hero-1", [PieceId.Post] = "post-1", [PieceId.Story] = "story-1" },
        [],
        "");

    public static Copy Copy(string language) => new(language, Enum.GetValues<Slot>().ToDictionary(s => s, s => $"{s} in {language}"));

    /// <summary>A picture painted by a function of each pixel's place.</summary>
    public static Pixels Pixels(int width, int height, Func<int, int, (int R, int G, int B, int A)> paint)
    {
        var rgba = new byte[width * height * 4];

        for (var i = 0; i < width * height; i++)
        {
            var (r, g, b, a) = paint(i % width, i / width);
            (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = ((byte)r, (byte)g, (byte)b, (byte)a);
        }

        return new Pixels(rgba, width, height);
    }

    public static byte[] Mask(int width, int height, Func<int, int, bool> isIn) => [.. Enumerable.Range(0, width * height).Select(i => isIn(i % width, i / width) ? (byte)255 : (byte)0)];
}
