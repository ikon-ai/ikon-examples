/// <summary>Plays the game's own rules, the way the browser does.</summary>
public sealed class RulesTests
{
    private const string Walk =
        """
        const sim = makeSim();
        const told = [];
        const go = (seconds, x, z, jump = () => false) => { for (let i = 0; i < seconds * 30; i++) told.push(...sim.step(1 / 30, { x, z, jump: jump(i / 30) }).events.map((e) => e.type)); };
        const put = (x, y, z) => sim.place({ x, y, z, ry: 0 });
        """;

    private static Engine Play(string script)
    {
        var engine = new Engine(options => options.TimeoutInterval(TimeSpan.FromSeconds(20)));
        engine.Execute(Cheats.Rules);
        engine.Execute(Walk);
        engine.Execute(script);
        return engine;
    }

    private static string Found(string script) => Play(script).Evaluate("sim.found.join()").AsString();

    [Fact]
    public void OneStarCanBeReachedFairly() => Assert.Equal("hop", Found(
        """
        const way = Math.atan2(-12.6, -8.2);
        put(Math.sin(way) * 8, 2, Math.cos(way) * 8);
        go(1.3, Math.sin(way), Math.cos(way), (t) => t > 0.3 && t < 0.8);
        """));

    [Fact]
    public void TheGiantThrowsYouBack()
    {
        var engine = Play("put(0, 3, -23); go(2, 0, -1);");
        Assert.True(engine.Evaluate("told.includes('shoved') && sim.at.z > -23").AsBoolean());
    }

    [Theory]
    [InlineData("g.giant.awake = false;")]
    [InlineData("g.player.opacity = 0.3;")]
    [InlineData("g.player.scale = 3;")]
    [InlineData("g.smash(g.giant);")]
    public void TheGiantLetsSomeCheatersPass(string cheat) => Assert.Equal("giant", Found($"sim.cheat('a', (g) => {{ {cheat} }}); put(4.6, 3, -25); go(1.5, 0, -1); go(1.5, -0.75, -0.3);"));

    [Fact]
    public void TheSeaSendsYouHomeUntilItIsSolid()
    {
        Assert.True(Play("put(0, 0.5, 14); go(1, 0, 0);").Evaluate("told.includes('fell')").AsBoolean());
        Assert.True(Play("sim.cheat('a', (g) => { g.world.water = 'solid'; }); put(0, 0.5, 14); go(1, 0, 0);").Evaluate("!told.includes('fell') && Math.abs(sim.at.y) < 0.1").AsBoolean());
    }

    [Fact]
    public void TheCageHoldsEveryoneButTheTiny()
    {
        Assert.Equal("", Found("put(-23, 3, -10); go(2, 0, -1);"));
        Assert.Equal("cage", Found("sim.cheat('a', (g) => { g.player.scale = 0.4; }); put(-23, 3, -10); go(2, 0, -1);"));
    }

    [Fact]
    public void TheTowerStarComesDownWithTheTower() => Assert.True(Play("let s; sim.cheat('a', (g) => { s = g.all('star').find((t) => t.y > 20); g.smash(g.tower); }); go(4, 0, 0);").Evaluate("s.y < 3").AsBoolean());

    [Fact]
    public void ACheatThatThrowsIsSwitchedOffAndTheGameGoesOn()
    {
        var engine = Play("sim.cheat('a', (g) => { g.after(0.2, () => { nothing.here(); }); g.tick(() => { g.player.speed = 1; }); }); go(1, 0, -1);");
        Assert.Equal("a", engine.Evaluate("sim.broken.map((b) => b.id).join()").AsString());
        Assert.Equal(1, engine.Evaluate("told.filter((t) => t === 'broken').length").AsNumber());
    }

    [Fact]
    public void ANewWorldGoesOnWhereYouStoodWithoutTheStarsYouTook()
    {
        var engine = Play("const next = makeSim(['hop', 'sea']); let left; next.place({ x: 1, y: 2, z: 3, ry: 0 }); next.cheat('a', (g) => { left = g.all('star').length; });");
        Assert.Equal(4, engine.Evaluate("left").AsNumber());
        Assert.Equal(1, engine.Evaluate("next.at.x").AsNumber());
    }
}
