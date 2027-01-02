/// <summary>Somebody who asked to be forgotten.</summary>
/// <param name="Key">The god they were.</param>
public sealed record Forgotten(string Key, DateTimeOffset At);

/// <summary>Takes a god out of a world, with everything that people remember of them.</summary>
public static class Forget
{
    /// <summary>Takes out those who came before they asked to be forgotten. Whoever came back afterwards stays.</summary>
    /// <returns>The keys of those who were in the world.</returns>
    public static IReadOnlyList<string> Those(World world, IEnumerable<Forgotten> forgotten)
    {
        var gone = forgotten.Where(f => world.GodOf(f.Key) is { } god && god.Since <= f.At).Select(f => f.Key).Distinct().ToList();

        foreach (var key in gone)
        {
            God(world, key);
        }

        return gone;
    }

    /// <summary>Whether this is still the same god as when something began. An answer to somebody who was forgotten meanwhile must not bring them back.</summary>
    public static bool IsStillThere(World world, God god) => world.GodOf(god.Key) is { } now && now.Since == god.Since;

    public static void God(World world, string key)
    {
        var name = world.GodOf(key)?.Name ?? "";
        var feast = world.FeastOf >= 0 && world.FeastOf < world.Beliefs.Count ? world.Beliefs[world.FeastOf] : null;
        world.Gods.RemoveAll(g => g.Key == key);
        world.Stars.RemoveAll(s => s.God == key);
        world.Story.RemoveAll(h => h.God == key);
        world.Beliefs.RemoveAll(b => b.God == key);
        world.Clouds.RemoveAll(c => c.God == key);
        world.FeastOf = feast == null ? -1 : world.Beliefs.IndexOf(feast);

        foreach (var thing in world.Things.Where(t => t.God == key))
        {
            thing.God = "";
        }

        foreach (var person in world.People)
        {
            person.Memories.RemoveAll(m => m.God == key);
            person.Trust.Remove(key);
            person.Thinks.Remove(key);

            if (person.Vow?.God == key)
            {
                person.Vow = null;
            }
        }

        // Others may be told about them by name, however it was written
        Names.Say(world, name, "somebody", isAnyCase: true);
    }
}
