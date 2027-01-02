// How offers are scored. This file is the whole rule book: change it to score your way.
//
//   0. An offer with a cell that nobody has looked for yet, or looked for in a part of the offer only, is not ranked and not put out: nothing is said of what nobody read.
//      The same holds for an offer with a scored cell or a must-have that has two readings: until the buyer has chosen, its value is unknown, and no winner is named on an unknown price.
//   1. Must-haves first. An offer that does not state a must-have, says no to it, or misses its limit is out, with the reason.
//   2. Each requirement gives each remaining offer 0 to 100 points:
//        Price, Lower, Date   the best (lowest, earliest) gets 100, the worst 0, and the others lie on the straight line between them
//        Higher               the same, with the highest best
//        YesNo                yes 100, no 0
//        not stated           0. A cell that is not proven gives 0 too. An offer with two readings in a scored cell is not ranked at all (step 0).
//      When all offers that state it state the same, each of them gets 100.
//   3. The total is the sum of weight x points, divided by the sum of the weights. The page shows that sum.
//
// Points are kept as whole tenths (0 to 1000), so every total is exact integer arithmetic and the browser, which adds up while a weight is dragged, gets the same figure as this code.

/// <summary>Why an offer is out.</summary>
public enum OutWhy
{
    None,
    NotStated,
    SaysNo,
    OverLimit,
    UnderLimit,

    /// <summary>The model claimed something for the must-have that the code could not prove.</summary>
    NotProven,

    /// <summary>Not out: a scored cell or a must-have of the offer can be read in two ways, and the buyer has not chosen. The offer takes no part in the ranking until they have.</summary>
    TwoReadings,

    /// <summary>Not out: the offer has a scored cell or a must-have that nobody has read for yet, so it takes no part in the ranking.</summary>
    Unread,
}

/// <summary>Why an offer gives no value for a requirement.</summary>
public enum Gap
{
    None,
    NotStated,
    NotProven,
    TwoReadings,

    /// <summary>Nobody has looked for it in the whole offer yet.</summary>
    Unread,
}

/// <summary>What an offer gives for a requirement: a value, or why there is none.</summary>
public readonly record struct Said(decimal? Value, Gap Gap = Gap.None)
{
    public static Said Of(decimal? value) => new(value, value == null ? Gap.NotStated : Gap.None);
}

/// <summary>Where one offer stands.</summary>
/// <param name="OutReq">The must-have that put it out, or nothing.</param>
/// <param name="Points">For each requirement, in order: 0 to 1000, tenths of a point.</param>
/// <param name="Total">The weighted total in tenths of a point.</param>
/// <param name="Rank">1 for the best. Offers with the same total share a rank. 0 for an offer that is out.</param>
public sealed record Standing(string Offer, OutWhy Out, string OutReq, IReadOnlyList<int> Points, int Total, int Rank)
{
    /// <summary>Whether the offer takes no part in the ranking: it is out, it has not been read, or it waits for the buyer to choose a reading.</summary>
    public bool IsOut => Out != OutWhy.None;
}

/// <summary>Who wins, and by how little.</summary>
/// <param name="Winner">The offer with the highest total, or nothing when the best two are level or no offer is in.</param>
/// <param name="Margin">By how many tenths of a point the winner leads.</param>
/// <param name="Decider">The requirement that gives the winner the most of that lead, or nothing.</param>
public sealed record Verdict(string Winner, string RunnerUp, int Margin, string Decider);

/// <summary>The smallest change of one weight that takes the lead from the winner.</summary>
/// <param name="Winner">The offer that would win outright. Empty when the change would make two offers level at the top, so that nobody wins.</param>
public sealed record Flip(string Req, int From, int To, string Winner);

public sealed record Ranking(IReadOnlyList<Standing> Standings, Verdict Verdict, Flip? Flip);

public static class Scoring
{
    public const int Full = 1000;

    /// <summary>Whether a value meets a must-have, and why not.</summary>
    /// <param name="value">What the offer states, or null when it does not.</param>
    public static OutWhy Must(Requirement requirement, decimal? value) => Must(requirement, Said.Of(value));

    public static OutWhy Must(Requirement requirement, Said said) =>
        !requirement.IsMust ? OutWhy.None
        : said.Value is not { } stated ? said.Gap switch { Gap.NotProven => OutWhy.NotProven, Gap.TwoReadings => OutWhy.TwoReadings, Gap.Unread => OutWhy.Unread, _ => OutWhy.NotStated }
        : requirement.Kind == Kind.YesNo ? (stated > 0m ? OutWhy.None : OutWhy.SaysNo)
        : requirement.Limit is not { } limit ? OutWhy.None
        : requirement.Kind == Kind.Higher ? (stated >= limit ? OutWhy.None : OutWhy.UnderLimit)
        : requirement.Kind is Kind.Lower or Kind.Price ? (stated <= limit ? OutWhy.None : OutWhy.OverLimit)
        : OutWhy.None;

    /// <summary>The points of each offer for one requirement, in tenths.</summary>
    /// <param name="values">What each offer that is still in states, or null.</param>
    public static IReadOnlyList<int> Points(Kind kind, IReadOnlyList<decimal?> values)
    {
        var stated = values.Where(v => v != null).Select(v => v!.Value).ToList();

        if (stated.Count == 0)
        {
            return [.. values.Select(_ => 0)];
        }

        if (kind == Kind.YesNo)
        {
            return [.. values.Select(v => v > 0m ? Full : 0)];
        }

        var (low, high) = (stated.Min(), stated.Max());
        var isMoreBetter = kind == Kind.Higher;

        return [.. values.Select(v => v is not { } value ? 0
            : high == low ? Full
            : (int)Math.Round((isMoreBetter ? value - low : high - value) / (high - low) * Full, MidpointRounding.AwayFromZero))];
    }

    /// <summary>The weighted total in tenths: the sum of weight x points over the sum of the weights, rounded half up. Whole numbers only.</summary>
    public static int Total(IReadOnlyList<int> weights, IReadOnlyList<int> points)
    {
        var (sum, by) = (0L, 0L);

        for (var i = 0; i < weights.Count; i++)
        {
            sum += (long)weights[i] * points[i];
            by += weights[i];
        }

        return by == 0 ? 0 : (int)((2 * sum + by) / (2 * by));
    }

    /// <param name="value">What an offer states for a requirement, or null: (requirement id, offer id).</param>
    public static Ranking Rank(IReadOnlyList<Requirement> requirements, IReadOnlyList<string> offers, Func<string, string, decimal?> value) => Rank(requirements, offers, (r, o) => Said.Of(value(r, o)));

    /// <param name="said">What an offer gives for a requirement: (requirement id, offer id).</param>
    public static Ranking Rank(IReadOnlyList<Requirement> requirements, IReadOnlyList<string> offers, Func<string, string, Said> said)
    {
        decimal? value(string requirement, string offer) => said(requirement, offer).Value;

        var outs = offers.Select(offer =>
        {
            // 0. Nothing is said of an offer that nobody has read: it is not ranked, and no must-have puts it out
            if (requirements.FirstOrDefault(r => (r.IsMust || r.Weight > 0) && said(r.Id, offer).Gap == Gap.Unread) is { } unread)
            {
                return (Why: OutWhy.Unread, Req: unread.Id);
            }

            // Nor of an offer whose value is one of two until the buyer has chosen: it is not ranked, not put out, and no winner is named over it or in its place
            if (requirements.FirstOrDefault(r => (r.IsMust || r.Weight > 0) && said(r.Id, offer).Gap == Gap.TwoReadings) is { } open)
            {
                return (Why: OutWhy.TwoReadings, Req: open.Id);
            }

            // 1. Must-haves
            foreach (var requirement in requirements)
            {
                if (Must(requirement, said(requirement.Id, offer)) is var why and not OutWhy.None)
                {
                    return (Why: why, Req: requirement.Id);
                }
            }

            return (Why: OutWhy.None, Req: "");
        }).ToList();
        var inIndex = Enumerable.Range(0, offers.Count).Where(i => outs[i].Why == OutWhy.None).ToList();

        // 2. Points, among the offers that are in
        var points = offers.Select(_ => new int[requirements.Count]).ToList();

        for (var r = 0; r < requirements.Count; r++)
        {
            var given = Points(requirements[r].Kind, [.. inIndex.Select(i => value(requirements[r].Id, offers[i]))]);

            for (var k = 0; k < inIndex.Count; k++)
            {
                points[inIndex[k]][r] = given[k];
            }
        }

        var weights = requirements.Select(r => r.Weight).ToList();
        var standings = Stand(offers, outs, points, weights);
        var verdict = Judge(requirements, standings, weights);
        return new Ranking(standings, verdict, FlipOf(requirements, offers, outs, points, weights, verdict.Winner));
    }

    // 3. Totals and ranks
    private static List<Standing> Stand(IReadOnlyList<string> offers, List<(OutWhy Why, string Req)> outs, List<int[]> points, IReadOnlyList<int> weights)
    {
        var totals = offers.Select((_, i) => outs[i].Why == OutWhy.None ? Total(weights, points[i]) : 0).ToList();
        return [.. offers.Select((offer, i) => new Standing(offer, outs[i].Why, outs[i].Req, points[i], totals[i],
            outs[i].Why != OutWhy.None ? 0 : 1 + Enumerable.Range(0, offers.Count).Count(j => outs[j].Why == OutWhy.None && totals[j] > totals[i])))];
    }

    private static bool IsLevel(IReadOnlyList<Standing> standings, IReadOnlyList<int> weights) =>
        weights.Sum() > 0 && standings.Where(s => !s.IsOut).OrderByDescending(s => s.Total).Take(2).ToList() is [var first, var second] && first.Total == second.Total;

    private static Verdict Judge(IReadOnlyList<Requirement> requirements, IReadOnlyList<Standing> standings, IReadOnlyList<int> weights)
    {
        var best = standings.Where(s => !s.IsOut).OrderByDescending(s => s.Total).ToList();

        // Two offers level at the top: nobody wins
        if (best.Count == 0 || weights.Sum() == 0 || (best.Count > 1 && best[0].Total == best[1].Total))
        {
            return new Verdict("", "", 0, "");
        }

        if (best.Count == 1)
        {
            return new Verdict(best[0].Offer, "", 0, "");
        }

        // The requirement that gives the winner the most of its lead
        var (decider, most) = ("", 0);

        for (var r = 0; r < requirements.Count; r++)
        {
            var lead = weights[r] * (best[0].Points[r] - best[1].Points[r]);

            if (lead > most)
            {
                (decider, most) = (requirements[r].Id, lead);
            }
        }

        return new Verdict(best[0].Offer, best[1].Offer, best[0].Total - best[1].Total, decider);
    }

    /// <summary>Tries every other weight for every requirement, one at a time, and returns the nearest one under which the winner no longer wins: another offer wins outright, or two are level at the top.
    /// A weight that leaves nothing scored is no such change.</summary>
    private static Flip? FlipOf(IReadOnlyList<Requirement> requirements, IReadOnlyList<string> offers, List<(OutWhy Why, string Req)> outs, List<int[]> points, IReadOnlyList<int> weights, string winner)
    {
        if (winner.Length == 0)
        {
            return null;
        }

        for (var step = 1; step <= Requirements.MostWeight; step++)
        {
            for (var r = 0; r < requirements.Count; r++)
            {
                foreach (var to in new[] { weights[r] + step, weights[r] - step })
                {
                    if (to is < 0 or > Requirements.MostWeight)
                    {
                        continue;
                    }

                    var tried = weights.Select((w, i) => i == r ? to : w).ToList();

                    var stood = Stand(offers, outs, points, tried);

                    if (Judge(requirements, stood, tried).Winner is var other && other != winner && (other.Length > 0 || IsLevel(stood, tried)))
                    {
                        return new Flip(requirements[r].Id, weights[r], to, other);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Tenths of a point as the page writes them: 918 is "91.8".</summary>
    public static string Shown(int tenths) => string.Create(CultureInfo.InvariantCulture, $"{tenths / 10}.{Math.Abs(tenths % 10)}");
}
