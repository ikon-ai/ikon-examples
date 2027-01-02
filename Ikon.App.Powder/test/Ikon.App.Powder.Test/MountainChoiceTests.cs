public class MountainChoiceTests
{
    private static readonly Mountain First = ReadyMountains.All[0];
    private static readonly Mountain Wished = ReadyMountains.All[1];

    [Fact]
    public void A_mountain_that_is_finished_during_a_ride_waits_and_the_slope_stays()
    {
        var during = new MountainChoice(First).Switch(Wished, isRiding: true, mayWait: true);

        Assert.Equal((First, Wished), (during.Now, during.Waiting));
    }

    [Fact]
    public void The_mountain_that_waited_opens_when_somebody_picks_it_after_the_ride_and_waits_no_longer()
    {
        var during = new MountainChoice(First).Switch(Wished, isRiding: true, mayWait: true);

        Assert.Equal(new MountainChoice(Wished), during.Switch(Wished, isRiding: false, mayWait: false));
        Assert.Equal(new MountainChoice(ReadyMountains.All[2]), during.Switch(ReadyMountains.All[2], isRiding: false, mayWait: false));
    }

    [Fact]
    public void A_mountain_that_somebody_picks_during_a_ride_is_not_kept_for_later()
    {
        var during = new MountainChoice(First).Switch(Wished, isRiding: true, mayWait: false);

        Assert.Equal(new MountainChoice(First), during);
    }
}
