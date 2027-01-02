/// <summary>A full hall: the rules take every phone's input in every step and still have one small state for everybody.</summary>
public class LoadTests
{
    [Fact]
    public void AHallOfSixHundredPlaysAWholeShow()
    {
        // 300 people whose programs each send five messages a second, of which three count, and 300 computer animals
        var show = ShowWith(300, 300, seed: 21);
        show.Start();
        var (heard, steps, states, bytes) = (0, 0, 0, 0L);

        while (show.Phase != Phase.Final)
        {
            if (show.Phase == Phase.Play)
            {
                foreach (var animal in show.People())
                {
                    if ((show.At + animal.Place) % 4 != 0)
                    {
                        continue;
                    }

                    var beat = (show.At + 6) / Beat.Period;
                    show.Hear(animal, show.Round, animal.Place % 3 == 0 ? -70 : 70, show.At / 5, show.At > 60 + animal.Place % 40, Tap(beat, animal.Place % 60 - 30));
                    heard++;
                }
            }

            show.Tend();
            show.Step();
            steps++;

            if (steps % 2 == 0)
            {
                bytes += Wire.State(show).Length;
                states++;
            }
        }

        Assert.Equal(600, show.Herd.Here);
        Assert.True(heard > 100_000, $"{heard} inputs");
        Assert.All(show.Scores, score => Assert.True(score > 0));
        Assert.True(show.People().Count(a => a.Points > 0) >= 290);
        Assert.True(bytes / states <= 64);

        // Everybody's points go out as one message, and the whole herd for the big screen as another
        Assert.Equal(4 * 600, Wire.Points(show.Herd).Length);
        Assert.InRange(Wire.Roster(show.Herd).Length, 600 * 6, 600 * 8);
    }
}
