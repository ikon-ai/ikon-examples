namespace Ikon.App.Alongside.Test;

public class KeepingTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    [Fact]
    public void ADayOfCallsEndsAtItsLastMinute()
    {
        var used = new Allowance(Today);

        for (var minute = 0; minute < Limits.CallMinutesPerDay; minute++)
        {
            Assert.Null(used.On(Today).WhyNotCall);
            used = used.On(Today).WithMinute();
        }

        Assert.NotNull(used.On(Today).WhyNotCall);
    }

    [Fact]
    public void ADayOfAnswersEndsAtItsLastAnswer()
    {
        var used = new Allowance(Today);

        for (var answer = 0; answer < Limits.AnswersPerDay; answer++)
        {
            Assert.Null(used.On(Today).WhyNotAnswer);
            used = used.On(Today).WithAnswer();
        }

        Assert.NotNull(used.On(Today).WhyNotAnswer);
    }

    [Fact]
    public void CallsAndAnswersAreCountedApart()
    {
        var used = new Allowance(Today, CallMinutes: Limits.CallMinutesPerDay);

        Assert.NotNull(used.WhyNotCall);
        Assert.Null(used.WhyNotAnswer);
    }

    [Fact]
    public void TheNextDayBeginsAtNothingAndTheSameDayDoesNot()
    {
        var used = new Allowance(Today, Limits.CallMinutesPerDay, Limits.AnswersPerDay);

        Assert.Equal(used, used.On(Today));
        Assert.Equal(new Allowance(Today.AddDays(1)), used.On(Today.AddDays(1)));
    }

    [Fact]
    public void ANoteIsKeptForNinetyDaysAndNoLonger()
    {
        var onTheLastDay = new CaseNote(Today.AddDays(-Limits.DaysKept), "a stone", "took it out");
        var tooOld = new CaseNote(Today.AddDays(-Limits.DaysKept - 1), "air", "steam");

        Assert.Equal([onTheLastDay], Notes.Fresh([tooOld, onTheLastDay], Today));
    }

    [Fact]
    public void TheNewestNotesAreKeptWhenThereAreTooMany()
    {
        IReadOnlyList<CaseNote> notes = [];

        for (var i = 0; i < Limits.MostNotes + 3; i++)
        {
            notes = Notes.With(notes, new CaseNote(Today, $"fault {i}", "mended"));
        }

        Assert.Equal(Limits.MostNotes, notes.Count);
        Assert.Equal("fault 3", notes[0].Wrong);
        Assert.Equal($"fault {Limits.MostNotes + 2}", notes[^1].Wrong);
    }

    [Fact]
    public void ANoteFromBeforeADeletionIsNotKeptAfterIt()
    {
        var deletions = new Deletions();
        var began = deletions.Count;
        var kept = 0;

        Assert.True(deletions.IfNoneSince(began, () => kept++));

        var emptied = false;
        deletions.Add(() => emptied = true);

        Assert.True(emptied);
        Assert.False(deletions.IfNoneSince(began, () => kept++));
        Assert.Equal(1, kept);
        Assert.True(deletions.IfNoneSince(deletions.Count, () => kept++));
    }

    [Fact]
    public void TypedTextIsCutAtItsLongest()
    {
        Assert.Equal(Limits.LongestText, Typed.Cut(new string('a', Limits.LongestText + 500)).Length);
        Assert.Equal("it hums", Typed.Cut("  it hums \n"));
        Assert.Equal("", Typed.Cut("   "));
    }
}
