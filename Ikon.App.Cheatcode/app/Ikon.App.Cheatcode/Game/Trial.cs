/// <summary>Plays the game for a few seconds with a new cheat, before anyone gets it. An AI wrote the code from anybody's words, so the code can't reach .NET and has limits on time and memory.</summary>
public static class Trial
{
    private const string Play =
        """
        for (let i = 0; i < 70; i++) {
          sim.step(1 / 30, { x: Math.sin(i / 9), z: -Math.cos(i / 14), jump: i % 20 < 8, pressed: i % 25 === 12 ? [0, 1, 2, 3] : [] });
        }
        """;

    public const string TooSlow = "It is far too slow, or a loop in it has no end";

    /// <param name="longest">How long the cheats and the playing may take together, 6 seconds when null.</param>
    /// <returns>What is wrong with the last cheat, or null when it played well.</returns>
    public static string? Run(IReadOnlyList<Cheat> cheats, TimeSpan? longest = null)
    {
        var tried = cheats[^1];

        using var stop = new CancellationTokenSource();
        using var engine = new Engine(options => options
            .CancellationToken(stop.Token)
            // Counts everything ever allocated, not what is in use: a busy world goes through some 200 MB in the trial
            .LimitMemory(1_000_000_000)
            .MaxArraySize(100_000)
            .LimitRecursion(200));

        try
        {
            engine.Execute(Cheats.Rules);
            engine.Execute("const sim = makeSim();");
            stop.CancelAfter(longest ?? TimeSpan.FromSeconds(6));

            foreach (var cheat in cheats)
            {
                // On lines of its own, so that a comment at its end can't swallow the bracket
                engine.Execute($"sim.cheat({JsonSerializer.Serialize(cheat.Id)}, (g) => {{\n{cheat.Code}\n}});");
            }

            engine.Execute(Play);
            var broken = engine.Evaluate($"sim.broken.find((b) => b.id === {JsonSerializer.Serialize(tried.Id)})?.message ?? ''").AsString();
            return broken.Length > 0 ? broken : null;
        }
        catch (Exception e) when (e is JintException or TimeoutException or InvalidOperationException)
        {
            return e is ExecutionCanceledException or TimeoutException ? TooSlow : e.Message;
        }
    }
}
