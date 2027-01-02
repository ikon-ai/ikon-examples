public sealed class CheatsTests
{
    private static Cheat Made(string code, string id = "a", bool on = true) => new(id, "Name", "words", code, on);

    // Longer than any machine needs, so that only a loop without an end reaches a limit
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    private static void Refused(string? problem)
    {
        Assert.NotNull(problem);
        Assert.NotEqual(Trial.TooSlow, problem);
    }

    [Fact]
    public void AGoodCheatPassesItsTrial() => Assert.Null(Trial.Run([Made("g.player.jumps = 3; g.button('Boo', () => g.smash(g.find('tree'))); // done")], Long));

    [Theory]
    [InlineData("g.player.speed = ;")]
    [InlineData("g.nothing.here = 1;")]
    [InlineData("g.button('Boo', () => { missing(); });")]
    [InlineData("throw new Error('no');")]
    public void ABadCheatFailsItsTrial(string code) => Refused(Trial.Run([Made(code)], Long));

    [Theory]
    [InlineData("while (true) { }")]
    [InlineData("g.tick(() => { for (;;) { } });")]
    public void ALoopWithoutAnEndIsStopped(string code) => Assert.Equal(Trial.TooSlow, Trial.Run([Made(code)], TimeSpan.FromMilliseconds(50)));

    [Fact]
    public void OnlyTheNewCheatIsOnTrial() => Assert.Null(Trial.Run([Made("throw new Error('old');", "old"), Made("g.player.speed = 9;", "new")], Long));

    [Fact]
    public void ACheatReachesNothingOfTheServer() => Refused(Trial.Run([Made("System.IO.File.ReadAllText('/etc/hosts');")], Long));

    /// <summary>What a cheat finds when it looks around, told through the one thing that comes out of a trial.</summary>
    private static string? Found(string looking) => Trial.Run([Made($"throw new Error('found ' + {looking});")], Long);

    // The server's files, programs and types; the network; a browser's storage; a page; other code; clocks that outlive the game
    private static readonly string[] Outside =
    [
        "System", "importNamespace", "clr", "host", "require", "process", "module", "fetch", "XMLHttpRequest", "WebSocket", "EventSource", "navigator", "importScripts",
        "localStorage", "sessionStorage", "indexedDB", "caches", "document", "window", "self", "parent", "location", "postMessage", "Worker", "setTimeout", "setInterval",
    ];

    [Fact]
    public void ACheatFindsNoWayOutOfTheGame()
    {
        var names = JsonSerializer.Serialize(Outside);

        Assert.Equal("found ", Found($"[{string.Join(", ", Outside.Select(n => $"typeof {n}"))}].map((t, i) => t === 'undefined' ? '' : {names}[i]).join('')"));
        Assert.Equal("found ", Found($"{names}.filter((n) => n in globalThis || n in Function('return this')() || n in g).join()"));
    }

    [Fact]
    public void OneTrialLeavesNothingForTheNext()
    {
        Assert.Null(Trial.Run([Made("globalThis.left = 1; Object.prototype.left = 1; String.prototype.left = 1; g.player.left = 1; sim.left = 1;")], Long));

        Assert.Equal("found undefined undefined undefined undefined undefined", Found("[typeof left, typeof ({}).left, typeof ''.left, typeof g.player.left, typeof sim.left].join(' ')"));
    }

    [Fact]
    public void AFullWorldLetsItsOldestCheatGo()
    {
        var full = Enumerable.Range(0, Cheats.Most).Select(i => Made("", $"{i}")).ToList();
        var after = Cheats.With(full, Made("", "new"), "");
        Assert.Equal(Cheats.Most, after.Count);
        Assert.Equal(("1", "new"), (after[0].Id, after[^1].Id));
    }

    [Fact]
    public void AChangedCheatTakesThePlaceOfTheOldOne() => Assert.Equal(["b", "new"], Cheats.With([Made(""), Made("", "b")], Made("", "new"), "a").Select(c => c.Id));

    [Fact]
    public void TheGameGetsOnlyTheCheatsThatAreOn() => Assert.Equal("b", Assert.Single(JsonDocument.Parse(Cheats.ForGame([Made("", on: false), Made("", "b")])).RootElement.EnumerateArray()).GetProperty("id").GetString());
}
