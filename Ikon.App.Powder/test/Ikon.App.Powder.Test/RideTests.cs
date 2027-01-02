public class RideTests
{
    private const int Jump = 1;
    private const int SpinRight = 2;

    [Fact]
    public void Leaning_right_goes_right_and_leaning_left_goes_left()
    {
        Assert.True(Ride(new Hands(80, 0, 0, 0, 0), 180).X > 8);
        Assert.True(Ride(new Hands(-80, 0, 0, 0, 0), 180).X < -8);
    }

    [Fact]
    public void Crouching_is_faster() =>
        Assert.True(Ride(new Hands(0, 100, 0, 0, 0), 600).Speed > Ride(new Hands(0, 0, 0, 0, 0), 600).Speed + 2);

    [Fact]
    public void A_jump_out_of_a_deep_crouch_flies_longer()
    {
        var upright = Flight(crouch: 0, flags: 0);
        var crouched = Flight(crouch: 100, flags: 0);

        Assert.True(crouched.Steps > upright.Steps + 6, $"{crouched.Steps} and {upright.Steps} steps");
    }

    [Fact]
    public void Someone_who_spins_until_the_last_moment_still_lands_straight()
    {
        var flight = Flight(crouch: 100, flags: SpinRight);

        Assert.False(flight.Landed.IsFallen);
        Assert.True(flight.MostSpun > 1);
    }

    [Fact]
    public void Inputs_beyond_the_limits_are_worth_no_more_than_the_limits()
    {
        var far = Ride(new Hands(127, 255, 0, 0, 0), 400);

        Assert.Equal(Ride(new Hands(100, 100, 0, 0, 0), 400), far);
    }

    private static Snow.Descent Start() => new Snow(ReadyMountains.All[0] with { Bumps = 0, Trees = ReadyMountains.All[0].Trees with { Amount = 0, OnSlope = 0 }, Jumps = [] }).Start();

    private static Mark Ride(Hands hands, int steps)
    {
        var ride = Start();

        for (var i = 0; i < steps; i++)
        {
            ride.Play(hands);
        }

        return ride.Now;
    }

    private static (int Steps, Mark Landed, double MostSpun) Flight(int crouch, int flags)
    {
        var ride = Start();

        for (var i = 0; i < 300; i++)
        {
            ride.Play(new Hands(0, crouch, 0, 0, 0));
        }

        ride.Play(new Hands(0, crouch, Jump, 0, 0));
        Assert.True(ride.Now.IsAir);
        var (steps, spun) = (0, 0.0);

        for (; ride.Now.IsAir; steps++)
        {
            ride.Play(new Hands(0, crouch, flags, 0, 0));
            spun = Math.Max(spun, Math.Abs(ride.Now.Spun));
        }

        return (steps, ride.Now, spun);
    }
}
