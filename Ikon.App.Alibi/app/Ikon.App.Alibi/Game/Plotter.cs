/// <summary>Makes the bones of a new case by chance, and keeps only those that can be solved in one way.</summary>
public static class Plotter
{
    public const int FewestPeople = 3;
    public const int MostPeople = 5;

    private const int Tries = 20_000;

    public static Plot Make(int people, Random random)
    {
        for (var i = 0; i < Tries; i++)
        {
            var plot = Draw(people, random);

            if (WhyNotLively(plot) == null && Logic.WhyNotFair(plot) == null)
            {
                return plot;
            }
        }

        throw new InvalidOperationException($"No fair case with {people} suspects in {Tries} tries");
    }

    /// <returns>Why the case would be dull, or null.</returns>
    private static string? WhyNotLively(Plot plot) =>
        plot.Paths.Any(path => path.Distinct().Count() < 2) ? "Somebody stays in one place all day." :
        Enumerable.Range(0, plot.Places).Any(place => plot.Paths.All(path => !path.Contains(place))) ? "Nobody ever goes to one of the places." :
        plot.Proofs.DistinctBy(p => (p.Time, p.Place, p.Who)).Count() != plot.Proofs.Count ? "Two things prove the same." : null;

    private static Plot Draw(int people, Random random)
    {
        var places = people == FewestPeople ? 4 : 5;
        var (culprit, scene) = (random.Next(people), random.Next(places));

        // Never the first time, so that there is something before the deed
        var time = random.Next(1, Plot.Times);
        var paths = Enumerable.Range(0, people)
            .Select(p => (IReadOnlyList<int>)[.. Enumerable.Range(0, Plot.Times).Select(t => t != time ? random.Next(places) : p == culprit ? scene : Other(scene, places, random))]).ToList();

        // The culprit's lie and one or two small ones by people who hide something else
        var liars = Enumerable.Range(0, people).Where(p => p != culprit).OrderBy(_ => random.Next()).Take(people == FewestPeople ? 1 : random.Next(1, 3));
        var lies = new List<Lie> { new(culprit, time, Other(scene, places, random)) };

        foreach (var liar in liars)
        {
            var about = random.Next(2) == 0 ? time : random.Next(Plot.Times);
            lies.Add(new Lie(liar, about, Other(paths[liar][about], places, random)));
        }

        return new Plot(culprit, scene, time, places, paths, lies, [.. Enumerable.Range(0, people == MostPeople ? 4 : 3).Select(_ => ProofOf(paths, places, random))],
            [.. Enumerable.Range(0, people).Select(p => lies.FirstOrDefault(l => l.Suspect == p)?.Time ?? random.Next(Plot.Times))]);
    }

    private static int Other(int than, int places, Random random) => (than + random.Next(1, places)) % places;

    private static Proof ProofOf(IReadOnlyList<IReadOnlyList<int>> paths, int places, Random random)
    {
        var (time, place) = (random.Next(Plot.Times), random.Next(places));
        var there = Enumerable.Range(0, paths.Count).Where(p => paths[p][time] == place).ToList();
        return new Proof(time, place, there.Count == 0 ? null : there[random.Next(there.Count)]);
    }
}
