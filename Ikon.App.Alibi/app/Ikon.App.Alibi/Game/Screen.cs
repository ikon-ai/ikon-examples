/// <summary>
/// All that a page may know about a play. The views are drawn from this alone, so what isn't here can't reach a browser. The culprit and the ending are in it only when the case is closed.
/// </summary>
public sealed record Screen(string CaseId, string Title, string Happened, string Picture, IReadOnlyList<string> Times, IReadOnlyList<SuspectOnScreen> Suspects, IReadOnlyList<ThingOnScreen> Things,
    IReadOnlyList<CardOnScreen> Board, Phase Phase, int Questions, DateTimeOffset? VoteEnds, IReadOnlyDictionary<string, int> Votes, bool CanName, int? Culprit, string Ending, TimeSpan Took)
{
    public CardOnScreen? Find(Card card) => Board.FirstOrDefault(c => c.Card == card);

    public static Screen Of(Play play)
    {
        var (c, plot, caught) = (play.Case, play.Case.Plot, play.CaughtSet);
        return new Screen(c.Id, c.Title, c.Happened, c.Picture, c.Times,
            [.. c.Suspects.Select((s, i) => new SuspectOnScreen(s.Name, s.Role, s.Look, caught.Contains(i), play.Cleared.Contains(i)))],
            [.. c.Things.Select((t, i) => new ThingOnScreen(t.Name, t.Kind, play.Board.Contains(Card.OfThing(i)) || play.IsOver ? t.Text : ""))],
            [.. play.Board.Select(card => On(c, plot, caught, card))],
            play.Phase, play.Questions, play.VoteEnds, play.Votes, Rules.WhyNotName(play) == null,
            play.IsOver ? plot.Culprit : null, play.IsOver ? c.Ending : "", play is { Began: { } began, Ended: { } ended } ? ended - began : TimeSpan.Zero);
    }

    private static CardOnScreen On(Case c, Plot plot, IReadOnlySet<int> caught, Card card)
    {
        if (card.Suspect is not { } suspect)
        {
            var proof = plot.Proofs[card.Index];
            return new CardOnScreen(card, proof.Time, c.Places[proof.Place], proof.Who is { } who ? [who] : [], proof.Who == null, null);
        }

        var story = plot.StoryOf(suspect, card.Index, caught.Contains(suspect));
        var before = plot.StoryOf(suspect, card.Index, false);
        return new CardOnScreen(card, card.Index, c.Places[story.Place], story.With, story.With.Count == 0, before.Place != story.Place ? c.Places[before.Place] : null);
    }
}

/// <param name="IsCleared">They were named, and didn't do it.</param>
public sealed record SuspectOnScreen(string Name, string Role, Look Look, bool IsCaught, bool IsCleared);

/// <param name="Text">Empty until somebody has picked the thing up.</param>
public sealed record ThingOnScreen(string Name, ThingKind Kind, string Text);

/// <param name="People">For a suspect's card who else was there, and for a thing who was.</param>
/// <param name="IsEmpty">Nobody else was there, or for a thing nobody at all.</param>
/// <param name="Lie">The place they first claimed, once they are caught.</param>
public sealed record CardOnScreen(Card Card, int Time, string Place, IReadOnlyList<int> People, bool IsEmpty, string? Lie);
