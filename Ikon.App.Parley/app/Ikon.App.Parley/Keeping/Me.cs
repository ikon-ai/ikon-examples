/// <summary>How a person sat down last time.</summary>
/// <param name="IsChecked">Whether the name has passed the check. A name kept before names were checked has not.</param>
public sealed record Me(string Name, string Language, bool IsLow, bool IsChecked = false);
