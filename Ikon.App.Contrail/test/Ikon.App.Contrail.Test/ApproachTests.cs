public class ApproachTests
{
    // Somebody who does only what the controller says has to end up on the runway, from wherever they start
    [Theory]
    [InlineData("linnet", -3300, 330, 2050, 62)]
    [InlineData("linnet", 4500, 700, 1500, 250)]
    [InlineData("linnet", 600, 250, 1700, 160)]
    [InlineData("tern", 1000, 400, -500, 90)]
    [InlineData("tern", 5500, 300, 2600, 180)]
    [InlineData("kite", 1500, 500, -4500, 200)]
    [InlineData("kite", -1000, 300, 500, 0)]
    [InlineData("linnet", -3300, 350, 2050, 100)]
    public void Following_the_words_leads_onto_the_runway(string airfield, float x, float y, float z, float yaw)
    {
        var start = Given.Flying(0, x, y, z, yaw, speed: 54);
        var trouble = Land(start, Tower.WayTo(Given.World.Airfield(airfield)!, start, Given.Calm), (0, 0));
        Assert.True(trouble == null, trouble);
    }

    [Fact]
    public void Everybody_lands_from_anywhere_and_in_any_wind()
    {
        var random = new Random(5);
        List<string> lost = [];

        for (var i = 0; i < 80; i++)
        {
            var airfield = Given.World.Airfields[i % 3];
            var (x, z) = Geo.Ahead(airfield.X, airfield.Z, random.Next(360), 700 + random.Next(4500));
            var start = Given.Flying(0, x, 250 + random.Next(500), z, random.Next(360), speed: 40 + random.Next(30));
            var landing = new Landing(airfield, i % 2 == 0 ? airfield.Heading : airfield.Heading + 180);

            if (Land(start, landing, Geo.Ahead(0, 0, random.Next(360), random.Next(3))) is { } trouble)
            {
                lost.Add(trouble);
            }
        }

        Assert.True(lost.Count == 0, $"{lost.Count} did not land, such as this one:\n{string.Join("\n", lost.Select(l => string.Join("\n", l.Split("\n").TakeLast(7))))}");
    }

    /// <returns>Null when they came down on the runway in time, else what they heard and where they are.</returns>
    private static string? Land(Fix fix, Landing landing, (float X, float Z) wind)
    {
        const double Dt = 0.1;

        // Her voice takes this long to get to the page and to say the part that matters
        const double Voice = 2.5;
        var coach = new Coach(landing);
        Step? told = null;
        Queue<(double At, Step Step)> onAir = [];
        List<string> heard = [$"{landing.Airfield.Id} {landing.Heading}, wind {wind}"];

        for (var now = 0.0; now < 300; now += Dt)
        {
            if (coach.Watch(fix, now) is { } step)
            {
                onAir.Enqueue((now + Voice, step));
                var (along, beside) = landing.Airfield.From(fix.X, fix.Z, landing.Heading);
                heard.Add($"{now:0} s, along {along:0} beside {beside:0}, {fix.Y:0} m, {fix.Speed:0} m/s, {fix.Yaw:0}: {step.Advice} {step.Heading:0}, {step.ToGo:0} to go");
            }

            while (onAir.TryPeek(out var next) && next.At <= now)
            {
                told = onAir.Dequeue().Step;
            }

            // The runway itself shows the way in the last metres
            var eye = told is { Advice: Advice.LiftNose } last ? last with { Heading = landing.Heading - Math.Clamp(landing.Airfield.From(fix.X, fix.Z, landing.Heading).Beside, -20, 20) } : told;
            fix = Obey(fix, eye, (float)Dt);
            fix = fix with { X = fix.X + wind.X * (float)Dt, Z = fix.Z + wind.Z * (float)Dt };

            if (fix.Y <= landing.Airfield.Height + 0.5f)
            {
                return landing.Airfield.IsOnRunway(fix.X, fix.Z) ? null : $"{string.Join("\n", heard)}\nDown beside the runway at {landing.Airfield.From(fix.X, fix.Z, landing.Heading)}";
            }
        }

        return $"{string.Join("\n", heard)}\nStill in the air";
    }

    /// <summary>A beginner: turns to the last heading they heard, and holds it.</summary>
    private static Fix Obey(Fix fix, Step? told, float dt)
    {
        // A heading is said in tens
        var heading = told is { } heard ? MathF.Round(heard.Heading / 10) * 10 : fix.Yaw;
        var climb = told?.Advice switch
        {
            Advice.Lower => -8f,
            Advice.Higher => 3f,
            Advice.LiftNose => -2f,
            Advice.GoAround => 6f,
            Advice.Turn or Advice.Good when told.Value.IsFinal => -3.6f,

            // Somebody who is coming down goes on with it in a turn
            Advice.Turn or Advice.Slower => MathF.Min(0, fix.Climb),
            _ => 0f,
        };
        var yaw = Geo.Whole(fix.Yaw + Math.Clamp(Geo.Turn(fix.Yaw, heading), -14 * dt, 14 * dt));
        var speed = told?.Advice == Advice.Slower ? 31 : told?.Advice == Advice.GoAround ? 54 : fix.Speed;
        var (x, z) = Geo.Ahead(fix.X, fix.Z, yaw, speed * dt);
        return fix with { At = fix.At + dt, X = x, Z = z, Y = fix.Y + climb * dt, Yaw = yaw, Climb = climb, Speed = speed, Throttle = speed < 40 ? 0.1f : 0.6f };
    }

    [Fact]
    public void Nobody_is_told_to_do_what_they_are_doing()
    {
        var landing = new Landing(Given.World.Airfield("linnet")!, 70);
        var coach = new Coach(landing);
        var fix = Given.Flying(0, -6000, 300, 6000, yaw: 200);
        var first = coach.Watch(fix, 0)!.Value;
        Assert.Equal(Advice.Turn, first.Advice);

        // Turning the right way, at ten degrees a second
        var way = MathF.Sign(Geo.Turn(fix.Yaw, first.Heading));

        for (var now = 0.5; now < 8; now += 0.5)
        {
            Assert.Null(coach.Watch(fix with { At = now, Yaw = Geo.Whole(200 + way * 10 * (float)now) }, now));
        }
    }

    [Fact]
    public void Lands_against_a_real_wind_and_the_short_way_in_a_weak_one()
    {
        var linnet = Given.World.Airfield("linnet")!;
        var fromWest = Given.Flying(0, -4000, 300, 3000, yaw: 70);
        Assert.Equal(70, Tower.WayTo(linnet, fromWest, Given.Calm).Heading);
        Assert.Equal(250, Tower.WayTo(linnet, fromWest, new Weather(250, 8, 0, 0, 0, 0)).Heading);
    }
}
