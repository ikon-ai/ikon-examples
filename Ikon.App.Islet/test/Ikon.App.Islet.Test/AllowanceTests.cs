using Xunit;

public class AllowanceTests
{
    [Fact]
    public void The_last_try_of_the_day_is_given_and_the_one_after_it_is_not()
    {
        Assert.Null(Allowance.WhyNot(1));
        Assert.Null(Allowance.WhyNot(Allowance.MostTries));
        Assert.NotNull(Allowance.WhyNot(Allowance.MostTries + 1));
    }

    [Fact]
    public void A_wish_is_cut_to_what_the_page_allows_whatever_the_page_sends()
    {
        Assert.Equal(Allowance.LongestWords, Allowance.Cut(new string('a', 100_000)).Length);
        Assert.Equal("a tree", Allowance.Cut("  a tree \n"));
        Assert.Equal("", Allowance.Cut("   "));
    }
}
