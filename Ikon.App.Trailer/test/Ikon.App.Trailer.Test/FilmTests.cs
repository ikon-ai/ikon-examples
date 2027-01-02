public class FilmTests
{
    [Fact]
    public void AShotLastsAsLongAsItsLineNeeds()
    {
        var film = Film(Scene("A", "A long line"), Scene("B", "Short"), Scene("C"));
        var cut = Cut.Of(film with { Shots = [film.Shots[0] with { VoiceSeconds = 5 }, film.Shots[1] with { VoiceSeconds = 0.5 }, film.Shots[2]] });
        var shots = cut.Pieces.Where(p => p.Kind == PieceKind.Shot).ToList();

        Assert.True(shots[0].Seconds > 5);
        Assert.All(cut.Voices, v => Assert.True(v.At >= shots[v.Shot].Start && v.At + v.Seconds <= shots[v.Shot].Start + shots[v.Shot].Seconds));
        // Nobody can see what a picture shows in half a second
        Assert.True(shots[1].Seconds > 2);
        Assert.Equal([0, 1], cut.Voices.Select(v => v.Shot));
    }

    [Fact]
    public void PiecesFollowEachOtherWithoutAGapAndEndWithTheTitle()
    {
        var cut = Cut.Of(Film(Scene("A"), Scene("B", card: "ONE CARD"), Scene("C")));

        Assert.Equal([PieceKind.Shot, PieceKind.Card, PieceKind.Shot, PieceKind.Shot, PieceKind.Card, PieceKind.Title], cut.Pieces.Select(p => p.Kind));
        Assert.All(cut.Pieces.Zip(cut.Pieces.Skip(1)), pair => Assert.Equal(pair.First.Start + pair.First.Seconds, pair.Second.Start, 6));
        Assert.Equal(cut.TitleAt, cut.Pieces[^1].Start);
        Assert.Equal(cut.Seconds, cut.Pieces[^1].Start + cut.Pieces[^1].Seconds, 6);
    }

    [Fact]
    public void AChangedFilmKeepsWhatItsScriptStillSays()
    {
        var old = Made(Film(Scene("A", "One"), Scene("B", "Two")));
        // A new line for the first shot, and a new movement for the second
        var changed = global::Film.From("new", old.Script with { Scenes = [old.Script.Scenes[0] with { Line = "Other" }, old.Script.Scenes[1] with { Motion = "It falls" }] }, old);

        Assert.Equal((old.Shots[0].Picture, old.Shots[0].Clip, null), (changed.Shots[0].Picture, changed.Shots[0].Clip, changed.Shots[0].Voice));
        Assert.Equal((old.Shots[1].Picture, null, old.Shots[1].Voice), (changed.Shots[1].Picture, changed.Shots[1].Clip, changed.Shots[1].Voice));
        Assert.Equal(0, changed.Shots[0].VoiceSeconds);
        Assert.Null(changed.Music);
    }

    [Fact]
    public void ANewCastIsDrawnAgainAndANewNarratorSpeaksAgain()
    {
        var old = Made(Film(Scene("A", "One")));

        Assert.Null(global::Film.From("new", old.Script with { Cast = "Somebody else" }, old).Shots[0].Picture);
        Assert.Null(global::Film.From("new", old.Script with { Narrator = "bright" }, old).Shots[0].Voice);
        Assert.NotNull(global::Film.From("new", old.Script with { Narrator = "bright" }, old).Shots[0].Clip);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    public void AScriptOfTheWrongLengthIsRefused(int scenes) =>
        Assert.Throws<ScriptException>(() => Scripts.Check(Film([.. Enumerable.Repeat(Scene("A"), scenes)]).Script));

    [Fact]
    public void ALineTooLongForAShotIsRefused() =>
        Assert.Throws<ScriptException>(() => Scripts.Check(Film(Scene("A"), Scene("B"), Scene("C"), Scene("D"), Scene("E", "one two three four five six seven eight nine ten eleven twelve thirteen")).Script));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0123456789abcdef01234567-../../../../other")]
    [InlineData("0123456789abcdef01234567/0123456789abcdef0123456789abcdef")]
    public void ALinkThatIsNotAFilmsOpensNoFolder(string? id) => Assert.Null(global::Film.FolderOf(id));

    [Fact]
    public void ALinkSaysNothingAboutItsMaker() =>
        Assert.Equal("made/0123456789abcdef0123456789abcdef", global::Film.FolderOf("0123456789abcdef0123456789abcdef"));

    // Films made before that are still where they were
    [Fact]
    public void AnOldFilmsFolderIsInItsMakersFolder() =>
        Assert.Equal("made/0123456789abcdef01234567/0123456789abcdef0123456789abcdef", global::Film.FolderOf("0123456789abcdef01234567-0123456789abcdef0123456789abcdef"));

    [Fact]
    public void AScriptIsToldAsFarAsItIsWritten()
    {
        var written = JsonSerializer.Serialize(Film(Scene("A", "He said \"no\"", "ONE"), Scene("B"), Scene("C", "Not yet written")).Script);
        var telling = Telling.Of(written[..(written.IndexOf("Not yet", StringComparison.Ordinal) + 3)]);

        Assert.Equal("Title", telling.Title);
        Assert.Equal(["He said \"no\"", "ONE"], telling.Lines);
    }

    private static Scene Scene(string picture, string line = "", string card = "") => new(picture, "It moves", line, card);

    private static Film Film(params Scene[] scenes) =>
        global::Film.From("id", new Script("Title", "Tagline", "SOON", "Look", "Cast", "Music", "Slowly", "deep", "bold", scenes), null);

    private static Film Made(Film film) => film with { Shots = [.. film.Shots.Select((s, i) => s with { Picture = new Made($"{i}.jpg", ""), Clip = new Made($"{i}.mp4", ""), Voice = new Made($"{i}.wav", ""), VoiceSeconds = 2 })], Music = new Made("music.mp3", "") };
}
