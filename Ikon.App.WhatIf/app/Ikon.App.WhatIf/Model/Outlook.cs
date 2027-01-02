/// <summary>The results of many seasons.</summary>
/// <param name="Results">What is left after each season, the worst first.</param>
public sealed record Spread(IReadOnlyList<long> Results)
{
    public int Seasons => Results.Count;

    public int Losing => Results.Count(r => r < 0);

    /// <summary>One season in ten is worse than this.</summary>
    public long Low => At(0.1);

    public long Middle => At(0.5);

    /// <summary>One season in ten is better than this.</summary>
    public long High => At(0.9);

    private long At(double share) => Results.Count == 0 ? 0 : Results[Math.Clamp((int)Math.Round(share * (Results.Count - 1)), 0, Results.Count - 1)];
}

/// <param name="Swing">How far the result moves when only this number goes from its lowest to its highest likely value.</param>
public sealed record Weight(Dial Dial, long Swing);

/// <param name="Better">In how many of the seasons the change left more money than no change did.</param>
/// <param name="Weights">The assumptions that move the result most, the heaviest first.</param>
public sealed record Outlook(Spread Now, Spread? Then, int Better, IReadOnlyList<Weight> Weights)
{
    public const int MostSeasons = 300;
    private const int FewestSeasons = 60;
    private const int FirstLook = 40;
    private const int SeedsForWeights = 6;
    private const ulong Seeds = 7_000_000;

    /// <summary>Runs a business through many seasons. Weather, people and every number that is only a guess differ from one to the next, and a change meets the same ones.</summary>
    /// <param name="longest">After this it makes do with fewer seasons. The spread says how many there were.</param>
    /// <param name="onFirstLook">Gets an early answer.</param>
    public static Outlook Of(Business now, WhatIf? whatIf, TimeSpan longest, CancellationToken stop, Action<Outlook>? onFirstLook = null)
    {
        var clock = Stopwatch.StartNew();
        var (before, after) = (new List<long>(MostSeasons), new List<long>(MostSeasons));
        var better = 0;

        for (var i = 0; i < MostSeasons && (i < FewestSeasons || clock.Elapsed < longest); i++)
        {
            stop.ThrowIfCancellationRequested();
            var seed = Seeds + (ulong)i;
            var world = Vary(now, seed);
            var result = Simulator.Run(world, seed).Ledger.Result;
            before.Add(result);

            if (whatIf != null)
            {
                var other = Simulator.Run(whatIf.Apply(world), seed).Ledger.Result;
                after.Add(other);
                better += other > result ? 1 : 0;
            }

            if (i == FirstLook - 1)
            {
                onFirstLook?.Invoke(Make([]));
            }
        }

        return Make(Weigh(now, stop));

        Outlook Make(IReadOnlyList<Weight> weights) => new(new Spread([.. before.Order()]), whatIf == null ? null : new Spread([.. after.Order()]), better, weights);
    }

    /// <summary>The season to show: one whose result is in the middle, so that what people watch is neither lucky nor unlucky.</summary>
    public static ulong MiddleSeason(Business business, int seasons = 31) =>
        Enumerable.Range(1, seasons).Select(i => (ulong)i).OrderBy(seed => Simulator.Run(business, seed).Ledger.Result).ElementAt(seasons / 2);

    /// <summary>The same business with each uncertain number somewhere between its lowest and highest likely value.</summary>
    public static Business Vary(Business business, ulong seed)
    {
        var varied = new Dictionary<Dial, Assumption>(business.Dials);

        foreach (var (dial, known) in business.Dials)
        {
            if (known.Low < known.High)
            {
                varied[dial] = known with { Value = Dials.Allowed(dial, business.Mode, Near(known, Chance.Unit(Chance.Mix(seed, 1000 + (int)dial), 1))) ?? known.Value };
            }
        }

        return business with { Dials = varied };
    }

    /// <summary>Half of the draws are below the value on the card and half above it, and most are near it. So a range that reaches further to one side doesn't move the middle.</summary>
    private static double Near(Assumption known, double chance)
    {
        var middle = Math.Clamp(known.Value, known.Low, known.High);
        return chance < 0.5 ? known.Low + (middle - known.Low) * Math.Sqrt(chance * 2) : known.High - (known.High - middle) * Math.Sqrt((1 - chance) * 2);
    }

    /// <summary>Moves one number at a time and looks how far the result goes. When nothing is uncertain, each number moves by a tenth.</summary>
    public static IReadOnlyList<Weight> Weigh(Business business, CancellationToken stop)
    {
        var uncertain = business.Dials.Where(d => d.Value.Low < d.Value.High).Select(d => (d.Key, d.Value.Low, d.Value.High)).ToList();

        if (uncertain.Count == 0)
        {
            uncertain = [.. business.Dials.Where(d => d.Value.Value > 0 && !Dials.Of(d.Key, business.Mode).IsWhole).Select(d => (d.Key, d.Value.Value * 0.9, d.Value.Value * 1.1))];
        }

        var weights = new List<Weight>();

        foreach (var (dial, low, high) in uncertain)
        {
            stop.ThrowIfCancellationRequested();
            var swing = Math.Abs(ResultWith(high) - ResultWith(low));

            if (swing > 0)
            {
                weights.Add(new Weight(dial, swing));
            }

            long ResultWith(double value)
            {
                var moved = business.With(dial, Assumption.Said(Dials.Allowed(dial, business.Mode, value) ?? value));
                return Enumerable.Range(0, SeedsForWeights).Sum(i => Simulator.Run(moved, Seeds + (ulong)i).Ledger.Result) / SeedsForWeights;
            }
        }

        return [.. weights.OrderByDescending(w => w.Swing)];
    }
}
