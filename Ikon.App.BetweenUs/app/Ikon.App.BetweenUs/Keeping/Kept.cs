/// <summary>A line of a kept transcript.</summary>
/// <param name="By">The user id of the phone it was said into. Deleting that person's data deletes the line from every copy.</param>
/// <param name="OnlyFor">The user id of the one holder who reads the line, when it is from before the second phone was let in. Null when every holder reads it.</param>
public sealed record KeptLine(int Number, Side Side, string By, string Original, string Translation, string From, string To, string? OnlyFor = null);

/// <summary>A conversation the two chose to keep.</summary>
/// <param name="Near">The language of the near half when it ended.</param>
public sealed record Kept(string Id, DateTimeOffset At, string Near, string Far, IReadOnlyList<KeptLine> Lines);

/// <summary>A kept transcript in a list.</summary>
public sealed record KeptTitle(string Id, DateTimeOffset At, string Near, string Far, int Lines);

/// <summary>The two languages a person last had on their phone.</summary>
public sealed record Choice(string Near, string Far);
