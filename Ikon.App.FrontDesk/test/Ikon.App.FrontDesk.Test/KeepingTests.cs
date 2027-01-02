namespace Ikon.App.FrontDesk.Test;

public class KeepingTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    private static Booking Stay(string code, DateOnly arrives, DateOnly leaves) => new(code, "Emma", "standard", "102", arrives, leaves, 2, 129, []);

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
    public void TheNextDayBeginsAtNothingAndTheSameDayDoesNot()
    {
        var used = new Allowance(Today, Limits.CallMinutesPerDay);

        Assert.Equal(used, used.On(Today));
        Assert.Null(used.On(Today.AddDays(1)).WhyNotCall);
    }

    [Fact]
    public void AStayThatIsOverIsDroppedAndOneThatEndsTodayIsKept()
    {
        var over = Stay("A", Today.AddDays(-4), Today.AddDays(-1));
        var endsToday = Stay("B", Today.AddDays(-2), Today);
        var coming = Stay("C", Today.AddDays(5), Today.AddDays(7));
        var memory = new Memory("Emma", ["travels with a dog"]);

        var fresh = Keeping.Fresh(new Guest([over, endsToday, coming], memory, "fi-FI"), Today);

        Assert.Equal([endsToday, coming], fresh.Bookings);
        Assert.Equal(memory, fresh.Memory);
        Assert.Equal("fi-FI", fresh.Language);
    }

    [Fact]
    public void TheDeskKeepsFourNotesAndTheNameItKnewWhenNoneWasHeard()
    {
        var before = new Memory("Emma", ["likes the lake"]);

        var after = Keeping.Remembered(before, "  ", ["one", " ", "two", "three", "four", "five"]);

        Assert.Equal("Emma", after.Name);
        Assert.Equal(["one", "two", "three", "four"], after.Notes);
        Assert.Equal("Aino", Keeping.Remembered(before, "Aino", []).Name);
        Assert.Equal("", Keeping.Remembered(null, "", []).Name);
    }

    [Fact]
    public void DeletingLeavesNoBookingNameOrNoteAndKeepsTheLanguage()
    {
        var guest = new Guest([Stay("A", Today, Today.AddDays(2))], new Memory("Emma", ["travels with a dog"]), "fi-FI");

        var left = Keeping.Emptied(guest);

        Assert.Empty(left.Bookings);
        Assert.Null(left.Memory);
        Assert.Equal("fi-FI", left.Language);
    }

    [Fact]
    public void WhatBeganBeforeADeletionChangesNothingAfterIt()
    {
        var deletions = new Deletions();
        var began = deletions.Count;
        var changes = 0;

        Assert.True(deletions.IfNoneSince(began, () => changes++));

        var emptied = false;
        deletions.Add(() => emptied = true);

        Assert.True(emptied);
        Assert.False(deletions.IfNoneSince(began, () => changes++));
        Assert.Equal(1, changes);
        Assert.True(deletions.IfNoneSince(deletions.Count, () => changes++));
    }

    [Fact]
    public void TypedTextIsCutAtItsLongest()
    {
        Assert.Equal(Limits.LongestText, Typed.Cut(new string('a', Limits.LongestText + 500)).Length);
        Assert.Equal("a room for two", Typed.Cut("  a room for two \n"));
    }
}
