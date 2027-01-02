public class RulesTest
{
    private static Table Said(Table table, params string[] speakers) =>
        speakers.Aggregate(table, (t, who) => SaidAndPassed(t, who, "Something").Table);

    private static (Table Table, Line Line) SaidAndPassed(Table table, string who, string text)
    {
        var (next, line) = Rules.Say(table, who, text);
        next = Rules.Pass(next, line!.Number);
        return (next, next.Lines[^1]);
    }

    [Fact]
    public void Sit_FullTable_EveryoneHasTheirOwnPlateAndVoice()
    {
        var table = Tables.With([.. Enumerable.Range(0, Rules.MostPeople).Select(i => ($"p{i}", "fi"))]);

        Assert.Equal(table.Seats.Count, table.Seats.Select(s => s.Plate).Distinct().Count());
        Assert.Equal(table.Seats.Count, table.Seats.Select(s => s.Voice).Distinct().Count());
        Assert.Equal("full", Rules.WhyNotSit(table, "late", "Late"));
        Assert.Same(table, Rules.Sit(table, "late", "Late", "fi", isLow: true));
    }

    [Fact]
    public void Sit_AgainWithAnotherLanguage_KeepsPlateAndVoice()
    {
        var before = Rules.Leave(Tables.With(("a", "fi"), ("b", "sv")), "a");
        var after = Rules.Sit(before, "b", "b", "de", isLow: false);

        Assert.Equal(before.Seats.Count, after.Seats.Count);
        Assert.Equal(before.Find("b")! with { Language = "de" }, after.Find("b"));
    }

    [Fact]
    public void Leave_GivesThePlateToTheNextPerson_AndNeverRemovesAGuest()
    {
        var table = Tables.With(("a", "fi"), ("b", "sv"));
        var plate = table.Find("a")!.Plate;

        Assert.Equal(plate, Rules.Sit(Rules.Leave(table, "a"), "c", "c", "de", isLow: true).Find("c")!.Plate);
        Assert.NotNull(Rules.Leave(table, Rules.Guests[0].Id).Find(Rules.Guests[0].Id));
    }

    [Fact]
    public void LanguagesFor_OncePerLanguage_WithoutTheSpeakersOwnOrTheGuests()
    {
        var (table, line) = Rules.Say(Tables.With(("a", "fi"), ("b", "sv"), ("c", "sv"), ("d", "fi")), "a", "Moi");

        Assert.Equal(["sv"], Rules.LanguagesFor(table, line!));
    }

    [Fact]
    public void Translate_KeepsTheOriginal()
    {
        var (table, line) = SaidAndPassed(Tables.With(("a", "fi"), ("b", "sv")), "a", "Moi");
        table = Rules.Translate(table, line.Number, "sv", new Version("Hej"));
        table = Rules.Translate(table, line.Number, "fi", new Version("something else"));

        Assert.Equal("Moi", table.Lines[0].Original);
        Assert.Equal("Hej", table.Lines[0].For("sv")!.Text);
        Assert.Null(table.Lines[0].For("de"));
    }

    [Fact]
    public void Say_FromSomebodyWhoLeft_AddsNothing()
    {
        var table = Tables.With(("a", "fi"));

        Assert.Null(Rules.Say(Rules.Leave(table, "a"), "a", "Moi").Said);
        Assert.Null(Rules.Say(table, "a", "  ").Said);
    }

    [Fact]
    public void MayGuestSpeak_StopsUntilAPersonSpeaks()
    {
        Assert.False(Rules.MayGuestSpeak(Table.Laid));

        var table = Tables.With(("a", "fi"));
        Assert.True(Rules.MayGuestSpeak(table));

        // One welcome and no talk among the guests before the person has said anything
        table = Said(table, "Haruko");
        Assert.False(Rules.MayGuestSpeak(table));

        table = Said(table, "a", "Haruko");
        Assert.True(Rules.MayGuestSpeak(table));

        table = Said(table, "Nour");
        Assert.False(Rules.MayGuestSpeak(table));
        Assert.True(Rules.MayGuestSpeak(Said(table, "a")));
        Assert.False(Rules.MayGuestSpeak(Rules.InviteGuests(Said(table, "a"), areHere: false)));
    }

    [Fact]
    public void GuestCalled_OnlyAGuestWhoDidNotSpeakLast()
    {
        var table = Said(Tables.With(("a", "fi")), "Haruko");

        Assert.Null(Rules.GuestCalled(table, "Haruko"));
        Assert.Null(Rules.GuestCalled(table, "a"));
        Assert.Null(Rules.GuestCalled(table, ""));
        Assert.Equal("Tomás", Rules.GuestCalled(table, " tomás ")!.Id);
    }

    [Fact]
    public void Say_SpeakerLeaves_LineKeepsTheirVoice()
    {
        var table = Tables.With(("a", "fi"));
        var said = Rules.Say(table, "a", "Good night").Table;

        Assert.Equal(table.Find("a")!.Voice, Rules.Leave(said, "a").Lines[^1].Voice);
    }

    [Fact]
    public void Clean_DoesNotCutAnEmojiInTwo() => Assert.Equal("abc", Rules.Clean("abc🐟", 4));

    [Theory]
    [InlineData("fi-FI", "fi")]
    [InlineData("nb-NO", "no")]
    [InlineData("zh-Hant-TW", "zh")]
    [InlineData("tl", "fil")]
    [InlineData("is-IS", "en")]
    [InlineData(null, "en")]
    public void ForLocale_GivesALanguageOfTheTable(string? locale, string code) => Assert.Equal(code, Languages.ForLocale(locale).Code);
}
