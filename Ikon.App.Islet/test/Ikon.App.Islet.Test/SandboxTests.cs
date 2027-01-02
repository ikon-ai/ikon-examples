using Xunit;

/// <summary>
/// What a program an AI wrote cannot reach. A person's words decide what the program says, so it is treated as a
/// stranger's: it may paint, and nothing else.
/// </summary>
public sealed class SandboxTests(PaintRoom room) : IClassFixture<PaintRoom>
{
    private const string Head = "const thing = { name: \"Post\", width: 20, height: 20, lives: \"land\" };\nfunction paint(t) {\n  rect(2, 2, 4, 4, \"brick.2\");\n";

    private readonly Studio _studio = room.Studio;

    [Theory]
    // The network
    [InlineData("fetch(\"https://example.com\");")]
    [InlineData("new XMLHttpRequest();")]
    [InlineData("new WebSocket(\"wss://example.com\");")]
    // The server it runs on
    [InlineData("require(\"fs\");")]
    [InlineData("const home = process.env.HOME;")]
    [InlineData("const all = globalThis;")]
    [InlineData("const host = this;")]
    // Files and the app's functions: Islet gives a program neither
    [InlineData("files.text(\"/etc/passwd\");")]
    [InlineData("files.text(\"island.js\");")]
    [InlineData("files.write(\"out.txt\", \"x\");")]
    [InlineData("tools.anything({});")]
    // The clock and chance, so that a program paints the same picture every time
    [InlineData("const now = Date.now();")]
    [InlineData("const now = new Date();")]
    [InlineData("const now = performance.now();")]
    [InlineData("const chance = Math.random();")]
    [InlineData("setTimeout(() => 1, 1);")]
    // Code made at run time
    [InlineData("eval(\"1\");")]
    [InlineData("const made = new Function(\"return 1\");")]
    // The paint box, which keeps a picture within its size
    [InlineData("picture = () => \"AAAA\";")]
    [InlineData("run = () => 7;")]
    public async Task A_program_that_reaches_for_more_than_its_picture_is_stopped(string line)
    {
        var attempt = await _studio.PaintAsync(Head + "  " + line + "\n}", frames: 1);

        Assert.Null(attempt.Painting);
        Assert.Matches("^(CompileError|Thrown)", attempt.Problem);
    }

    [Fact]
    public async Task A_program_is_given_no_files()
    {
        var attempt = await _studio.PaintAsync(Head + "  thing.name = \"files \" + files.names().length;\n}", frames: 1);

        Assert.Equal("files 0", attempt.Painting?.Name);
    }

    [Fact]
    public async Task A_run_leaves_nothing_for_the_next_one()
    {
        const string program = "let runs = 0;\n" + Head + "  runs++;\n  thing.name = \"run \" + runs;\n}";

        var first = await _studio.PaintAsync(program, frames: 1);
        var second = await _studio.PaintAsync(program, frames: 1);

        Assert.Equal("run 1", first.Painting?.Name);
        Assert.Equal("run 1", second.Painting?.Name);
    }
}
