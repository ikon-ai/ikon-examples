using System.Reflection;

/// <summary>The real world and phrasebook of the app, and aeroplanes to put into it.</summary>
public static class Given
{
    public static World World { get; } = new(Text("world.json"), Bytes("land.bin"));

    public static Phrasebook English { get; } = Phrasebook.FromJson("en", Text("en.json"));

    public static Weather Calm { get; } = new(0, 1, 0.4f, 0, 0, 0);

    public static DateTimeOffset Dawn { get; } = new(2026, 5, 4, 6, 0, 0, TimeSpan.Zero);

    public static Fix Flying(double at, float x, float y, float z, float yaw = 0, float speed = 45, FixFlags flags = FixFlags.Trail) => new(at, x, y, z, yaw, 0, 0, speed, 0, 0.6f, flags);

    public static string Text(string name) => System.Text.Encoding.UTF8.GetString(Bytes(name));

    private static byte[] Bytes(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
