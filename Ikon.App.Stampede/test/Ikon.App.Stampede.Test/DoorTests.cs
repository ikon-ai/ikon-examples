public class DoorTests
{
    [Fact]
    public void APhoneGetsNoAnimalInARoomThatNoBigScreenHasOpened()
    {
        var door = new Door();

        Assert.False(door.Phone(1, "ann"));
        Assert.False(door.Phone(2, "bob"));
        Assert.Null(door.Host);
    }

    [Fact]
    public void TheFirstBigScreenMakesTheRoomAHallAndLetsThePhonesInThatWaited()
    {
        var door = new Door();
        door.Phone(1, "ann");
        door.Phone(2, "bob");
        door.Leave(2);

        Assert.Equal([(1, "ann")], door.Screen("host"));

        Assert.Equal("host", door.Host);
        Assert.True(door.Phone(3, "cat"));
        // A second big screen changes nothing, and nobody is let in twice
        Assert.Empty(door.Screen("other"));
        Assert.Equal("host", door.Host);
    }
}
