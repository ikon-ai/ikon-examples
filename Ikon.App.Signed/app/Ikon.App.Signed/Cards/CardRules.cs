/// <summary>What may happen to a card, and when. Each change has a "WhyNot" that says why it can't be made, or null.</summary>
public static partial class CardRules
{
    public const int MostSignatures = 120;
    public const int LongestName = 30;
    public const int LongestWords = 280;
    public const int LongestThanks = 280;
    public const int LongestWish = 500;
    public const int MostStickers = 10;
    public const int StickerKinds = 12;
    public const int Hands = 6;
    public const int Colors = 8;
    public const int MostFronts = 6;
    public const int MostSongs = 8;
    public const int MostWishes = 60;

    /// <summary>The most signatures with nothing but a name that one person can have at a time.</summary>
    public const int MostBare = 3;

    /// <summary>A signature is checked at most this often, because each check costs a little.</summary>
    public const int MostChecks = 500;
    public const int LargestPhoto = 700_000;
    public const double LowestPiece = 150;
    public const double HighestPiece = 700;

    /// <summary>How long a card stays that nobody gave, counted from its last change.</summary>
    public static readonly TimeSpan KeepUngiven = TimeSpan.FromDays(60);

    /// <summary>How long a card stays after it was given.</summary>
    public static readonly TimeSpan KeepGiven = TimeSpan.FromDays(730);

    public static readonly TimeSpan LatestGiving = TimeSpan.FromDays(50);

    /// <summary>Text on one line, without spaces at its ends, and not longer than allowed.</summary>
    public static string Clean(string? text, int longest)
    {
        var clean = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (clean.Length <= longest)
        {
            return clean;
        }

        // Never half of a letter that takes two places, such as an emoji
        var end = char.IsHighSurrogate(clean[longest - 1]) ? longest - 1 : longest;
        return clean[..end].TrimEnd();
    }

    public static string? WhyNotDraw(Card card, DateTimeOffset now) =>
        WhyNotChange(card, now) ?? (card.Fronts >= MostFronts ? $"You have made {MostFronts} fronts, which is the most." : null);

    /// <param name="isAnother">The person says that they only have the same name.</param>
    /// <param name="userId">Who signs.</param>
    public static string? WhyNotSign(Card card, string name, string userId, bool isAnother, DateTimeOffset now) =>
        card.Front == null ? "This card has no front yet. Come back in a minute."
        : WhyNotChange(card, now) ?? (
            name.Length == 0 ? "Write your name first."
            : IsWhomItIsFor(card, name) && !isAnother ? $"This card is a surprise for {card.Front.Name}."
            : card.Signatures.Count(s => s.UserId == userId && s.IsBare) >= MostBare ? "Write something under the names you have first."
            : card.Signatures.Count >= MostSignatures ? $"This card is full. {MostSignatures} people have signed it."
            : null);

    /// <summary>What was said is checked by a model, and that is limited too.</summary>
    public static string? WhyNotWish(Card card) => card.Wishes >= MostWishes ? "This card can't take any more messages." : null;

    public static string? WhyNotCheck(Signature signature) => signature.Checks >= MostChecks ? $"This signature has been changed {MostChecks} times, which is the most." : null;

    /// <summary>Whether a name is that of the person who must not see the card yet.</summary>
    public static bool IsWhomItIsFor(Card card, string name)
    {
        if (card.Front == null)
        {
            return false;
        }

        var (asked, whom) = (LyricRules.Plain(name), LyricRules.Plain(card.Front.Name));
        return asked.Length > 0 && whom.Length > 0 && (asked == whom || asked.Split(' ')[0] == whom.Split(' ')[0]);
    }

    /// <summary>Signatures stay as they are once the card is given.</summary>
    public static string? WhyNotChange(Card card, DateTimeOffset now) => card.PhaseAt(now) == Phase.Signing ? null : "The card has been given, so nothing on it changes any more.";

    /// <summary>Everybody can take off their own signature at any time. The maker can take off any, until the card is given.</summary>
    /// <param name="mine">The signature of the one who asks, if they have one.</param>
    public static string? WhyNotTakeOff(Card card, string id, string mine, bool isMaker, DateTimeOffset now) =>
        card.Find(id) == null ? "That signature has been taken off already."
        : id == mine ? null
        : isMaker ? WhyNotChange(card, now)
        : "Only the maker of the card can take off somebody else's signature.";

    /// <summary>The card without a signature.</summary>
    public static Card Without(Card card, string id, DateTimeOffset now) => Settled(card with { Signatures = [.. card.Signatures.Where(s => s.Id != id)] }, now);

    /// <summary>
    /// The card without its song, when the song sings words that aren't on the card any more. That holds for a card that was given too, because
    /// whoever takes their words back takes them out of the song as well. Such a card remembers that it had a song.
    /// </summary>
    public static Card Settled(Card card, DateTimeOffset now) =>
        card.Song is { } song && !IsStillWritten(card, song) ? card with { Song = null, IsSongTaken = card.PhaseAt(now) != Phase.Signing } : card;

    /// <summary>Whether everything that a song sings is still on the card. What was written since then doesn't matter.</summary>
    private static bool IsStillWritten(Card card, Song song) => song.Sung.All(id => card.Find(id) is { } s && song.Asked.TryGetValue(id, out var rewritten) && s.Rewritten == rewritten);

    /// <summary>The signature with other words. Words that only follow the ones before leave a song as it is.</summary>
    public static Signature Write(Signature signature, string words)
    {
        var (before, after) = (LyricRules.Plain(signature.Words), LyricRules.Plain(words));
        var isKept = before.Length == 0 || $" {after} ".Contains($" {before} ", StringComparison.Ordinal);
        return signature with { Words = words, Rewritten = signature.Rewritten + (isKept ? 0 : 1) };
    }

    /// <summary>The signature with the lines of the pen that the others may see now.</summary>
    /// <param name="read">What the lines say that were just looked at, or null when nobody looked.</param>
    public static Signature Draw(Signature signature, Drawing.Checked ink, string? read) => signature with
    {
        Ink = ink.Ink,

        // What was taken back must not be sung, so until somebody has looked again, nothing is known about the rest
        Read = read != null && ink.IsWhole ? read : ink.IsBack ? "" : signature.Read,
        Rewritten = signature.Rewritten + (ink.IsBack && signature.Read.Length > 0 ? 1 : 0),
    };

    /// <summary>The card without the thanks, when this person wrote them.</summary>
    public static Card WithoutThanksOf(Card card, string userId) => card.ThankedBy == userId ? card with { Thanks = "", ThankedBy = "" } : card;

    public static string? WhyNotChangeSignature(Card card, string id, DateTimeOffset now) => WhyNotChange(card, now) ?? (card.Find(id) == null ? "The signature was taken off." : null);

    public static string? WhyNotSticker(Signature signature, int kind) =>
        kind is < 0 or >= StickerKinds ? "There is no such sticker." : signature.Stickers.Count >= MostStickers ? $"That's {MostStickers} stickers, which is the most." : null;

    public static string? WhyNotPhoto(int length) => length == 0 ? "The photo is empty." : length > LargestPhoto ? "The photo is too large." : null;

    public static string? WhyNotSing(Card card, DateTimeOffset now) =>
        WhyNotNewSong(card, now) ?? (
            card.Front == null ? "The card has no front yet."
            : Sources(card).Count == 0 ? "Nobody has written anything to sing about yet."
            : card.Songs >= MostSongs ? $"You have made {MostSongs} songs, which is the most."
            : null);

    /// <summary>A given card gets no other song, unless the one it was given with had to be deleted.</summary>
    private static string? WhyNotNewSong(Card card, DateTimeOffset now) => card.IsSongTaken ? null : WhyNotChange(card, now);

    /// <summary>A song takes a minute or two, and much can happen to the card meanwhile.</summary>
    public static string? WhyNotTakeSong(Card card, Song song, DateTimeOffset now) =>
        WhyNotNewSong(card, now) ?? (IsStillWritten(card, song) ? null : "Somebody changed or took off words that are in the song. Make it again.");

    /// <summary>What a song can be made of: every signature with words on it.</summary>
    public static IReadOnlyList<Source> Sources(Card card) => [.. card.Signatures.Where(s => LyricRules.Plain(s.Text).Length > 0).Select(s => new Source(s.Id, s.Name, s.Text))];

    /// <summary>The signatures that came after the song was made.</summary>
    public static int NotSung(Card card) => card.Song == null ? 0 : Sources(card).Count(s => !card.Song.Asked.ContainsKey(s.Id));

    /// <param name="at">When it may be opened.</param>
    public static string? WhyNotGive(Card card, DateTimeOffset at, DateTimeOffset now) =>
        card.PhaseAt(now) != Phase.Signing ? "The card has been given already."
        : card.Signatures.All(s => s.IsBare) ? "Nobody has signed the card yet."
        : at < now - TimeSpan.FromMinutes(1) ? "That time has passed."
        : at > now + LatestGiving ? $"Choose a day within {LatestGiving.TotalDays:0} days."
        : null;

    public static string? WhyNotTakeBack(Card card) => card.OpenedAt != null ? "The card has been opened." : card.GiveAt == null ? "The card hasn't been given." : null;

    public static string? WhyNotOpen(Card card, DateTimeOffset now) => card.PhaseAt(now) switch
    {
        Phase.Signing => "The card can't be opened yet.",
        Phase.Opened => "The card is open already.",
        _ => null,
    };

    public static string? WhyNotThank(Card card, string thanks, DateTimeOffset now) =>
        card.PhaseAt(now) != Phase.Opened ? "Open the card first." : thanks.Length == 0 ? "Write something first." : null;

    /// <summary>When the card is deleted if nothing happens to it.</summary>
    /// <param name="changed">When somebody last changed it.</param>
    public static DateTimeOffset KeptUntil(Card card, DateTimeOffset changed) => card.GiveAt is { } given ? given + KeepGiven : changed + KeepUngiven;

    /// <summary>Makes what a browser sent about a signature safe to keep.</summary>
    public static IReadOnlyList<Sticker> Tidy(IEnumerable<Sticker> stickers) =>
        [.. stickers.Where(s => s.Kind is >= 0 and < StickerKinds).Take(MostStickers).Select(s => s with { X = Within(s.X, 0, Layout.PieceWidth), Y = Within(s.Y, 0, HighestPiece), Size = Within(s.Size, 40, 200), Turn = Within(s.Turn, -Math.PI, Math.PI) })];

    public static double Within(double value, double low, double high) => double.IsFinite(value) ? Math.Clamp(value, low, high) : low;

    /// <summary>
    /// Whether everybody may see something, from the scores (0 to 1) of a moderation model. Jokes among friends score high on plain violence, so only
    /// the other categories are strict.
    /// </summary>
    public static bool IsForAllAges(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < s.Category switch
    {
        "violence" => 0.8,
        "violence/graphic" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.5,
        _ => 0.35,
    });

    /// <summary>Addresses, long numbers and links don't belong on a card that others get a link to.</summary>
    public static bool IsPrivate(string text) => Contact().IsMatch(Years().Replace(text, " "));

    [GeneratedRegex(@"\S+@\S+\.\S+|https?://|www\.|(?:\d[\s\-]?){7,}", RegexOptions.IgnoreCase)]
    private static partial Regex Contact();

    [GeneratedRegex(@"\b(?:19|20)\d\d\s?[-–]\s?(?:19|20)\d\d\b")]
    private static partial Regex Years();
}
