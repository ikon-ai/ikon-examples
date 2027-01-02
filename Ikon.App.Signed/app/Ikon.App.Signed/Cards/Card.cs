/// <summary>The front of a card, and what the card is about.</summary>
/// <param name="Name">Whom it is for.</param>
/// <param name="Occasion">Why, in a few words and in the language of the card.</param>
/// <param name="Said">What the maker said about it.</param>
/// <param name="Language">The language of the song, as in "en" or "fi".</param>
/// <param name="Type">Which of the title fonts, from 0.</param>
/// <param name="Style">Which of the styles in <see cref="Styles"/> the song has.</param>
/// <param name="Art">The file with the picture, or nothing while it is being drawn.</param>
public sealed record Front(string Name, string Occasion, string Title, string Said, string Language, string Paper, string Inside, string Foil, int Type, string Style, string Art = "");

/// <summary>A sticker on a signature. Its place is in the units of the signature's paper.</summary>
public sealed record Sticker(int Kind, double X, double Y, double Size, double Turn);

/// <summary>What one person has put on the card. Everything in it has been checked and may be shown.</summary>
/// <param name="Ink">The lines of the pen (see Ink.cs).</param>
/// <param name="Read">What the drawn lines say, as somebody who looked at them read it.</param>
/// <param name="Photo">The file with the photo, or nothing.</param>
/// <param name="Height">How high the paper is that it needs.</param>
/// <param name="Number">The order in which people came.</param>
public sealed record Signature(string Id, string UserId, string Name, int Number)
{
    public string Words { get; init; } = "";
    public int Hand { get; init; }
    public int Color { get; init; }
    public IReadOnlyList<Sticker> Stickers { get; init; } = [];
    public byte[] Ink { get; init; } = [];
    public string Read { get; init; } = "";
    public string Photo { get; init; } = "";
    public double Height { get; init; } = CardRules.LowestPiece;

    /// <summary>How often words that a song may sing were taken away or replaced.</summary>
    public int Rewritten { get; init; }

    /// <summary>How often something on it was checked.</summary>
    public int Checks { get; init; }

    /// <summary>Nothing but a name so far.</summary>
    [JsonIgnore]
    public bool IsBare => Words.Length == 0 && Ink.Length == 0 && Photo.Length == 0 && Stickers.Count == 0;

    /// <summary>What a song can be made of.</summary>
    [JsonIgnore]
    public string Text => string.Join(' ', new[] { Words, Read }.Where(t => t.Length > 0));
}

/// <summary>A song that was made of the signatures.</summary>
/// <param name="File">The file with its sound.</param>
/// <param name="Asked">The signatures with words on the card when the song was made, each with its <see cref="Signature.Rewritten"/> of that time.</param>
/// <param name="Style">Its style from <see cref="Styles"/>.</param>
public sealed record Song(IReadOnlyList<SungLine> Lines, double Seconds, string File, string Style, IReadOnlyDictionary<string, int> Asked)
{
    /// <summary>Everybody whose words are sung, in the order of the song.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Sung => [.. Lines.SelectMany(l => l.From).Distinct()];
}

public enum Phase
{
    /// <summary>People are signing the card, and the person it is for can't see it yet.</summary>
    Signing,

    /// <summary>The card is in its envelope and may be opened.</summary>
    Given,
    Opened,
}

/// <summary>A card with everything on it.</summary>
/// <param name="GiveAt">From when the person it is for may open it, or null while the maker hasn't given it.</param>
/// <param name="Thanks">What the person the card is for wrote back.</param>
/// <param name="ThankedBy">The user who wrote it, so that it can be deleted with everything else of theirs.</param>
/// <param name="Fronts">How many pictures were drawn for it.</param>
/// <param name="Songs">How many songs were begun for it.</param>
/// <param name="Wishes">How often the maker or whom it is for said something that had to be checked.</param>
public sealed record Card(string Id, string UserId)
{
    public Front? Front { get; init; }
    public Song? Song { get; init; }

    /// <summary>The song of a card that was already given was deleted, because somebody whose words it sang took them off the card.</summary>
    public bool IsSongTaken { get; init; }
    public DateTimeOffset? GiveAt { get; init; }
    public DateTimeOffset? OpenedAt { get; init; }
    public string Thanks { get; init; } = "";
    public string ThankedBy { get; init; } = "";
    public int Fronts { get; init; }
    public int Songs { get; init; }
    public int Wishes { get; init; }

    /// <summary>Kept in a table of their own.</summary>
    [JsonIgnore]
    public IReadOnlyList<Signature> Signatures { get; init; } = [];

    public Phase PhaseAt(DateTimeOffset now) => OpenedAt != null ? Phase.Opened : GiveAt <= now ? Phase.Given : Phase.Signing;

    public Signature? Find(string id) => Signatures.FirstOrDefault(s => s.Id == id);
}
