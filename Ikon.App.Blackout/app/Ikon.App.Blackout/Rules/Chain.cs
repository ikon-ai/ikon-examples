/// <summary>What a clue is about.</summary>
public enum About
{
    /// <summary>What can be seen or known of the thing itself, or the digits or the order.</summary>
    Sight,

    /// <summary>The letters of a thing's name on the list. Only used when nothing about the things themselves tells them apart.</summary>
    Letters,

    /// <summary>Which thing it is not. The very last resort.</summary>
    Name,
}

/// <summary>One sentence that is true of a lock's answer, and a way to tell whether it is true of anything else.</summary>
public sealed class Clue<T>(string text, Func<T, bool> fits, About about = About.Sight)
{
    public string Text => text;

    public About About => about;

    public bool Fits(T candidate) => fits(candidate);
}

public enum LockKind
{
    /// <summary>One thing in the room, told from the others by what is true of it.</summary>
    Find,

    /// <summary>Three digits, entered on a keypad that opens when the thing it is on has been found.</summary>
    Code,

    /// <summary>Some things, to be scanned in the one order the clues allow.</summary>
    Order,
}

public abstract class PuzzleLock(LockKind kind, string title, string task)
{
    public LockKind Kind => kind;

    public string Title => title;

    /// <summary>What everybody in the room is told about it.</summary>
    public string Task => task;

    /// <summary>The clues, which are dealt among the people in the room.</summary>
    public abstract IReadOnlyList<string> Texts { get; }
}

public sealed class FindLock(string title, string task, Thing target, IReadOnlyList<Clue<Thing>> clues) : PuzzleLock(LockKind.Find, title, task)
{
    public Thing Target => target;

    public IReadOnlyList<Clue<Thing>> Clues => clues;

    public override IReadOnlyList<string> Texts => [.. clues.Select(c => c.Text)];
}

public sealed class CodeLock(string title, string task, Thing at, IReadOnlyList<int> code, IReadOnlyList<Clue<IReadOnlyList<int>>> clues) : PuzzleLock(LockKind.Code, title, task)
{
    public const int Digits = 3;

    /// <summary>The thing the keypad is on.</summary>
    public Thing At => at;

    public IReadOnlyList<int> Code => code;

    public IReadOnlyList<Clue<IReadOnlyList<int>>> Clues => clues;

    public override IReadOnlyList<string> Texts => [.. clues.Select(c => c.Text)];

    /// <summary>Every code a keypad takes: three digits from 1 to 9.</summary>
    public static IEnumerable<IReadOnlyList<int>> Every()
    {
        for (var a = 1; a <= 9; a++)
        {
            for (var b = 1; b <= 9; b++)
            {
                for (var c = 1; c <= 9; c++)
                {
                    yield return [a, b, c];
                }
            }
        }
    }
}

public sealed class OrderLock(string title, string task, IReadOnlyList<Thing> order, IReadOnlyList<Clue<IReadOnlyList<Thing>>> clues) : PuzzleLock(LockKind.Order, title, task)
{
    public IReadOnlyList<Thing> Order => order;

    public IReadOnlyList<Clue<IReadOnlyList<Thing>>> Clues => clues;

    public override IReadOnlyList<string> Texts => [.. clues.Select(c => c.Text)];

    /// <summary>Every order the lock's things can be scanned in.</summary>
    public IEnumerable<IReadOnlyList<Thing>> Every() => Orders([.. order.OrderBy(t => t.Id)]);

    private static IEnumerable<IReadOnlyList<Thing>> Orders(IReadOnlyList<Thing> things)
    {
        if (things.Count <= 1)
        {
            yield return things;
            yield break;
        }

        foreach (var first in things)
        {
            foreach (var rest in Orders([.. things.Where(t => t != first)]))
            {
                yield return [first, .. rest];
            }
        }
    }
}

/// <summary>The locks of one game, in the order they open.</summary>
public sealed record Chain(IReadOnlyList<PuzzleLock> Locks);

/// <summary>Builds the chain of a game from the things in a room. Nothing here comes from a model: it only said which things are there.</summary>
public static class Chains
{
    private static readonly string[] Places = ["first", "middle", "last"];

    /// <summary>The same things and the same seed always give the same chain.</summary>
    /// <exception cref="InvalidOperationException">The room has too few things, or a lock came out with more than one answer.</exception>
    public static Chain Build(IReadOnlyList<Thing> things, int seed)
    {
        if (things.Count < Rooms.Fewest)
        {
            throw new InvalidOperationException($"A chain needs {Rooms.Fewest} things");
        }

        var random = new Random(seed);
        var shuffled = Shuffle(things, random);

        // The fuse and the breaker are on the things that take about three clues to tell apart: fewer is no puzzle, and more is a list
        var finds = shuffled.Select(t => Find("The fuse", "The fuse is hidden on one thing in this room. Find it and scan it.", things, t, random)).OrderBy(l => Math.Abs(l.Clues.Count - 3)).ToList();
        var fuse = finds[0];
        var breakerAt = finds[1].Target;
        var keypadAt = shuffled.First(t => t != fuse.Target && t != breakerAt);
        var wired = Shuffle(things, random).Take(Math.Min(4, things.Count - 1)).ToList();

        var chain = new Chain(
        [
            fuse,
            Code("The keypad", $"A keypad is hidden on the {keypadAt.Label}. Scan it, then enter three digits.", keypadAt, random),
            Order("The wiring", $"{Sentence(wired.OrderBy(t => t.Id).Select(t => $"the {t.Label}"))} are wired together. Scan them in the right order.", wired, random),
            Find("The breaker", "The breaker is behind one last thing. Find it, scan it, and the lights come back.", things, breakerAt, random),
        ]);

        return Proof.Fault(chain, things) is { } fault ? throw new InvalidOperationException(fault) : chain;
    }

    private static FindLock Find(string title, string task, IReadOnlyList<Thing> things, Thing target, Random random)
    {
        // No clue can be argued with: it is only about what is known of the target, and it only rules out a thing of which the opposite is known.
        // A thing that nobody is sure of stays in, whatever the clue says, until another clue rules it out for certain
        var sight = Kinds.Sayings.Where(s => !target.IsUnsureOf(s.Trait))
            .Select(s => new Clue<Thing>(target.Has(s.Trait) ? s.Has : s.HasNot, t => t.IsUnsureOf(s.Trait) || t.Has(s.Trait) == target.Has(s.Trait))).ToList();

        if (target.Colour != Colour.Unsure)
        {
            sight.Add(new($"It is mostly {Word(target.Colour)}.", t => t.Colour == Colour.Unsure || t.Colour == target.Colour));
            sight.AddRange(things.Select(t => t.Colour).Distinct().Where(c => c != target.Colour && c != Colour.Unsure).Select(c => new Clue<Thing>($"It is not {Word(c)}.", t => t.Colour != c)));
        }

        if (target.Material != Material.Unsure)
        {
            sight.Add(new($"It is mostly {Made(target.Material)}.", t => t.Material == Material.Unsure || t.Material == target.Material));
            sight.AddRange(things.Select(t => t.Material).Distinct().Where(m => m != target.Material && m != Material.Unsure).Select(m => new Clue<Thing>($"It is not {Made(m)}.", t => t.Material != m)));
        }

        foreach (var other in things.Where(t => t != target))
        {
            // Bigger or smaller than another thing, by a whole step. A thing about as big as that one stays in
            if (target.Size != Size.Unsure && other.Size != Size.Unsure && target.Size != other.Size)
            {
                var isBigger = target.Size > other.Size;
                sight.Add(new($"It is {(isBigger ? "bigger" : "smaller")} than the {other.Label}.", t => t != other && (t.Size == Size.Unsure || t.Size == other.Size || t.Size > other.Size == isBigger)));
            }

            // Left or right of another thing in the same photo, with room between them. A thing that overlaps that one, or is in another photo, stays in
            if (target.IsLeftOf(other) || other.IsLeftOf(target))
            {
                var isLeft = target.IsLeftOf(other);
                sight.Add(new($"Seen from where the photo was taken, it is to the {(isLeft ? "left" : "right")} of the {other.Label}.", t => t != other && (isLeft ? !other.IsLeftOf(t) : !t.IsLeftOf(other))));
            }
        }

        // What a thing is called on the list is beyond argument too, but it is not something to look for in the room
        var letters = "abcdefghiklmnoprstuw".Select(letter =>
        {
            var isIn = target.Label.Contains(letter, StringComparison.Ordinal);
            var upper = char.ToUpperInvariant(letter);
            return new Clue<Thing>(isIn ? $"Its name on the list has the letter {upper} in it." : $"Its name on the list has no {upper} in it.", t => t.Label.Contains(letter, StringComparison.Ordinal) == isIn, About.Letters);
        }).ToList();

        // A clue that is true of nothing else gives the thing away by itself, so it comes after those that leave something to put together
        bool IsTelling(Clue<Thing> clue) => things.Count(clue.Fits) == 1;

        // When two things are alike in everything a clue can say, only naming the other one tells them apart
        var naming = things.Where(t => t != target).Select(t => new Clue<Thing>($"It is not the {t.Label}.", x => x.Id != t.Id, About.Name)).ToList();
        return new FindLock(title, task, target, Choose(things, t => t == target, random, 3, [.. sight.Where(c => !IsTelling(c))], [.. sight.Where(IsTelling)], letters, naming));
    }

    private static string Word(Colour colour) => colour.ToString().ToLowerInvariant();

    private static string Made(Material material) => material == Material.Leaves ? "leaves" : $"made of {material.ToString().ToLowerInvariant()}";

    private static CodeLock Code(string title, string task, Thing at, Random random)
    {
        int[] code = [random.Next(1, 10), random.Next(1, 10), random.Next(1, 10)];
        var pool = new List<Clue<IReadOnlyList<int>>>
        {
            new($"The three digits add up to {code.Sum()}.", c => c.Sum() == code.Sum()),
            new($"No digit is above {code.Max()}.", c => c.Max() <= code.Max()),
            new($"No digit is below {code.Min()}.", c => c.Min() >= code.Min()),
        };

        for (var i = 0; i < CodeLock.Digits; i++)
        {
            var (place, isOdd) = (i, code[i] % 2 == 1);
            pool.Add(new($"The {Places[i]} digit is {(isOdd ? "odd" : "even")}.", c => c[place] % 2 == 1 == isOdd));

            for (var j = 0; j < CodeLock.Digits; j++)
            {
                var (other, more) = (j, code[i] - code[j]);

                if (more > 0)
                {
                    pool.Add(new($"The {Places[i]} digit is {more} more than the {Places[j]} one.", c => c[place] - c[other] == more));
                    pool.Add(new($"The {Places[i]} digit is larger than the {Places[j]} one.", c => c[place] > c[other]));
                }
                else if (more == 0 && i < j)
                {
                    pool.Add(new($"The {Places[i]} and the {Places[j]} digit are the same.", c => c[place] == c[other]));
                }
            }
        }

        // A digit named outright is the last resort: sums and differences leave more to work out
        var naming = Enumerable.Range(0, CodeLock.Digits).Select(i => new Clue<IReadOnlyList<int>>($"The {Places[i]} digit is {code[i]}.", c => c[i] == code[i])).ToList();
        return new CodeLock(title, task, at, code, Choose([.. CodeLock.Every()], c => c.SequenceEqual(code), random, 3, pool, naming));
    }

    private static OrderLock Order(string title, string task, IReadOnlyList<Thing> order, Random random)
    {
        var pool = new List<Clue<IReadOnlyList<Thing>>>();

        for (var i = 0; i < order.Count; i++)
        {
            var thing = order[i];

            if (i > 0)
            {
                var before = order[i - 1];
                pool.Add(new($"The {thing.Label} comes right after the {before.Label}.", o => Place(o, thing) == Place(o, before) + 1));
                pool.Add(new($"The {thing.Label} is not first.", o => Place(o, thing) != 0));
            }

            if (i < order.Count - 1)
            {
                pool.Add(new($"The {thing.Label} is not last.", o => Place(o, thing) != o.Count - 1));
            }

            foreach (var later in order.Skip(i + 1))
            {
                pool.Add(new($"The {thing.Label} comes before the {later.Label}.", o => Place(o, thing) < Place(o, later)));
            }
        }

        var draft = new OrderLock(title, task, order, []);
        return new OrderLock(title, task, order, Choose([.. draft.Every()], o => o.SequenceEqual(order), random, 3, pool));
    }

    private static int Place(IReadOnlyList<Thing> order, Thing thing)
    {
        for (var i = 0; i < order.Count; i++)
        {
            if (order[i] == thing)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Picks clues that leave only the answer, then drops every clue the answer is still alone without. Of a few tries it keeps the one nearest to the number of clues aimed at.</summary>
    /// <param name="pools">The clues to pick from. A later pool is only used when the ones before it can't single the answer out.</param>
    private static IReadOnlyList<Clue<T>> Choose<T>(IReadOnlyList<T> candidates, Func<T, bool> isAnswer, Random random, int aim, params IReadOnlyList<Clue<T>>[] pools)
    {
        List<Clue<T>>? best = null;

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var left = candidates.Where(c => !isAnswer(c)).ToList();
            var chosen = new List<Clue<T>>();
            var from = new Dictionary<Clue<T>, int>();

            foreach (var (pool, number) in pools.Select((p, i) => (p, i)))
            {
                foreach (var clue in Shuffle(pool, random))
                {
                    if (left.Count == 0)
                    {
                        break;
                    }

                    if (left.Any(c => !clue.Fits(c)))
                    {
                        chosen.Add(clue);
                        from[clue] = number;
                        left = [.. left.Where(clue.Fits)];
                    }
                }
            }

            // A clue from a later pool goes first when one can be done without, so that a last resort never pushes a better clue out
            foreach (var clue in Shuffle(chosen, random).OrderByDescending(c => from[c]))
            {
                if (chosen.Count > 2 && candidates.Count(c => chosen.Where(other => other != clue).All(other => other.Fits(c))) == 1)
                {
                    chosen.Remove(clue);
                }
            }

            // One clue alone would leave nothing to put together, so a second true one goes with it
            if (chosen.Count == 1 && pools.SelectMany(p => Shuffle(p, random)).FirstOrDefault(c => c.Text != chosen[0].Text) is { } second)
            {
                chosen.Add(second);
            }

            if (best == null || Math.Abs(chosen.Count - aim) < Math.Abs(best.Count - aim))
            {
                best = chosen;
            }
        }

        return best!;
    }

    private static List<T> Shuffle<T>(IEnumerable<T> items, Random random)
    {
        var list = items.ToList();

        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }

    /// <summary>"the lamp, the mug and the plant", with a capital.</summary>
    public static string Sentence(IEnumerable<string> names)
    {
        var all = names.ToList();
        var text = all.Count <= 1 ? string.Concat(all) : $"{string.Join(", ", all.Take(all.Count - 1))} and {all[^1]}";
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}

/// <summary>Proves that a chain can be played: every lock has exactly one answer among everything its clues could mean, and it is the one the game will take.</summary>
public static class Proof
{
    public const int MostClues = 7;

    /// <returns>What is wrong with the chain, or null.</returns>
    public static string? Fault(Chain chain, IReadOnlyList<Thing> things)
    {
        if (chain.Locks.Count == 0 || chain.Locks[^1] is not FindLock)
        {
            return "A chain ends with something to find";
        }

        foreach (var (item, i) in chain.Locks.Select((l, i) => (l, i)))
        {
            var answers = Answers(item, things);
            var isKnown = item switch
            {
                FindLock find => things.Contains(find.Target),
                CodeLock code => things.Contains(code.At) && code.Code.Count == CodeLock.Digits,
                OrderLock order => order.Order.Count >= 3 && order.Order.Distinct().Count() == order.Order.Count && order.Order.All(things.Contains),
                _ => false,
            };

            if (!isKnown)
            {
                return $"Lock {i + 1} is about something that is not in the room";
            }

            if (answers != 1)
            {
                return $"Lock {i + 1} has {answers} answers";
            }

            if (item.Texts.Count is < 2 or > MostClues || item.Texts.Distinct(StringComparer.Ordinal).Count() != item.Texts.Count)
            {
                return $"Lock {i + 1} has {item.Texts.Count} clues, or the same one twice";
            }
        }

        return null;
    }

    /// <summary>How many answers fit all the clues of a lock, counting only when the answer the game takes is among them.</summary>
    public static int Answers(PuzzleLock item, IReadOnlyList<Thing> things) => item switch
    {
        FindLock find => find.Clues.All(c => c.Fits(find.Target)) ? things.Count(t => find.Clues.All(c => c.Fits(t))) : 0,
        CodeLock code => code.Clues.All(c => c.Fits(code.Code)) ? CodeLock.Every().Count(d => code.Clues.All(c => c.Fits(d))) : 0,
        OrderLock order => order.Clues.All(c => c.Fits(order.Order)) ? order.Every().Count(o => order.Clues.All(c => c.Fits(o))) : 0,
        _ => 0,
    };
}
