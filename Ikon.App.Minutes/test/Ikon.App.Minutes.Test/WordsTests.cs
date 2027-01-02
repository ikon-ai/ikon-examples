public class WordsTests
{
    [Fact]
    public void MovesAreReadOneByOneWhileTheAnswerIsWritten()
    {
        const string Json = """{"Moves":[{"Do":"decide","Text":"Say \"yes}\" to it","Lines":[1]},{"Do":"ask","Text":"When""";

        Assert.Equal(["Say \"yes}\" to it"], Draft.Whole<Move>(Json, "Moves").Select(m => m.Text));
        Assert.Equal(2, Draft.Whole<Move>(Json + "?\"}", "Moves").Count);
        Assert.Empty(Draft.Whole<Move>("""{"Mov""", "Moves"));
    }

    [Theory]
    [InlineData("""{"Text":"Dear Ann,\nwe""", "Dear Ann,\nwe")]
    [InlineData("""{"Text":"Dear Ann,\""", "Dear Ann,")]
    [InlineData("""{"Text":"caf\u00e9 \u00e""", "café ")]
    [InlineData("""{"Tex""", "")]
    public void ATextGrowsWithoutHalfAnEscape(string json, string expected) => Assert.Equal(expected, Draft.Growing(json, "Text"));

    [Theory]
    [InlineData("{\"Text\": \"A \\\"big\\\" one\"", true)]
    [InlineData("{\"Text\": \"A \\\"big\\\"", false)]
    [InlineData("{\"Text\": \"A", false)]
    public void ATextHasEndedAtItsOwnQuoteOnly(string json, bool hasEnded) => Assert.Equal(hasEnded, Draft.HasEnded(json, "Text"));

    [Fact]
    public void TheLastMoveIsTheOneThatIsBeingWritten() =>
        Assert.Equal("Two", Draft.Growing(Draft.Last("[{\"Do\": \"ask\", \"Text\": \"One\"}, {\"Do\": \"ask\", \"Text\": \"Two", "Do"), "Text"));

    [Fact]
    public void AShapeHasNoneOfTheWords() => Assert.Equal("xxx xxx xxxx\nxxx", Draft.Veil("You pay €500\nAnn"));

    [Fact]
    public void ATableIsSavedWithoutFormulas()
    {
        var file = Export.ToFile(new Piece("g", Kind.Table, "Offers / May", Rows: [["Name", "Says \"hi\""], ["=1+1", "a, b"]]));

        Assert.Equal("Offers-May.csv", file.Name);
        Assert.Equal("\"Name\",\"Says \"\"hi\"\"\"\r\n\"'=1+1\",\"a, b\"", file.Text);
    }

    [Fact]
    public void TheWholePageHasWhatWasDecidedAndWhatIsOpen()
    {
        var call = Talk.Between("Anna");
        call = Rules.Write(call, "d", "", 1, new Piece("d", Kind.Decision, "Take the boat"));
        call = Rules.Write(call, "t", "", 1, new Piece("t", Kind.Task, "Call the captain", When: "Monday"));
        call = Rules.Write(call, "l", "", 1, new Piece("l", Kind.Text, "Letter", Body: "We come [When?]"));
        var page = Export.ToPage(call);

        Assert.Contains("- Take the boat", page, StringComparison.Ordinal);
        Assert.Contains("- Call the captain (nobody yet, Monday)", page, StringComparison.Ordinal);
        Assert.Contains("- When?", page, StringComparison.Ordinal);
    }

    /// <summary>The example goes through the real rules, so a changed line of it can leave a piece out without a word.</summary>
    [Fact]
    public void EveryPieceOfTheExampleComesToTheTableAndNothingStaysOpen()
    {
        using var file = typeof(WordsTests).Assembly.GetManifestResourceStream("example.json")!;
        using var reader = new StreamReader(file);
        var example = Example.Read(reader.ReadToEnd());
        var (call, names, at) = (example.Start(), new Dictionary<string, string>(), 0.0);

        foreach (var step in example.Steps)
        {
            if (step.Who.Length == 0)
            {
                call = Rules.SayAloud(call, step.Say, at);
                continue;
            }

            foreach (var name in step.Agree ?? [])
            {
                call = Rules.Agree(call, names[name], example.PersonId(step.Who));
            }

            (call, var line) = Rules.Say(call, example.PersonId(step.Who), step.Say, at, at += step.Seconds);

            foreach (var work in step.Work ?? [])
            {
                var moved = Example.Make(call, work, line!, names, at);
                Assert.Null(moved.Refusal);
                call = moved.NeedsWriter ? Example.Finish(moved.Call, work, line!, moved.PieceId, at) : moved.Call;
            }
        }

        Assert.Empty(Rules.Open(call));
        Assert.All([Kind.Decision, Kind.Task, Kind.Text, Kind.Table], kind => Assert.Contains(call.Pieces, p => p.Kind == kind));
    }
}
