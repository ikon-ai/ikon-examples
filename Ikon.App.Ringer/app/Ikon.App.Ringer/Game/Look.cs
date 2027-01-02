using StringInfo = System.Globalization.StringInfo;

/// <summary>The colours that code has to know. The rest of the look is in the theme and in ringer.css.</summary>
public static class Look
{
    /// <summary>The Ringer's own colour, which no person gets.</summary>
    public const string Ringer = "#FF4B1F";

    /// <summary>One for each place at the table. Dark words are readable on all of them.</summary>
    public static IReadOnlyList<string> Inks { get; } = ["#FF9EC4", "#8FB8FF", "#FFC21A", "#59D6C0", "#C3A5FF", "#B9C4CC", "#FFA36B", "#7FDB6A"];

    /// <summary>The first letter of a name, or its first emoji as a whole, for those who drew no face.</summary>
    public static string InitialOf(string name) => StringInfo.GetNextTextElement(name).ToUpperInvariant();

    /// <summary>The made-up names of the last round.</summary>
    public static IReadOnlyList<string> Aliases { get; } = ["Pickle", "Comet", "Waffle", "Moose", "Velvet", "Turnip", "Disco", "Biscuit", "Pudding", "Rocket", "Noodle", "Captain"];
}
