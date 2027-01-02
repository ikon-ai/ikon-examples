using Xunit;

public sealed class PaintingTests(PaintRoom room) : IClassFixture<PaintRoom>
{
    private const string Head = "const thing = { name: \"Post\", width: 20, height: 20, lives: \"land\" };\nfunction paint(t) {\n";

    private readonly Studio _studio = room.Studio;

    public static TheoryData<string> FirstThings() => new(Island.Fresh().Things.Select(thing => thing.Id));

    [Theory]
    [MemberData(nameof(FirstThings))]
    public async Task What_stands_on_a_new_island_can_be_painted_and_fits_where_it_stands(string id)
    {
        var thing = Island.Fresh().Things.Single(t => t.Id == id);
        var ground = await room.Ground;
        var (painting, problem) = await _studio.PaintAsync(thing.Program, frames: 1);

        Assert.Null(problem);
        Assert.True(new Island(ground).Fits(painting!, thing.X, thing.Y), $"{painting!.Name} does not fit at {thing.X}, {thing.Y}");
    }

    [Fact]
    public async Task A_thing_that_moves_keeps_its_frames_and_a_still_one_keeps_one()
    {
        var still = await _studio.PaintAsync(Head + "  rect(2, 2, 4, 4, \"brick.2\");\n}");
        var moving = await _studio.PaintAsync(Head + "  rect(2 + Math.round(t * 8), 2, 4, 4, \"brick.2\");\n}");

        Assert.Single(still.Painting!.Frames);
        Assert.Equal(Studio.FramesPerLoop, moving.Painting!.Frames.Count);
    }

    [Fact]
    public async Task A_mistake_is_reported_on_the_programs_own_line()
    {
        var attempt = await _studio.PaintAsync(Head + "  rect(2, 2, 4, 4, \"brick.2\");\n  recta(1);\n}");

        Assert.Null(attempt.Painting);
        Assert.Contains("on line 4", attempt.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_program_that_paints_nothing_gives_a_problem()
    {
        var attempt = await _studio.PaintAsync(Head + "  let i = 1;\n  i++;\n}", frames: 1);

        Assert.Null(attempt.Painting);
        Assert.StartsWith("Nothing was painted", attempt.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_program_that_never_ends_is_stopped()
    {
        using var studio = new Studio(Studio.Limits with { TimeLimit = TimeSpan.FromSeconds(30), Fuel = 50_000_000 });
        var attempt = await studio.PaintAsync(Head + "  while (true) { rect(1, 1, 2, 2, \"brick.2\"); }\n}", frames: 1);

        Assert.Null(attempt.Painting);
        Assert.StartsWith("OutOfFuel", attempt.Problem, StringComparison.Ordinal);
    }

    [Theory]
    // The paint box sets the size, but a program can change the paint box under itself
    [InlineData("W = 400; H = 400; pixels = new Uint8Array(W * H); rect(2, 2, 4, 4, \"brick.2\");", "The picture is 400 by 400")]
    [InlineData("rect(2, 2, 4, 4, \"brick.2\"); W = 0;", "The picture is 0 by 20")]
    [InlineData("rect(2, 2, 4, 4, \"brick.2\"); thing.lives = \"everywhere\";", "lives must be one of")]
    public async Task A_picture_the_paint_box_would_not_give_is_refused(string strokes, string problem)
    {
        var attempt = await _studio.PaintAsync(Head + "  " + strokes + "\n}", frames: 1);

        Assert.Null(attempt.Painting);
        Assert.StartsWith(problem, attempt.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_program_cannot_give_more_frames_than_it_was_asked_for()
    {
        var attempt = await _studio.PaintAsync("let turn = 0;\n" + Head + "  rect(2 + turn++, 2, 4, 4, \"brick.2\");\n}", frames: 2);

        Assert.Equal(2, attempt.Painting!.Frames.Count);
    }

    [Theory]
    [InlineData(4, 4, "AAAAAAAAAAAAAAAA", 1, true)]
    [InlineData(4, 4, "AAAA", 1, false)] // a frame shorter than the picture
    [InlineData(4, 4, "AAAAAAAAAAAAAAA<", 1, false)] // a letter the paint box doesn't have
    [InlineData(4, 4, "AAAAAAAAAAAAAAAA", 3, false)] // more frames than were asked for
    public void A_picture_is_checked_before_anybody_gets_it(int width, int height, string frame, int count, bool isGood)
    {
        var painting = new Painting("Post", "land", width, height, [.. Enumerable.Repeat(frame, count)]);

        Assert.Equal(isGood, Studio.WhyNot(painting, frames: 2, largest: 96) == null);
    }

    [Fact]
    public async Task A_long_name_is_cut()
    {
        var attempt = await _studio.PaintAsync(Head + "  rect(2, 2, 4, 4, \"brick.2\");\n  thing.name = \"" + new string('n', 500) + "\";\n}", frames: 1);

        Assert.Equal(40, attempt.Painting!.Name.Length);
    }

    [Fact]
    public async Task What_goes_to_a_log_about_a_failed_program_quotes_nothing_from_it()
    {
        var attempt = await _studio.PaintAsync(Head + "  throw new Error(\"the grave of my father\");\n}", frames: 1);

        Assert.Contains("the grave of my father", attempt.Problem, StringComparison.Ordinal);
        Assert.Equal("Thrown", attempt.Kind);
    }

    [Theory]
    // Inside a call, a string or a comment, what is not finished is left out
    [InlineData("  rect(2, 2, 4, 4, \"brick.2\");\n  rect(9, 9, 4")]
    [InlineData("  rect(2, 2, 4, 4, \"brick.2\");\n  rect(9, 9, 4, 4, \"bri;ck")]
    [InlineData("  rect(2, 2, 4, 4, \"brick.2\");\n  // a roof; and {")]
    [InlineData("  for (let i = 0; i < 1; i++) {\n    if (i === 0) {\n      rect(2, 2, 4, 4, \"brick.2\");\n      rect(")]
    public async Task A_program_still_being_written_paints_what_is_finished(string written)
    {
        var whole = await _studio.PaintAsync(Head + "  rect(2, 2, 4, 4, \"brick.2\");\n}", frames: 1);
        var soFar = await _studio.PaintAsync(Studio.SoFar(Head + written)!, frames: 1);

        Assert.Equal(whole.Painting!.Frames[0], soFar.Painting?.Frames[0]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("const thing = { name: \"Post\", width: 20, height: 20, lives: \"land\" };")]
    [InlineData("const thing = { name: \"Post\" };\nfunction paint(t) {\n  rect(1")]
    public void There_is_nothing_to_paint_before_the_first_stroke(string written) => Assert.Null(Studio.SoFar(written));
}
