public class RulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private static Sheet File(string id) => new(id, id, $"files/me/{id}.csv", [], []);

    [Fact]
    public void ADeletedFileIsNotKeptAgainByALateChange()
    {
        IReadOnlyList<Sheet> sheets = [File("a")];

        var kept = Sheets.Keep(sheets, File("gone") with { Charts = [new Chart("c", "Late", ChartKind.Number, "SELECT 1")] }, mayAdd: false);

        Assert.Equal(["a"], kept.Select(s => s.Id));
    }

    [Fact]
    public void ANewFileIsAddedAndAChangedOneBecomesTheNewest()
    {
        var sheets = Sheets.Keep(Sheets.Keep([File("a")], File("b"), mayAdd: true), File("a") with { Name = "changed" }, mayAdd: false);

        Assert.Equal(["b", "a"], sheets.Select(s => s.Id));
        Assert.Equal("changed", sheets[1].Name);
    }

    [Fact]
    public void AFileAndItsBoardGoTogetherOnceNeitherWasWrittenForNinetyDays()
    {
        var files = new[]
        {
            ("files/me/old.xlsx", Now.AddDays(-300)), ("files/me/old.json", Now.AddDays(-90)),
            ("files/me/used.csv", Now.AddDays(-300)), ("files/me/used.json", Now.AddDays(-89)),
            ("files/you/old.csv", Now.AddDays(-1)), ("files/you/old.json", Now.AddDays(-1)),
            ("files/me/nobel.json", Now.AddDays(-91)),
        };

        Assert.Equal(["files/me/nobel.json", "files/me/old.json", "files/me/old.xlsx"], Expiry.Unused(files, Now).Order());
    }

    [Fact]
    public void AnOldBoardIsMovedOnlyWhileItsFileIsStillThere()
    {
        var moved = Sheets.ToMove([File("kept"), File("expired"), File("moved"), File("sample")], [File("moved")], new HashSet<string> { "files/me/kept.csv", "files/me/moved.csv" }, id => id == "sample");

        Assert.Equal(["kept", "sample"], moved.Select(s => s.Id));
    }

    [Fact]
    public void AnAccountDeletedAfterTheFilesWereReadIsNoticed()
    {
        Assert.True(Sheets.IsErasedSince(Now, Now));
        Assert.True(Sheets.IsErasedSince(Now.AddSeconds(1), Now));
        Assert.False(Sheets.IsErasedSince(Now.AddSeconds(-1), Now));
        Assert.False(Sheets.IsErasedSince(null, Now));
    }

    [Fact]
    public void TheHundredthQuestionIsNotStoppedBetweenItsSteps()
    {
        var used = new Used(7, Allowance.AsksPerDay, 0, Allowance.CreditsPerDay - 0.01);

        Assert.NotNull(Allowance.WhyNotAsk(used));
        Assert.False(Allowance.IsSpent(used));
        Assert.True(Allowance.IsSpent(used with { Spent = Allowance.CreditsPerDay }));
    }

    [Fact]
    public void TheDayEndsAtTheLimitOfQuestionsAndBeginsAgainTheNextDay()
    {
        Used? used = null;

        for (var i = 0; i < Allowance.AsksPerDay; i++)
        {
            (used, var whyNot) = Allowance.Ask(used, today: 7, isFile: false);
            Assert.Null(whyNot);
        }

        var (after, refused) = Allowance.Ask(used, today: 7, isFile: false);
        Assert.Equal(Allowance.UsedUp, refused);
        Assert.Equal(Allowance.AsksPerDay, after.Asked);

        var (next, allowed) = Allowance.Ask(after, today: 8, isFile: false);
        Assert.Null(allowed);
        Assert.Equal(new Used(8, 1, 0, 0), next);
    }

    [Fact]
    public void FilesHaveALimitOfTheirOwnAndCountAsQuestionsToo()
    {
        Used? used = null;

        for (var i = 0; i < Allowance.FilesPerDay; i++)
        {
            (used, _) = Allowance.Ask(used, today: 7, isFile: true);
        }

        Assert.Equal(new Used(7, Allowance.FilesPerDay, Allowance.FilesPerDay, 0), used);
        Assert.NotNull(Allowance.Ask(used, today: 7, isFile: true).WhyNot);
        Assert.Null(Allowance.Ask(used, today: 7, isFile: false).WhyNot);
    }

    [Fact]
    public void WhatTheAnswersCostEndsTheDayToo()
    {
        var used = Allowance.Spend(new Used(7, 3, 1, 0), today: 7, Allowance.CreditsPerDay - 0.01);
        Assert.Null(Allowance.Ask(used, today: 7, isFile: false).WhyNot);

        // 250 tokens written cost a hundredth of a credit
        used = Allowance.Spend(used, today: 7, Allowance.Cost(input: 0, cached: 0, written: 0, output: 250));
        Assert.Equal(Allowance.UsedUp, Allowance.Ask(used, today: 7, isFile: false).WhyNot);
        Assert.Equal(Allowance.UsedUp, Allowance.Ask(used, today: 7, isFile: true).WhyNot);
        Assert.Equal(0, Allowance.Spend(used, today: 8, 0).Spent);
    }
}
