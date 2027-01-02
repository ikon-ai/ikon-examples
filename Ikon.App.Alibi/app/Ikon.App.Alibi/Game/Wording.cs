/// <summary>Whether the words of a case say what its plot says, so that nobody is led astray by a clue that leaves something out.</summary>
public static class Wording
{
    private const int LongestPlace = 14;
    private const int LongestName = 9;

    /// <returns>What is wrong, in words for the writer to correct it by, or null.</returns>
    public static string? WhyNot(Case c)
    {
        var (plot, times, scene) = (c.Plot, c.Times, c.Places[c.Plot.Scene]);
        var names = c.Places.Concat(c.Suspects.Select(s => s.Name)).ToList();
        return
            c.Places.FirstOrDefault(p => p.Length is < 3 or > LongestPlace && !IsShortScript(p)) is { } place ? $"The place «{place}» needs a name of 3 to {LongestPlace} letters." :
            c.Suspects.FirstOrDefault(s => s.Name.Length is < 3 or > LongestName && !IsShortScript(s.Name)) is { } person ? $"The suspect «{person.Name}» needs a first name of 3 to {LongestName} letters." :
            names.SelectMany((a, i) => names.Skip(i + 1).Where(b => IsMixedUp(a, b)).Select(b => $"«{a}» and «{b}» are too much alike. Give one of them a very different name.")).FirstOrDefault() is { } alike ? alike :
            c.Title.Length == 0 || c.Happened.Length == 0 || c.Ending.Length == 0 ? "The title, the first sentence or the ending is empty." :
            c.Suspects.FirstOrDefault(s => s.Role.Length == 0 || s.Offended.Length == 0) is { } mute ? $"{mute.Name} needs a Role and an Offended, whether they lie or not." :
            c.Things.Any(t => t.Name.Length == 0 || t.Text.Length == 0) ? "Every thing needs a Name and a Text." :
            c.Happened.Length > 220 || c.Ending.Length > 420 || c.Suspects.Any(s => s.Confession.Length > 260 || s.Offended.Length > 160) || c.Things.Any(t => t.Text.Length > 170) ? "Some of the texts are too long." :
            c.Things.DistinctBy(t => t.Kind).Count() < c.Things.Count ? "Two things have the same Kind. Choose another thing for one of them." :
            !Testimony.Mentions(c.Happened, scene) || !c.Happened.Contains(times[plot.Time]) ? $"The first sentence must name the scene «{scene}» and the time {times[plot.Time]}." :
            c.Suspects.FirstOrDefault(s => Testimony.Mentions(c.Happened, s.Name)) is { } named ? $"The first sentence must not name {named.Name}." :
            plot.Lies.FirstOrDefault(l => !Testimony.Mentions(c.Suspects[l.Suspect].Confession, PlaceOf(c, l))) is { } silent ? $"The confession of {c.Suspects[silent.Suspect].Name} must say that they were in «{PlaceOf(c, silent)}» at {times[silent.Time]}." :
            c.Things.Select((t, i) => (t, Proof: plot.Proofs[i])).FirstOrDefault(x => !Proves(c, x.t, x.Proof)) is { t: not null } weak ? $"The text of «{weak.t.Name}» must have the time {times[weak.Proof.Time]}, the place «{c.Places[weak.Proof.Place]}»{(weak.Proof.Who is { } who ? $" and the name {c.Suspects[who].Name}" : " and nobody's name")} in it." : null;
    }

    /// <summary>English text with every place said as a person would: "in the orchard" where the writer put "in Orchard".</summary>
    public static string WithArticles(string text, IEnumerable<string> places) =>
        places.Aggregate(text, (t, place) => Regex.Replace(t, $@"\b(in|into|inside|at|to|from|near|by|behind|outside) {Regex.Escape(place)}\b", m => $"{m.Groups[1].Value} the {place.ToLowerInvariant()}", RegexOptions.CultureInvariant));

    private static string PlaceOf(Case c, Lie lie) => c.Places[c.Plot.Paths[lie.Suspect][lie.Time]];

    private static bool Proves(Case c, Thing thing, Proof proof) =>
        thing.Text.Contains(c.Times[proof.Time], StringComparison.Ordinal) && Testimony.Mentions(thing.Text, c.Places[proof.Place]) &&
        c.Suspects.Select((s, i) => (s, i)).All(x => Testimony.Mentions(thing.Text, x.s.Name) == (x.i == proof.Who));

    private static bool IsMixedUp(string a, string b)
    {
        var (first, second) = (Testimony.StemOf(a), Testimony.StemOf(b));
        return first.StartsWith(second, StringComparison.Ordinal) || second.StartsWith(first, StringComparison.Ordinal);
    }

    // Two signs can be a whole name in Japanese
    private static bool IsShortScript(string name) => name.Length is > 0 and <= 10 && name.Any(ch => ch is >= '\u3040' and <= '\u9FFF');
}
