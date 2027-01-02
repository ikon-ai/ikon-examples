/// <summary>Nothing that a person typed or an AI wrote reaches another person before the check has passed it.</summary>
public class ChecksTest
{
    [Fact]
    public void ShownTo_AnUncheckedLine_OnlyItsSpeakerReadsIt()
    {
        var (table, line) = Rules.Say(Tables.With(("a", "fi"), ("b", "fi")), "a", "Moi");

        Assert.Equal([line!.Number], Rules.ShownTo(table, "a", "fi", now: null).Select(l => l.Number));
        Assert.Empty(Rules.ShownTo(table, "b", "fi", now: null));

        table = Rules.Pass(table, line.Number);
        Assert.Equal([line.Number], Rules.ShownTo(table, "b", "fi", now: null).Select(l => l.Number));
    }

    [Fact]
    public void ShownTo_SomebodyWhoHasNotSatDown_ReadsNothing()
    {
        var (table, line) = Rules.Say(Tables.With(("a", "fi")), "a", "Moi");
        table = Rules.Pass(table, line!.Number);

        Assert.Empty(Rules.ShownTo(table, null, "fi", now: null));
        Assert.Empty(Rules.ShownTo(table, "lurker", "fi", now: null));
    }

    [Fact]
    public void ShownTo_ALineWhoseTurnHasNotCome_WaitsForTheOthers()
    {
        var table = Tables.With(("a", "fi"), ("b", "fi"));
        var first = Rules.Say(table, "a", "One");
        var second = Rules.Say(first.Table, "a", "Two");
        table = Rules.Pass(Rules.Pass(second.Table, first.Said!.Number), second.Said!.Number);

        Assert.Equal([first.Said.Number], Rules.ShownTo(table, "b", "fi", now: first.Said.Number).Select(l => l.Number));
        Assert.Equal(2, Rules.ShownTo(table, "a", "fi", now: first.Said.Number).Count);
    }

    [Fact]
    public void Translate_AnUncheckedLine_GetsNoVersion()
    {
        var (table, line) = Rules.Say(Tables.With(("a", "fi"), ("b", "sv")), "a", "Moi");

        Assert.Null(Rules.Translate(table, line!.Number, "sv", new Version("Hej")).Lines[0].For("sv"));
        Assert.Empty(Rules.ShownTo(Rules.Translate(table, line.Number, "sv", new Version("Hej")), "b", "sv", now: null));
    }

    [Fact]
    public void Drop_ARefusedLine_IsGoneForItsSpeakerToo()
    {
        var (table, line) = Rules.Say(Tables.With(("a", "fi")), "a", "Moi");

        Assert.Empty(Rules.ShownTo(Rules.Drop(table, line!.Number), "a", "fi", now: null));
    }

    [Fact]
    public void Context_HasOnlyCheckedLinesBeforeTheLine()
    {
        var table = Tables.With(("a", "fi"), ("b", "fi"));
        var passed = Rules.Say(table, "a", "passed");
        table = Rules.Pass(passed.Table, passed.Said!.Number);
        table = Rules.Say(table, "b", "unchecked").Table;
        var last = Rules.Say(table, "a", "the line itself");

        Assert.Equal("a: passed", Rules.Context(last.Table, last.Said!.Number, 12));
    }

    [Fact]
    public void Context_LongLines_KeepsTheNewestThatFit()
    {
        var table = Tables.With(("a", "fi"));

        foreach (var text in new[] { "old " + new string('x', Rules.LongestLine - 4), "mid " + new string('y', Rules.LongestLine - 4), "new " + new string('z', Rules.LongestLine - 4), "newest" })
        {
            var said = Rules.Say(table, "a", text);
            table = Rules.Pass(said.Table, said.Said!.Number);
        }

        var context = Rules.Context(table, int.MaxValue, 12);

        Assert.True(context.Length <= Rules.MostContext);
        Assert.EndsWith("a: newest", context, StringComparison.Ordinal);
        Assert.Contains("new ", context, StringComparison.Ordinal);
        Assert.Contains("mid ", context, StringComparison.Ordinal);
        Assert.DoesNotContain("old ", context, StringComparison.Ordinal);
    }

    [Fact]
    public void MayGuestSpeak_WhileAGuestsLineIsUnchecked_NoGuestWritesAnother()
    {
        var table = Tables.With(("a", "fi"));
        var person = Rules.Say(table, "a", "Moi");
        table = Rules.Pass(person.Table, person.Said!.Number);
        var guest = Rules.Say(table, "Haruko", "こんばんは");

        Assert.False(Rules.MayGuestSpeak(guest.Table));
        Assert.True(Rules.MayGuestSpeak(Rules.Pass(guest.Table, guest.Said!.Number)));
    }

    [Fact]
    public void TakeBack_OnlyThePersonsOwnLine()
    {
        var table = Tables.With(("a", "fi"), ("b", "fi"));
        var mine = Rules.Say(table, "a", "Mine");
        var theirs = Rules.Say(mine.Table, "b", "Theirs");
        var guests = Rules.Say(theirs.Table, "Haruko", "A guest's");
        table = guests.Table;

        Assert.Same(table.Lines, Rules.TakeBack(table, "a", theirs.Said!.Number).Lines);
        Assert.Equal(3, Rules.TakeBack(table, "Haruko", guests.Said!.Number).Lines.Count);
        Assert.Equal([theirs.Said.Number, guests.Said.Number], Rules.TakeBack(table, "a", mine.Said!.Number).Lines.Select(l => l.Number));
    }

    [Fact]
    public void TakeBackAll_LeavesWhatTheOthersSaid_AlsoAfterThePersonHasLeft()
    {
        var table = Tables.With(("a", "fi"), ("b", "fi"));
        table = Rules.Say(table, "a", "One").Table;
        table = Rules.Say(table, "b", "Theirs").Table;
        table = Rules.Say(table, "a", "Two").Table;
        table = Rules.Say(table, "Haruko", "A guest's").Table;

        Assert.Equal(["b", "Haruko"], Rules.TakeBackAll(Rules.Leave(table, "a"), "a").Lines.Select(l => l.SeatId));
    }

    [Theory]
    [InlineData("harassment", 0.49, true)]
    [InlineData("harassment", 0.51, false)]
    [InlineData("harassment/threatening", 0.31, false)]
    [InlineData("hate", 0.41, false)]
    [InlineData("sexual/minors", 0.11, false)]
    [InlineData("violence", 0.75, true)]
    [InlineData("violence", 0.81, false)]
    [InlineData("a category added later", 0.51, false)]
    public void IsFine_EachCategoryHasItsLimit(string category, double score, bool isFine) =>
        Assert.Equal(isFine, Moderation.IsFine([("sexual", 0.01), (category, score)]));

    [Fact]
    public void IsFine_AnAnswerWithoutScores_IsNotChecked()
    {
        Assert.Null(Moderation.IsFine([]));
        Assert.Null(Moderation.IsFine([("sexual", 0.01), ("hate", double.NaN)]));
        Assert.Null(Moderation.IsFine([("sexual", double.PositiveInfinity)]));
        Assert.Null(Moderation.IsFine([("sexual", -1)]));
    }

    [Theory]
    [InlineData("fil", "tl")]
    [InlineData("no", "no")]
    [InlineData("zh", "zh")]
    public void ForEars_GivesTheRecognizersCode(string code, string ears) => Assert.Equal(ears, Languages.ForEars(code));
}
