public enum Urgency
{
    /// <summary>Said between others. It is only heard when the radio is quiet.</summary>
    Overheard,
    Tip,
    ToYou,

    /// <summary>Cuts off what is being said.</summary>
    Now,
}

/// <summary>Something that has to be said to one pilot, before it is put into words.</summary>
/// <param name="Speaker">The name of a computer pilot, or null for the controller.</param>
/// <param name="GoodFor">Seconds after which it is no longer true or no longer matters.</param>
public sealed record RadioLine(int To, string Phrase, IReadOnlyDictionary<string, Word> Words, Urgency Urgency, double At, double GoodFor, string? Speaker = null);
