public enum PieceKind { Card, Shot, Title }

/// <param name="Start">Seconds from the start of the film.</param>
/// <param name="Shot">The number of the shot, or -1 for words on black.</param>
public sealed record Piece(PieceKind Kind, double Start, double Seconds, int Shot = -1, string Words = "");

/// <param name="At">Seconds from the start of the film.</param>
public sealed record Spoken(int Shot, double At, double Seconds);

/// <summary>When everything in a trailer happens. The voices decide it: a shot lasts as long as its line needs.</summary>
public sealed record Cut(IReadOnlyList<Piece> Pieces, IReadOnlyList<Spoken> Voices, double TitleAt, double Seconds)
{
    /// <summary>How long the video model films each shot.</summary>
    public const int ClipSeconds = 4;

    private const double CardSeconds = 1.7;
    private const double TitleSeconds = 5;
    private const double SilentSeconds = 2.2;
    private const double ShortestSpoken = 2.6;
    private const double Lead = 0.25;
    private const double Tail = 0.45;
    // The picture before the title goes black for a moment, so the title stands out
    private const double Breath = 0.6;

    public static Cut Of(Film film)
    {
        var pieces = new List<Piece>();
        var voices = new List<Spoken>();
        var at = 0.0;

        for (var i = 0; i < film.Shots.Count; i++)
        {
            var shot = film.Shots[i];

            if (shot.Scene.Card.Length > 0)
            {
                Add(PieceKind.Card, CardSeconds, words: shot.Scene.Card);
            }

            if (shot.VoiceSeconds > 0)
            {
                voices.Add(new Spoken(i, at + Lead, shot.VoiceSeconds));
                Add(PieceKind.Shot, Math.Max(ShortestSpoken, Lead + shot.VoiceSeconds + Tail), i);
            }
            else
            {
                Add(PieceKind.Shot, SilentSeconds, i);
            }
        }

        Add(PieceKind.Card, Breath);
        var title = at;
        Add(PieceKind.Title, TitleSeconds, words: film.Script.Title);
        return new Cut(pieces, voices, title, at);

        void Add(PieceKind kind, double seconds, int shot = -1, string words = "")
        {
            pieces.Add(new Piece(kind, at, seconds, shot, words));
            at += seconds;
        }
    }
}
