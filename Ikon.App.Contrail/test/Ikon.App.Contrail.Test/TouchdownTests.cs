public class TouchdownTests
{
    [Theory]
    [InlineData(0.8f, 1, Grade.Feather)]
    [InlineData(2.2f, 1, Grade.Lovely)]
    [InlineData(0.8f, 3, Grade.Kangaroo)]
    [InlineData(7f, 1, Grade.Bumpy)]
    public void The_first_touch_and_the_bounces_make_the_grade(float sink, int touches, Grade expected)
    {
        var linnet = Given.World.Airfield("linnet")!;
        var wheels = new Wheels();
        var at = 0.0;
        Touchdown? Next(bool isDown, float climb, float speed) =>
            wheels.Watch(Given.Flying(at++, linnet.X, linnet.Height + (isDown ? 0 : 3), linnet.Z, speed: speed, flags: isDown ? FixFlags.Ground : FixFlags.None) with { Climb = climb }, Given.World);

        for (var i = 0; i < touches; i++)
        {
            Assert.Null(Next(false, i == 0 ? -sink : -1, 35));
            Assert.Null(Next(true, 0, 34));
        }

        var landed = Next(true, 0, 10);
        Assert.Equal(expected, landed?.Grade);
        Assert.Equal("linnet", landed?.Airfield?.Id);
        Assert.Null(Next(true, 0, 5));
    }
}
