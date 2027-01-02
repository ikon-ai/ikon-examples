/// <summary>What two people take away from talking to each other.</summary>
public static class Talks
{
    // They like each other less for it than others would
    private static readonly (int, int)[] Rubs = [(Cast.Odd, Cast.Kip), (Cast.Nettle, Cast.Sorrel), (Cast.Nettle, Cast.Barlo), (Cast.Fenna, Cast.Bruna), (Cast.Odd, Cast.Juno)];

    public static void End(World world, Person a, Person b)
    {
        var warmth = Rubs.Contains((a.Id, b.Id)) || Rubs.Contains((b.Id, a.Id)) ? world.Pick([-6, -3, 3]) : world.Pick([-3, 2, 4, 5]);
        Life.Like(a, b.Id, warmth);
        Life.Like(b, a.Id, warmth);
        Pass(world, a, b);
        Pass(world, b, a);
    }

    /// <summary>The heaviest thing that one has seen goes on to the other, once and no further.</summary>
    private static void Pass(World world, Person from, Person to)
    {
        var news = from.Memories.Where(m => !m.IsHearsay && m.Weight >= 3 && m.About != to.Id && m.Day >= world.Day - 2).MaxBy(m => m.Weight);

        if (news == null || to.Memories.Any(m => m.About == from.Id && m.IsHearsay))
        {
            return;
        }

        Life.Remember(world, to, new Memory(world.Day, $"{from.Who.Name} told me: \u201c{news.Text}\u201d", news.God, 1, from.Id, IsHearsay: true));

        // What others say of a god counts a third of what they have seen themselves
        if (news.God.Length > 0)
        {
            Life.Trust(to, news.God, (from.Trust.GetValueOrDefault(news.God) - to.Trust.GetValueOrDefault(news.God)) / 6);
        }
    }

    /// <summary>What an AI-written talk did to the two. The model only says closer, cooler or the same.</summary>
    public static void Settle(World world, Person a, Person b, Turn turn)
    {
        var more = turn switch { Turn.Closer => 7, Turn.Cooler => -7, _ => 0 };
        Life.Like(a, b.Id, more);
        Life.Like(b, a.Id, more);
    }

    /// <summary>What somebody feels for another one, in a word.</summary>
    public static string Feeling(int likes) => likes switch { > 65 => "loves", > 35 => "is fond of", > 10 => "likes", > -10 => "is unsure about", > -30 => "is cross with", _ => "can't stand" };
}

public enum Turn { Same, Closer, Cooler }
