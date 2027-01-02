public sealed class AllowanceTests
{
    [Theory]
    [InlineData(Costly.Look, Allowance.LooksInADay)]
    [InlineData(Costly.Letter, Allowance.LettersInADay)]
    [InlineData(Costly.Second, Allowance.SecondsInADay)]
    [InlineData(Costly.Check, Allowance.ChecksInADay)]
    public void EachThingHasItsOwnLimitAndTheNextDayBeginsFromNothing(Costly what, int most)
    {
        var nearly = new Allowance(100).Use(what, most - 1);
        Assert.True(nearly.Has(what));
        var full = nearly.Use(what);
        Assert.Equal([what], Enum.GetValues<Costly>().Where(w => !full.On(100).Has(w)));
        Assert.True(full.On(101).Has(what));
    }

    [Fact]
    public void WhatWasUsedInTwoRoomsIsAddedUp()
    {
        var one = new Allowance(100, 1, 20, 3, 4);
        Assert.Equal(new Allowance(100, 11, 25, 5, 5), one.And(new Allowance(100, 10, 5, 2, 1)));
    }
}
