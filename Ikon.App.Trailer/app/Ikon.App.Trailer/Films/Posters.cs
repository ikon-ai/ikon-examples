/// <summary>A film in the row under the screen.</summary>
public sealed record Poster(string Id, string Title, string Letters, string Picture);

/// <summary>
/// A person's list of films, newest first. Every change is made to the list as it is at that moment, never to a copy read earlier: a film can
/// be finished while another window of the same person is tidying the list.
/// </summary>
public static class Posters
{
    /// <returns>The list with the film in front, and the oldest films that no longer fit.</returns>
    public static (IReadOnlyList<Poster> List, IReadOnlyList<Poster> Dropped) With(IReadOnlyList<Poster> list, Poster poster, int most)
    {
        if (list.Any(p => p.Id == poster.Id))
        {
            return (list, []);
        }

        return ([poster, .. list.Take(most - 1)], [.. list.Skip(most - 1)]);
    }

    public static IReadOnlyList<Poster> Without(IReadOnlyList<Poster> list, IReadOnlySet<string> gone) =>
        list.Any(p => gone.Contains(p.Id)) ? [.. list.Where(p => !gone.Contains(p.Id))] : list;
}
