public class DiffTests
{
    [Fact]
    public void TheWordsThatWentAndCameAreFoundWhereTheyStand()
    {
        var (before, after) = ("The Buyer shall pay within 30 days of the invoice.", "The Buyer shall pay in full within 14 days of the invoice date.");
        var diff = Words.Diff(before, after);
        Assert.Equal([new Hunk("", "in full"), new Hunk("30", "14"), new Hunk("", "date")], diff.Hunks);
        Assert.Equal(["30"], diff.Removed.Select(s => before[s.Start..s.End]));
        Assert.Equal(["in full", "14", "date"], diff.Added.Select(s => after[s.Start..s.End]));
    }

    [Fact]
    public void GapsAndTheKindOfQuoteMarkAreNoDifference()
    {
        var diff = Words.Diff("the \"Goods\"  are - as agreed - new", "the “Goods” are — as agreed — new");
        Assert.Empty(diff.Hunks);
    }

    [Fact]
    public void ARemovedNotIsOneHunk()
    {
        var diff = Words.Diff("The Supplier shall not be entitled to suspend.", "The Supplier shall be entitled to suspend.");
        Assert.Equal(new Hunk("not", ""), diff.Hunks.Single());
    }

    [Fact]
    public void ClausesTooLongForATableAreComparedCoarselyAndNothingIsLost()
    {
        var (before, after) = ("same start " + string.Join(" ", Enumerable.Range(0, 50).Select(i => $"a{i}")) + " same end", "same start " + string.Join(" ", Enumerable.Range(0, 50).Select(i => $"b{i}")) + " same end");
        var diff = Words.Diff(before, after, largestTable: 100);
        Assert.True(diff.IsCoarse);
        var hunk = diff.Hunks.Single();
        Assert.StartsWith("a0 ", hunk.Old, StringComparison.Ordinal);
        Assert.EndsWith(" b49", hunk.New, StringComparison.Ordinal);
        Assert.False(Words.Diff(before, after).IsCoarse);
    }
}
