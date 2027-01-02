/// <summary>Questions and shows for the tests to start from.</summary>
internal static class Shows
{
    public static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    public static readonly Question Choice = new(Kind.Choice, "Which?", ["red", "green", "blue", "grey"], "green");
    public static readonly Question Bluff = new(Kind.Bluff, "It was ___.", ["a hat", "a boat", "a cake"], "the Moon");
    public static readonly Question Words = new(Kind.Words, "Say something", [], "");

    /// <summary>A show whose only question is open, with these people in it, each under their name as id.</summary>
    public static Show With(Question question, params string[] names) =>
        Rules.Open(names.Aggregate(new Show { Questions = [question] }, (show, name) => Rules.Join(show, name, name)), 0, Noon);
}
