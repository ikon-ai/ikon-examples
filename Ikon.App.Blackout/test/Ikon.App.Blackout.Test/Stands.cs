/// <summary>Rooms and players that the tests share.</summary>
public static class Stands
{
    /// <summary>A room of a given size, made of kinds picked by a seed.</summary>
    public static IReadOnlyList<Thing> Room(int size, int seed)
    {
        var random = new Random(seed);
        var kinds = Kinds.Known.OrderBy(_ => random.Next()).Take(size);
        return Rooms.From(kinds.Select(k => new Seen(k)), withDetails: false);
    }

    /// <summary>A room as a model might have seen it: every fact about a thing is known two times in three, and the things stand side by side in one photo, some of them overlapping.</summary>
    public static IReadOnlyList<Thing> Seen(int size, int seed)
    {
        var random = new Random(seed);
        T Pick<T>() where T : struct, Enum => random.Next(3) == 0 ? default : Enum.GetValues<T>()[random.Next(1, Enum.GetValues<T>().Length)];

        return Rooms.From(Kinds.Known.OrderBy(_ => random.Next()).Take(size).ToList().Select((kind, i) =>
        {
            var left = i * 100 + random.Next(60);
            return new Seen(kind, null, Pick<Colour>(), Pick<Material>(), Pick<Size>(), Pick<Sure>(), Pick<Sure>(), Pick<Sure>(), Pick<Sure>(), Pick<Sure>(), random.Next(3) == 0 ? 0 : 1, left, left + 30 + random.Next(120));
        }), withDetails: false);
    }

    public static Game Game(IReadOnlyList<Thing> things, int seed) => new(things, Chains.Build(things, seed));

    /// <summary>Does what opens the lock that is open now, the way somebody would who knows the answer.</summary>
    public static Outcome Open(Game game)
    {
        switch (game.Current)
        {
            case FindLock find:
                return game.Scan(find.Target.Id);

            case CodeLock code:
                if (!game.IsKeypadOpen)
                {
                    game.Scan(code.At.Id);
                }

                return game.Enter(code.Code);

            case OrderLock order:
                var last = Outcome.Ignored;

                foreach (var thing in order.Order.Skip(game.Wired.Count))
                {
                    last = game.Scan(thing.Id);
                }

                return last;

            default:
                return Outcome.Ignored;
        }
    }

    /// <summary>A thing that is not the answer to scan now.</summary>
    public static Thing Wrong(Game game) => game.Current switch
    {
        FindLock find => game.Things.First(t => t != find.Target),
        CodeLock code => game.Things.First(t => t != code.At),
        OrderLock order => game.Things.First(t => t != order.Order[game.Wired.Count] && !game.Wired.Contains(t)),
        _ => game.Things[0],
    };
}

/// <summary>Somebody who plays a game through, for measuring how hard it is. Every scan and every thought takes time.</summary>
/// <param name="reads">How much of the clues they take in at first, from 0 to 1. After two mistakes at a lock they read all of them.</param>
/// <param name="learns">Whether mistakes make them read.</param>
public sealed class Player(double reads, double secondsToScan, double secondsToThink, Random random, bool learns = true)
{
    public static Player Careful(Random random) => new(1, 14, 25, random);

    /// <summary>Skims the clues, guesses among what still fits, and walks slowly.</summary>
    public static Player Careless(Random random) => new(0.6, 20, 12, random);

    /// <summary>Reads nothing and tries everything in turn, fast.</summary>
    public static Player Blind(Random random) => new(0, 5, 2, random, learns: false);

    /// <returns>The game when it is over.</returns>
    public Game Play(Game game)
    {
        while (game.Phase == Phase.Play)
        {
            var at = game.At;
            var missed = 0;
            game.Advance(secondsToThink);

            switch (game.Current)
            {
                case FindLock find:
                    var tried = new List<Thing>();

                    while (game.Phase == Phase.Play && game.At == at)
                    {
                        var known = Known(find.Clues, missed);
                        var pick = Pick(game.Things.Where(t => !tried.Contains(t) && known.All(c => c.Fits(t))));
                        tried.Add(pick);
                        missed += Act(game, () => game.Scan(pick.Id), secondsToScan);
                    }

                    break;

                case CodeLock code:
                    Act(game, () => game.Scan(code.At.Id), secondsToScan);
                    var entered = new List<string>();

                    while (game.Phase == Phase.Play && game.At == at)
                    {
                        var known = Known(code.Clues, missed);
                        var pick = Pick(CodeLock.Every().Where(c => !entered.Contains(string.Concat(c)) && known.All(k => k.Fits(c))));
                        entered.Add(string.Concat(pick));
                        missed += Act(game, () => game.Enter(pick), secondsToThink);
                    }

                    break;

                case OrderLock order:
                    var refused = new List<string>();

                    while (game.Phase == Phase.Play && game.At == at)
                    {
                        var known = Known(order.Clues, missed);
                        var pick = Pick(order.Every().Where(o => !refused.Contains(Key(o)) && known.All(k => k.Fits(o))));

                        foreach (var thing in pick.Skip(game.Wired.Count))
                        {
                            if (Act(game, () => game.Scan(thing.Id), secondsToScan) > 0)
                            {
                                missed++;
                                refused.Add(Key(pick));
                                break;
                            }
                        }
                    }

                    break;
            }
        }

        return game;
    }

    private static string Key(IEnumerable<Thing> order) => string.Join(' ', order.Select(t => t.Id));

    private List<Clue<T>> Known<T>(IReadOnlyList<Clue<T>> clues, int missed) => learns && missed >= 2 ? [.. clues] : [.. clues.Where(_ => random.NextDouble() < reads)];

    private T Pick<T>(IEnumerable<T> fitting)
    {
        var all = fitting.ToList();
        return all[random.Next(all.Count)];
    }

    /// <returns>1 when it was a mistake.</returns>
    private static int Act(Game game, Func<Outcome> act, double seconds)
    {
        game.Advance(seconds);
        return game.Phase == Phase.Play && act() == Outcome.Wrong ? 1 : 0;
    }
}
