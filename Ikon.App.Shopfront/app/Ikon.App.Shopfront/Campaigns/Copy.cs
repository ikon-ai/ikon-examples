/// <summary>The places for words in a campaign.</summary>
public enum Slot { Headline, Subline, Post, Story, Banner, Call, FilmOne, FilmTwo, Name, About, PointOne, PointTwo, PointThree }

/// <summary>All the words of a campaign in one language.</summary>
/// <param name="Language">A code in <see cref="Languages"/>.</param>
public sealed record Copy(string Language, IReadOnlyDictionary<Slot, string> Words)
{
    public string this[Slot slot] => Words.GetValueOrDefault(slot, "");

    /// <summary>The longest text a design has room for.</summary>
    public static int LongestOf(Slot slot) => slot switch
    {
        Slot.Headline => 42,
        Slot.Subline => 90,
        Slot.Post or Slot.Story or Slot.Banner => 48,
        Slot.Call => 26,
        Slot.FilmOne or Slot.FilmTwo => 34,
        Slot.Name => 40,
        Slot.About => 320,
        _ => 80,
    };

    public static string LabelOf(Slot slot) => slot switch
    {
        Slot.Headline => "Headline",
        Slot.Subline => "Line under it",
        Slot.Post => "Post",
        Slot.Story => "Story",
        Slot.Banner => "Banner",
        Slot.Call => "Button",
        Slot.FilmOne => "First words",
        Slot.FilmTwo => "Then",
        Slot.Name => "Name",
        Slot.About => "Description",
        Slot.PointOne => "First point",
        Slot.PointTwo => "Second point",
        _ => "Third point",
    };

    public Copy With(Slot slot, string text) => this with { Words = new Dictionary<Slot, string>(Words) { [slot] = Clean(text, LongestOf(slot)) } };

    /// <summary>Takes only some of the words of another copy, so that a change can't touch the rest.</summary>
    public Copy With(Copy other, IReadOnlyCollection<Slot> slots) => slots.Aggregate(this, (copy, slot) => copy.With(slot, other[slot]));

    /// <summary>One line without control characters, cut at a word when it is too long.</summary>
    public static string Clean(string? text, int longest)
    {
        var line = string.Join(' ', new string([.. (text ?? "").Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim('"', '“', '”');

        if (line.Length <= longest)
        {
            return line;
        }

        var end = char.IsHighSurrogate(line[longest - 1]) ? longest - 1 : longest;
        var space = line.LastIndexOf(' ', end);
        return line[..(space > longest / 2 ? space : end)].TrimEnd(' ', ',', '.', ';', ':', '-');
    }
}
