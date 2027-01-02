/// <summary>Makes sure that a new mountain can be ridden: the pilot in slope.js rides it first.</summary>
public static class Proof
{
    private const int MostTries = 4;

    /// <summary>Tames a mountain until the pilot has a clean ride: down with one fall at most, and through most of the gates.</summary>
    /// <exception cref="InvalidOperationException">The mountain is still too hard after several tries.</exception>
    public static (Mountain Mountain, Snow Snow) Find(Mountain mountain)
    {
        for (var turn = 1; ; turn++)
        {
            var snow = new Snow(mountain);
            var trial = snow.TryOut();

            if (IsClean(mountain, trial))
            {
                return (mountain, snow);
            }

            if (turn == MostTries)
            {
                throw new InvalidOperationException($"The pilot could not ride mountain {mountain.Id} after {MostTries} tries: {trial}");
            }

            mountain = MountainRules.Tame(mountain);
        }
    }

    public static bool IsClean(Mountain mountain, TrialRide trial) => trial.IsDone && trial.Falls <= 1 && trial.Gates * 10 >= mountain.Gates.Count * 6;
}
