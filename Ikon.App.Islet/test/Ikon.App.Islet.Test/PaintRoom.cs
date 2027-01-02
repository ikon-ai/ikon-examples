/// <summary>
/// One studio for all the tests of a class, and the island's ground painted once. Making a studio and painting the ground
/// are the slow parts, and a run leaves nothing for the next one, so tests can share them.
/// </summary>
public sealed class PaintRoom : IDisposable
{
    private readonly Lazy<Task<Painting>> _ground;

    public PaintRoom() => _ground = new(async () => (await Studio.PaintAsync(Studio.Read("island.js"), frames: 1, largest: 256)).Painting!);

    // Fuel stops a program after the same work on every machine. The time limit is long, so that a busy one can't reach it
    public Studio Studio { get; } = new(Studio.Limits with { TimeLimit = TimeSpan.FromSeconds(30) });

    public Task<Painting> Ground => _ground.Value;

    public void Dispose() => Studio.Dispose();
}
