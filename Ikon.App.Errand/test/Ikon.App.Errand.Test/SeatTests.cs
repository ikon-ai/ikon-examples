public class SeatTests
{
    [Fact]
    public void Of_two_who_find_a_room_free_at_once_only_one_gets_it()
    {
        var seat = new Seat();
        var errands = 0;
        Assert.True(seat.TryTake(() => errands == 0));

        // The second one comes while the first is still writing its errand into the files
        Assert.False(seat.TryTake(() => errands == 0));
        errands++;
        seat.GiveBack();
        Assert.False(seat.TryTake(() => errands == 0));
    }
}
