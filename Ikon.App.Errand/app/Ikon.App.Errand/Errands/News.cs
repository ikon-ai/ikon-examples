using System.Collections.Immutable;

public enum NewsKind
{
    New,
    Gone,
    Other,
}

/// <summary>Something that is different from the last time the errand was sent.</summary>
/// <param name="Label">What it is about, for <see cref="NewsKind.Other"/>.</param>
public sealed record News(NewsKind Kind, string Option, string Label = "", string Before = "", string Now = "");

/// <summary>Compares what an errand brought with what it had brought before.</summary>
public static class Compare
{
    public static ImmutableList<News> With(Earlier earlier, Errand errand)
    {
        var news = new List<News>();
        var picks = Judge.Pick(errand);

        foreach (var pick in picks)
        {
            if (earlier.Picks.Find(p => Names.AreSame(p.Name, pick.Name)) is not { } before)
            {
                news.Add(new News(NewsKind.New, pick.Name));
                continue;
            }

            foreach (var condition in errand.Brief!.Conditions)
            {
                var (was, now) = (Judge.Look(condition, before), Judge.Look(condition, pick));

                if (was.Fact is { } old && now.Fact is { } fact && IsOther(old, fact))
                {
                    news.Add(new News(NewsKind.Other, pick.Name, condition.Label, old.Value, fact.Value));
                }
            }
        }

        // An option that was only pushed out by better ones is still there
        news.AddRange(earlier.Picks.Where(p => !errand.Options.Any(o => Names.AreSame(o.Name, p.Name))).Select(p => new News(NewsKind.Gone, p.Name)));
        return [.. news];
    }

    // The same words read twice can be put differently, so only what was measured counts
    private static bool IsOther(Fact old, Fact now) =>
        old.Number is { } before && now.Number is { } after && old.Per == now.Per && Units.AreSame(old.Unit, now.Unit)
            ? Math.Abs(before - after) > 0.004
            : old.Answer != now.Answer && old.Answer != Answer.Unclear && now.Answer != Answer.Unclear;
}
