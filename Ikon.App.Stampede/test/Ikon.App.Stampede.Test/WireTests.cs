/// <summary>What goes to the pages. wire.ts reads these bytes, so their order is a contract.</summary>
public class WireTests
{
    private static int Short(byte[] bytes, int at) => bytes[at] | (bytes[at + 1] << 8);

    [Fact]
    public void TheStateOfAFullHallFitsInAFewBytesInEveryRound()
    {
        var show = ShowWith(300, 300);
        show.Start();
        var most = 0;
        HashSet<(Phase, Kind?)> seen = [];

        while (show.Phase != Phase.Final)
        {
            show.Tend();
            show.Step();

            if (seen.Add((show.Phase, show.Game?.Kind)) || show.Tick % 40 == 0)
            {
                most = Math.Max(most, Wire.State(show).Length);
            }
        }

        Assert.Equal(13, seen.Count);
        Assert.InRange(most, Wire.Header + 1, 64);
    }

    [Fact]
    public void TheStateBeginsWithThePhaseTheClockAndTheScores()
    {
        var show = ShowWith(6, 3);
        show.Start();
        show.StepTo(Phase.Play, Kind.Rope);

        for (var i = 0; i < 10; i++)
        {
            show.Step();
        }

        show.Scores[2] = 345;
        var state = Wire.State(show);

        Assert.Equal((byte)Phase.Play, state[0]);
        Assert.Equal((byte)Kind.Rope, state[1]);
        Assert.Equal(1, state[2]);
        Assert.Equal(Show.Order.Length, state[3]);
        Assert.Equal(show.Game!.Length - show.At, Short(state, 4));
        Assert.Equal(show.Game.Length, Short(state, 6));
        Assert.Equal(9, Short(state, 8));
        Assert.Equal(345, Short(state, 12 + 2 * 2));
        Assert.Equal(show.Herd.Sizes()[3], Short(state, 28 + 2 * 3));
        Assert.Equal(Wire.Header + 5, state.Length);
    }

    [Fact]
    public void APhaseThatWaitsForTheHostHasNoClock()
    {
        var state = Wire.State(ShowWith(1));

        Assert.Equal(0xFFFF, Short(state, 4));
        Assert.Equal(255, state[1]);
        Assert.Equal(Wire.Header, state.Length);
    }

    [Fact]
    public void TheRosterHasNamesAndNeverAUserId()
    {
        var show = ShowWith(3);
        show.Herd.Name(show.Person(1), "Mia");
        show.Herd.Leave("p2", 0);

        var roster = Wire.Roster(show.Herd);
        var text = Encoding.Latin1.GetString(roster);

        Assert.Equal(3, Short(roster, 0));
        Assert.Contains("Mia", text, StringComparison.Ordinal);
        Assert.DoesNotContain("p1", text, StringComparison.Ordinal);

        // The first animal: place, team, kind, here, and a name of no letters
        Assert.Equal(show.Person(0).Place, Short(roster, 2));
        Assert.Equal(show.Person(0).Team, roster[4]);
        Assert.Equal(show.Person(0).Species, roster[5]);
        Assert.Equal(1, roster[6]);
        Assert.Equal(0, roster[7]);

        // The third animal's person has no page open
        Assert.Equal(0, roster[^2] & 1);
    }

    [Fact]
    public void EachPhoneFindsItsPointsAtItsOwnPlace()
    {
        var show = ShowWith(5);
        show.Herd.Remove("p1");
        var animal = show.Person(3);
        (animal.Gained, animal.Points) = (17, 230);

        var points = Wire.Points(show.Herd);

        Assert.Equal(17, Short(points, 4 * animal.Place));
        Assert.Equal(230, Short(points, 4 * animal.Place + 2));
        Assert.Equal(0, Short(points, 4 * 1 + 2));
        Assert.Equal(4 * 5, points.Length);
    }

    [Fact]
    public void TheBestAnimalsAreThoseWithTheMostPoints()
    {
        var show = ShowWith(6);
        show.Person(4).Points = 50;
        show.Person(1).Points = 80;
        show.Person(2).Points = 50;
        show.Person(5).Points = 10;

        Assert.Equal([show.Person(1).Place, show.Person(2).Place, show.Person(4).Place], Wire.Best(show.Herd).Select(a => a.Place));
    }
}
