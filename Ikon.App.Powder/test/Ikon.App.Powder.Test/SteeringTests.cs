/// <summary>Plays made-up bodies to steering.js, 30 pictures a second, with the shaking that a camera gives. No real person is in these tests.</summary>
public class SteeringTests
{
    [Fact]
    public void Two_seconds_of_standing_still_are_enough()
    {
        var person = new Person();

        person.Do(2, new Pose());

        Assert.Equal("ready", person.Now.Phase);
    }

    [Fact]
    public void Walking_about_or_standing_crooked_sets_nothing()
    {
        var walker = new Person();
        var crooked = new Person();

        walker.Do(4, t => new Pose(Aside: 0.3 * Math.Sin(t * 2)));
        crooked.Do(4, new Pose(Lean: 18));

        Assert.Equal("looking", walker.Now.Phase);
        Assert.Equal("looking", crooked.Now.Phase);
    }

    [Fact]
    public void Standing_still_does_not_steer_although_the_picture_shakes()
    {
        var person = Person.Standing();

        var seen = person.Do(5, new Pose());

        Assert.All(seen, s => Assert.InRange(s.Lean, -0.05, 0.05));
        Assert.All(seen, s => Assert.True(s.Crouch < 0.05 && !s.Jump && !s.Arms));
    }

    [Theory]
    [InlineData(18, 1)]
    [InlineData(-18, -1)]
    public void Leaning_steers_to_the_persons_own_side_within_a_sixth_of_a_second(double degrees, int side)
    {
        var person = Person.Standing();

        var seen = person.Do(1, new Pose(Lean: degrees));

        Assert.True(seen[4].Lean * side > 0.5, $"{seen[4].Lean} after five pictures");
        Assert.InRange(seen[^1].Lean * side, 0.8, 1);
        Assert.DoesNotContain(seen, s => s.Jump);
    }

    [Fact]
    public void Crouching_is_seen_and_rising_slowly_is_not_a_jump()
    {
        var person = Person.Standing();

        var down = person.Do(1, t => new Pose(Crouch: Math.Min(1, t * 3)));
        var up = person.Do(2, t => new Pose(Crouch: Math.Max(0, 1 - t)));

        Assert.True(down[^1].Crouch > 0.85);
        Assert.True(up[^1].Crouch < 0.1);
        Assert.DoesNotContain(down.Concat(up), s => s.Jump);
    }

    [Fact]
    public void Straightening_quickly_is_one_jump()
    {
        var person = Person.Standing();
        person.Do(1, new Pose(Crouch: 1));

        var seen = person.Do(1, t => new Pose(Crouch: Math.Max(0, 1 - t / 0.2), Hop: t is > 0.2 and < 0.45 ? 0.2 : 0));

        Assert.Single(seen, s => s.Jump);
    }

    [Theory]
    [InlineData(0.05, false)]
    [InlineData(0.5, true)]
    [InlineData(0.95, false)]
    public void Only_arms_straight_out_spin(double arms, bool isOut)
    {
        var person = Person.Standing();

        Assert.Equal(isOut, person.Do(1, new Pose(Arms: arms))[^1].Arms);
    }

    [Fact]
    public void Somebody_who_leaves_the_picture_rides_straight_on_and_steers_again_when_they_are_back()
    {
        var person = Person.Standing();
        person.Do(0.5, new Pose(Lean: 18));

        var gone = person.Do(1, _ => null);
        var back = person.Do(0.5, new Pose(Lean: -18));

        // One lost picture is not somebody leaving
        Assert.True(gone[2].Lean > 0.5);
        Assert.InRange(gone[^1].Lean, -0.05, 0.05);
        Assert.Equal("nobody", gone[^1].Hint);
        Assert.True(back[^1].Lean < -0.8);
    }

    /// <param name="Lean">Degrees to the person's own right.</param>
    /// <param name="Arms">0 hanging, 0.5 straight out, 1 straight up.</param>
    /// <param name="Aside">How far from the middle, in heights of the picture.</param>
    private sealed record Pose(double Lean = 0, double Crouch = 0, double Hop = 0, double Arms = 0.05, double Aside = 0);

    private sealed record Seen(string Phase, string Hint, double Lean, double Crouch, bool Jump, bool Arms);

    private sealed class Person
    {
        private const double Aspect = 4 / 3.0;
        private const double Upper = 0.2;
        private readonly Engine _engine = new();
        private readonly JsValue _steering;
        private readonly JsonParser _json;
        private readonly Random _shake = new(7);
        private double _time = 10;

        public Person()
        {
            using var reader = new StreamReader(typeof(SteeringTests).Assembly.GetManifestResourceStream("steering.js")!);
            _engine.Modules.Add("steering", reader.ReadToEnd());
            _steering = _engine.Invoke(_engine.Modules.Import("steering").Get("createSteering"));
            _json = new JsonParser(_engine);
        }

        public Seen Now { get; private set; } = new("looking", "", 0, 0, false, false);

        public static Person Standing()
        {
            var person = new Person();
            person.Do(2.5, new Pose());
            return person;
        }

        public List<Seen> Do(double seconds, Pose pose) => Do(seconds, _ => pose);

        public List<Seen> Do(double seconds, Func<double, Pose?> pose)
        {
            var seen = new List<Seen>();

            for (var t = 0.0; t < seconds; t += 1 / 30.0)
            {
                _time += 1 / 30.0;
                var points = pose(t) is { } p ? _json.Parse(JsonSerializer.Serialize(Points(p))) : JsValue.Null;
                var s = _engine.Invoke(_steering.Get("read"), points, _time, Aspect).AsObject();
                Now = new Seen(s.Get("phase").AsString(), s.Get("hint").AsString(), s.Get("lean").AsNumber(), s.Get("crouch").AsNumber(), s.Get("jump").AsBoolean(), s.Get("arms").AsBoolean());
                seen.Add(Now);
            }

            return seen;
        }

        private object[] Points(Pose p)
        {
            var points = Enumerable.Repeat((X: 0.0, Y: 0.0), 33).ToArray();
            var hip = 0.34 - p.Crouch * 0.13;
            var shoulder = hip + Upper;
            points[0] = (0, shoulder + 0.09);

            // The person's own left is on the right of the picture
            foreach (var (side, first) in new[] { (1, 0), (-1, 1) })
            {
                var arm = Math.PI * p.Arms;
                points[11 + first] = (side * 0.07, shoulder);
                points[15 + first] = (side * (0.07 + 0.19 * Math.Sin(arm)), shoulder - 0.19 * Math.Cos(arm));
                points[23 + first] = (side * 0.04, hip);
                points[27 + first] = (side * 0.05, 0.02);
            }

            var turn = p.Lean * Math.PI / 180;
            double Shake() => (_shake.NextDouble() - 0.5) * 0.005;

            return
            [
                .. points.Select(q => new
                {
                    x = (Aspect / 2 + p.Aside + q.X * Math.Cos(turn) - q.Y * Math.Sin(turn) + Shake()) / Aspect,
                    y = 0.95 - p.Hop * 0.3 - (q.Y * Math.Cos(turn) + q.X * Math.Sin(turn)) + Shake(),
                    visibility = 0.95,
                }),
            ];
        }
    }
}
