/// <summary>Shows and herds for the tests.</summary>
internal static class Herds
{
    public static Show ShowWith(int people, int bots = 0, uint seed = 7)
    {
        var show = new Show(seed);

        for (var i = 0; i < people; i++)
        {
            show.Herd.Join($"p{i}", show.Tick);
        }

        for (var i = 0; i < bots; i++)
        {
            // The same spread of skill as the app gives a crowd
            show.Herd.Join($"bot:{i}", show.Tick, isBot: true, skill: show.Dice.Between(0.15f, 1f));
        }

        return show;
    }

    public static Animal Person(this Show show, int number) => show.Herd.Find($"p{number}")!;

    public static IEnumerable<Animal> People(this Show show) => show.Herd.All.Where(a => !a.IsBot);

    /// <summary>Steps until the show is in <paramref name="phase"/>, with every person's page saying hello each second so that nobody counts as asleep.</summary>
    public static void StepTo(this Show show, Phase phase, Kind? kind = null)
    {
        for (var i = 0; i < 20000 && !(show.Phase == phase && (kind == null || show.Game?.Kind == kind)); i++)
        {
            show.Tend();
            show.Step();
        }

        Assert.Equal(phase, show.Phase);
    }

    /// <summary>What every open page does without its person: it says that it is there.</summary>
    public static void Tend(this Show show)
    {
        if (show.Tick % Show.Rate != 0)
        {
            return;
        }

        foreach (var animal in show.People().Where(a => a.IsHere))
        {
            animal.HeardAt = show.Tick;
        }
    }

    /// <summary>The steps between two messages of a page while its person does something: hands.ts leaves 350 ms.</summary>
    public const int Told = 7;

    /// <summary>Plays the round that is on to its result. Each person does what <paramref name="act"/> says, told as often as a page tells.</summary>
    /// <param name="act">Gets the person and the step of the round, and gives the steer, the taps so far and whether they hold.</param>
    public static void PlayOut(this Show show, Func<Animal, int, (int Steer, int Taps, bool Hold)> act)
    {
        Assert.Equal(Phase.Play, show.Phase);

        while (show.Phase == Phase.Play)
        {
            foreach (var animal in show.People().Where(a => a.IsHere && show.At % Told == 0))
            {
                var (steer, taps, hold) = act(animal, show.At);
                show.Hear(animal, show.Round, steer, taps, hold, []);
            }

            show.Step();
        }
    }

    /// <summary>The bytes of one tap of the beat round, as a phone sends them.</summary>
    public static byte[] Tap(int beat, int offMs) => [(byte)beat, unchecked((byte)(sbyte)(offMs / 2))];
}
