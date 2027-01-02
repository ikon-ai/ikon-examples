namespace Ikon.App.Gridlock.Test;

public class CityTest
{
    private const float Step = 0.02f;

    private static City NewCity(int size = 4, float traffic = 12f)
    {
        var city = new City(size, new Random(7)) { Traffic = traffic };
        city.Build(size);
        return city;
    }

    [Fact]
    public void Crossing_cars_never_meet_in_a_junction_and_no_junction_stays_blocked()
    {
        var city = NewCity(size: 3, traffic: 20f);

        // The boxes the simulation keeps clear are drawn at (index + 0.35) blocks
        float block = 1f / (city.Size - 0.3f);
        var taps = new Random(3);
        float halfBox = City.IntersectionHalf * block;

        for (int tick = 0; tick < 6000; tick++)
        {
            city.Run(Step, Step);

            if (tick % 40 == 0)
            {
                city.FlipLight(taps.Next(city.Lights.Count));
            }

            Assert.All(city.Lights, light => Assert.True(light.AllRedUntil - light.Since < 4f, "A junction never emptied"));
            var streetInBox = new Dictionary<int, int>();

            foreach (var car in city.Lanes.SelectMany(lane => lane))
            {
                int along = (int)MathF.Round(car.S / block - 0.35f);

                if (along < 0 || along >= city.Size || MathF.Abs((along + 0.35f) * block - car.S) > halfBox)
                {
                    continue;
                }

                int junction = car.Axis == 0 ? car.Lane * city.Size + along : along * city.Size + car.Lane;
                int street = streetInBox.GetValueOrDefault(junction, car.Axis);
                Assert.Equal(street, car.Axis);
                streetInBox[junction] = car.Axis;
            }
        }
    }

    [Fact]
    public void A_new_green_is_kept_until_its_minimum_time_has_passed()
    {
        var city = NewCity();
        city.AiDrives = true;
        int first = city.Lights[0].Go;

        Assert.False(city.SetPhase(0, 1 - first));

        city.Run(City.MinGreenSeconds + 0.1f, Step);
        Assert.True(city.SetPhase(0, 1 - first));
        Assert.Equal(first, city.Lights[0].Go);

        city.Run(1f, Step);
        Assert.Equal(1 - first, city.Lights[0].Go);
    }

    [Fact]
    public void A_decision_made_for_a_larger_city_is_ignored_for_lights_that_are_gone()
    {
        var city = NewCity(size: 8);
        city.Build(3);

        Assert.False(city.SetPhase(63, 1));
        Assert.Equal(9, city.Lights.Count);
    }

    [Fact]
    public void The_timers_and_the_ai_are_measured_apart_and_a_new_traffic_level_starts_both_again()
    {
        var city = NewCity();
        city.Run(10f, Step);
        Assert.NotNull(city.TimerSpeed);
        Assert.Null(city.AiSpeed);

        double? timers = city.TimerSpeed;
        city.AiDrives = true;
        city.Run(10f, Step);
        Assert.NotNull(city.AiSpeed);
        Assert.Equal(timers, city.TimerSpeed);

        city.ResetComparison();
        Assert.Null(city.TimerSpeed);
        Assert.Null(city.AiSpeed);
    }

    [Fact]
    public void The_timers_change_the_lights_when_the_ai_stops_answering()
    {
        var city = NewCity();
        city.AiDrives = true;
        city.ApplyPlan(index => city.Lights[index].Go);
        int first = city.Lights[0].Go;

        city.Run(3f, Step);
        Assert.Equal(first, city.Lights[0].Go);

        city.Run(6f, Step);
        Assert.Equal(1 - first, city.Lights[0].Go);
    }

    // The frontend's decodeFrame reads these bytes at the same places
    [Fact]
    public void A_snapshot_packs_eight_bytes_per_car_and_one_per_light()
    {
        var city = NewCity();
        city.Run(8f, Step);
        var snapshot = city.Snapshot();
        var car = city.Lanes.SelectMany(lane => lane).First();

        Assert.Equal(city.LiveCars * 8, snapshot.Cars.Length);
        Assert.Equal(16, snapshot.Lights.Length);
        Assert.Equal(car.Id, BitConverter.ToUInt16(snapshot.Cars.AsSpan(0, 2)));
        Assert.Equal(car.S, BitConverter.ToUInt16(snapshot.Cars.AsSpan(2, 2)) / 65535f, 3);
        Assert.Equal(car.Lane, snapshot.Cars[5]);
        Assert.Equal(car.Axis, snapshot.Cars[6] & 1);
        Assert.Equal(car.Dir > 0 ? 0 : 2, snapshot.Cars[6] & 2);

        for (int i = 0; i < snapshot.Lights.Length; i++)
        {
            Assert.Equal(city.Lights[i].Go, snapshot.Lights[i] & 1);
        }
    }
}
