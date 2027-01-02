public enum MeetKind { Play, Chase, Hide, Share }

/// <summary>
/// What two creatures do when they meet. It follows from their traits alone, so the same two always do the same, whichever of them walked up to the other.
/// </summary>
/// <param name="FirstLeads">Whether the first creature is the one that chases, hides or gives. In play nobody leads.</param>
public sealed record Meeting(MeetKind Kind, bool FirstLeads)
{
    public static Meeting Of(IReadOnlyCollection<Trait> first, IReadOnlyCollection<Trait> second)
    {
        // A timid creature hides from a frightening one
        if (Either(IsTimid, IsScary, bolderLeads: false) is { } hides)
        {
            return new Meeting(MeetKind.Hide, hides);
        }

        // A fierce creature chases whatever doesn't stand up to it. Two fierce ones, or a fierce and a brave one, wrestle, which is play
        if (Either(t => t.Contains(Trait.Fierce), t => !t.Contains(Trait.Fierce) && !t.Contains(Trait.Brave), bolderLeads: true) is { } chases)
        {
            return new Meeting(MeetKind.Chase, chases);
        }

        // A gentle creature gives, and a greedy one is given to by anybody who isn't greedy or grumpy
        if (Either(t => t.Contains(Trait.Gentle), _ => true, bolderLeads: false) is { } gives)
        {
            return new Meeting(MeetKind.Share, gives);
        }

        if (Either(t => !t.Contains(Trait.Greedy) && !t.Contains(Trait.Grumpy), t => t.Contains(Trait.Greedy), bolderLeads: false) is { } feeds)
        {
            return new Meeting(MeetKind.Share, feeds);
        }

        // Two timid creatures hide from each other, and the less bold one goes first
        if (IsTimid(first) && IsTimid(second))
        {
            return new Meeting(MeetKind.Hide, Boldness(first) <= Boldness(second));
        }

        return new Meeting(MeetKind.Play, true);

        // Null unless one creature fits the first rule and the other creature the second. True when the first creature leads. When it fits both ways round, boldness decides who leads, and the first creature leads when both are equally bold
        bool? Either(Func<IReadOnlyCollection<Trait>, bool> one, Func<IReadOnlyCollection<Trait>, bool> other, bool bolderLeads)
        {
            var (firstFits, secondFits) = (one(first) && other(second), one(second) && other(first));

            if (firstFits && secondFits)
            {
                var bolder = Boldness(first) - Boldness(second);
                return bolder == 0 || bolder > 0 == bolderLeads;
            }

            return firstFits ? true : secondFits ? false : null;
        }
    }

    public static bool IsScary(IReadOnlyCollection<Trait> traits) => traits.Contains(Trait.Fierce) || traits.Contains(Trait.Grumpy);

    public static bool IsTimid(IReadOnlyCollection<Trait> traits) => traits.Contains(Trait.Shy) && !traits.Contains(Trait.Brave) && !traits.Contains(Trait.Fierce);

    /// <summary>How much a creature dares, which settles who leads when both could.</summary>
    public static int Boldness(IReadOnlyCollection<Trait> traits) => traits.Sum(t => t switch
    {
        Trait.Fierce or Trait.Brave => 2,
        Trait.Grumpy or Trait.Playful or Trait.Silly => 1,
        Trait.Shy => -2,
        Trait.Gentle or Trait.Sleepy => -1,
        _ => 0,
    });
}
