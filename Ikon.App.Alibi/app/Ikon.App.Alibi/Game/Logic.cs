/// <summary>Something on the board: what a suspect said about a time, or a thing.</summary>
/// <param name="Suspect">Who said it, or null for a thing.</param>
/// <param name="Index">The time they talked about, or which thing it is.</param>
public readonly record struct Card(int? Suspect, int Index)
{
    public static Card Of(int suspect, int time) => new(suspect, time);

    public static Card OfThing(int thing) => new(null, thing);

    public bool IsThing => Suspect == null;
}

/// <summary>Decides what contradicts what, and proves that a case can be solved. Nothing here knows about words, screens or AI.</summary>
public static class Logic
{
    /// <summary>
    /// Whether two cards can't both be true: they put somebody in two places at once, or somebody in a place where nobody else is said to have been.
    /// </summary>
    public static bool IsContradiction(Plot plot, IReadOnlySet<int> caught, Card a, Card b)
    {
        var (first, second) = (ClaimOf(plot, caught, a), ClaimOf(plot, caught, b));
        return first.Time == second.Time && first.Place is var x && second.Place is var y &&
            (x == y ? !first.Everybody(second.Named) || !second.Everybody(first.Named) : first.Named.Intersect(second.Named).Any());
    }

    /// <summary>Who lied, when two cards contradict each other. A thing never lies, and in a case that has been proved only one of two people does.</summary>
    public static int? Liar(Plot plot, IReadOnlySet<int> caught, Card a, Card b) =>
        !IsContradiction(plot, caught, a, b) ? null : new[] { a, b }.Where(c => IsLie(plot, caught, c)).Select(c => c.Suspect).FirstOrDefault();

    public static bool IsLie(Plot plot, IReadOnlySet<int> caught, Card card) =>
        card.Suspect is { } suspect && !caught.Contains(suspect) && plot.LieOf(suspect)?.Time == card.Index;

    public static IEnumerable<Card> AllCards(Plot plot) =>
        Enumerable.Range(0, plot.People).SelectMany(p => Enumerable.Range(0, Plot.Times).Select(t => Card.Of(p, t))).Concat(Enumerable.Range(0, plot.Proofs.Count).Select(Card.OfThing));

    public static int TimeOf(Plot plot, Card card) => card.IsThing ? plot.Proofs[card.Index].Time : card.Index;

    /// <summary>Two of these cards that catch somebody, or null when there are none yet.</summary>
    public static (Card A, Card B, int Liar)? FindLie(Plot plot, IReadOnlySet<int> caught, IReadOnlyCollection<Card> cards)
    {
        foreach (var lie in cards.Where(c => IsLie(plot, caught, c)))
        {
            foreach (var other in cards)
            {
                if (IsContradiction(plot, caught, lie, other))
                {
                    return (lie, other, lie.Suspect!.Value);
                }
            }
        }

        return null;
    }

    /// <summary>Plays the case to its end with every card on the board.</summary>
    /// <returns>For each suspect who can be caught, in which round: 1 for a lie that can be caught at once, 2 for one that needs somebody else's confession first.</returns>
    public static IReadOnlyDictionary<int, int> Solve(Plot plot)
    {
        var cards = AllCards(plot).ToList();
        var caught = new HashSet<int>();
        var rounds = new Dictionary<int, int>();

        for (var round = 1; ; round++)
        {
            var liars = plot.Lies.Select(l => l.Suspect).Where(s => !caught.Contains(s) && FindLie(plot, caught, [Card.Of(s, plot.LieOf(s)!.Time), .. cards.Where(c => !IsLie(plot, caught, c))]) != null).ToList();

            if (liars.Count == 0)
            {
                return rounds;
            }

            foreach (var liar in liars)
            {
                caught.Add(liar);
                rounds[liar] = round;
            }
        }
    }

    /// <returns>Why the case can't be played, or null when it has exactly one solution that the clues lead to.</returns>
    public static Unfair? WhyNotFair(Plot plot)
    {
        var people = Enumerable.Range(0, plot.People).ToList();

        if (people.Any(p => (plot.Paths[p][plot.Time] == plot.Scene) != (p == plot.Culprit)))
        {
            return Unfair.SceneNotTheCulpritsAlone;
        }

        if (plot.LieOf(plot.Culprit)?.Time != plot.Time || plot.Lies.Any(l => l.Place == plot.Paths[l.Suspect][l.Time]) || plot.Lies.DistinctBy(l => l.Suspect).Count() != plot.Lies.Count)
        {
            return Unfair.WrongLies;
        }

        if (plot.Lies.Any(l => l.Time == plot.Time && l.Place == plot.Scene))
        {
            return Unfair.LieAtTheScene;
        }

        if (plot.Proofs.Any(p => p.Who is { } who ? plot.Paths[who][p.Time] != p.Place : people.Any(s => plot.Paths[s][p.Time] == p.Place)))
        {
            return Unfair.FalseProof;
        }

        // Two lies that only contradict each other would leave nobody to believe
        var cards = AllCards(plot).ToList();
        var nobody = new HashSet<int>();

        if (cards.Any(a => cards.Any(b => a != b && IsLie(plot, nobody, a) && IsLie(plot, nobody, b) && IsContradiction(plot, nobody, a, b))))
        {
            return Unfair.LiesAgainstEachOther;
        }

        var rounds = Solve(plot);
        return
            rounds.Count != plot.Lies.Count ? Unfair.LieNeverCaught :
            rounds[plot.Culprit] < 2 ? Unfair.CulpritCaughtAtOnce :
            Solve(plot with { Proofs = [] }).ContainsKey(plot.Culprit) ? Unfair.ThingsNotNeeded :
            Suspicion.WhoCould(plot, nobody).Count < 2 ? Unfair.OneSuspectFromTheStart :
            !Suspicion.WhoCould(plot, rounds.Keys.ToHashSet()).SequenceEqual([plot.Culprit]) ? Unfair.NoSingleCulprit : null;
    }

    private sealed record Claim(int Time, int Place, IReadOnlyList<int> Named, bool IsWhole)
    {
        /// <summary>Whether this claim has room for these people in its place.</summary>
        public bool Everybody(IEnumerable<int> people) => !IsWhole || people.All(Named.Contains);
    }

    /// <summary>A suspect names everybody who was there. A thing names one, and says nothing about others, unless it proves that nobody was there.</summary>
    private static Claim ClaimOf(Plot plot, IReadOnlySet<int> caught, Card card)
    {
        if (card.Suspect is { } suspect)
        {
            var story = plot.StoryOf(suspect, card.Index, caught.Contains(suspect));
            return new Claim(card.Index, story.Place, [suspect, .. story.With], true);
        }

        var proof = plot.Proofs[card.Index];
        return new Claim(proof.Time, proof.Place, proof.Who is { } who ? [who] : [], proof.Who == null);
    }
}

/// <summary>Why a plot can't be played.</summary>
public enum Unfair
{
    /// <summary>Only the culprit may be at the scene at the time of the deed.</summary>
    SceneNotTheCulpritsAlone,

    /// <summary>The culprit lies about the time of the deed, everybody lies at most once, and a lie isn't true.</summary>
    WrongLies,

    /// <summary>Somebody claims to have been at the scene at the time of the deed.</summary>
    LieAtTheScene,

    /// <summary>A thing proves something that isn't true.</summary>
    FalseProof,

    /// <summary>Two lies contradict each other.</summary>
    LiesAgainstEachOther,

    /// <summary>A lie can't be caught.</summary>
    LieNeverCaught,

    /// <summary>The culprit is caught at once.</summary>
    CulpritCaughtAtOnce,

    /// <summary>The things in the room aren't needed.</summary>
    ThingsNotNeeded,

    /// <summary>There is only one who could have done it from the start.</summary>
    OneSuspectFromTheStart,

    /// <summary>The clues don't lead to one culprit.</summary>
    NoSingleCulprit,
}
