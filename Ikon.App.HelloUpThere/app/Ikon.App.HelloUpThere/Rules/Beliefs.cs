/// <summary>How people make days, sayings and shrines out of what really happened.</summary>
public static class Beliefs
{
    private const int MostBeliefs = 12;
    private const double Soon = 40;

    /// <summary>What today will be remembered for, or null when nothing much has happened or the day has a name already.</summary>
    public static Happening? Seed(World world)
    {
        if (world.Beliefs.Any(b => b.Day == world.Day) || world.Prayer != null || world.FeastUntil > world.Time)
        {
            return null;
        }

        var known = world.Beliefs.TakeLast(3).Select(b => b.Because).ToHashSet();
        return world.Story.Where(h => h.Day == world.Day && h.God.Length > 0 && h.Weight >= 4 && h.Time < world.Time - Soon && !known.Contains(h.Text))
            .MaxBy(h => (world.Beliefs.Any(b => b.Sign == h.Sign) ? 0 : 1, h.Weight, h.Time));
    }

    /// <summary>The name and saying when the AI has none.</summary>
    public static (string Name, string Saying, Rite Rite) Ready(Happening of) => of.Sign switch
    {
        Sign.Fish => ("the Day of the Thrown Fish", "Look up before you sit down", Rite.HoldHandsUp),
        Sign.Rain => ("the Day It Rained on Request", "Ask first, then fetch the bucket", Rite.HoldHandsUp),
        Sign.Star => ("the Night of the New Star", "One more is always possible", Rite.SitInSilence),
        Sign.Rock => ("the Day the Rock Moved", "Nothing is as heavy as it looks", Rite.HopOnOneLeg),
        Sign.Flight => ("the Day of the Long Way Up", "Tie your shoes, you may leave the ground", Rite.HopOnOneLeg),
        Sign.Sheep => ("the Day of the High Sheep", "Even a sheep has its day", Rite.WalkInCircle),
        Sign.Tree => ("the Day of the Falling Seed", "Leave room for a tree", Rite.WalkInCircle),
        _ => ("the Day of the Loud Sky", "Listen twice, then do it", Rite.Sing),
    };

    public static Belief Found(World world, Happening of, string name, string saying, Rite rite, int by)
    {
        var belief = new Belief(world.Day, name, saying, by, of.Sign, rite, of.God, of.Text);
        world.Beliefs.Add(belief);

        if (world.Beliefs.Count > MostBeliefs)
        {
            world.Beliefs.RemoveAt(0);
        }

        foreach (var person in world.People)
        {
            Life.Trust(person, of.God, 3);
        }

        Works.Honour(world, belief);
        Life.Celebrate(world, world.Beliefs.Count - 1);
        return belief;
    }
}
