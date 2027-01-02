/// <summary>Who says a line.</summary>
public enum Speaker
{
    Person,
    Figure,
}

public sealed record Line(Speaker By, string Words);

/// <summary>One clay figure with a character of its own.</summary>
/// <param name="Asked">What the person asked for.</param>
/// <param name="Nature">Who the figure is, for the AI that plays it.</param>
/// <param name="VoiceHow">How the voice sounds, as directions to an actor.</param>
/// <param name="Parts">The lumps, in the form that <see cref="Clay.Read"/> reads.</param>
/// <param name="Picture">A small picture for the shelf, as a data address. Empty until the browser has drawn it.</param>
/// <param name="IsPictureOld">The clay has changed since the picture was drawn.</param>
public sealed record Figure(string Id, string Name, string Asked, string Nature, Voice Voice, string VoiceHow, string Greeting, string Paper, string Face, IReadOnlyList<string> Parts, string Picture, IReadOnlyList<Line> Talk, bool IsPictureOld = false)
{
    /// <summary>The most lines of the talk that are kept.</summary>
    public const int Remembered = 20;

    /// <summary>The unworked clay everything starts from.</summary>
    public static Figure Raw { get; } = new("", "", "", "", Voice.Puck, "", "", "#d9c2a3", "eyes=2 y=.56 gap=.24 size=.17 iris=#4a3524 mouth=.34 width=.22",
    [
        "base body ball #c06a45 at=0,.3,0 size=1.05,.66,.95 soft=.2",
        "top body ball #c06a45 at=.02,.58,.02 size=.76,.6,.72 soft=.2",
        "dent body ball #c06a45 at=-.3,.78,.1 size=.24,.2,.24 soft=.14",
    ], "", []);

    public Figure Heard(Speaker by, string words) => this with { Talk = [.. Talk.Append(new Line(by, words)).TakeLast(Remembered)] };
}

/// <summary>The voices of the speech model, with what each sounds like for the AI that casts them.</summary>
[Description("Men: Puck lively, Charon deep, Fenrir excitable, Orus firm, Enceladus breathy, Algenib gravelly, Algieba smooth, Umbriel easy-going, Achird friendly, Sadachbia bright, Sadaltager wise. Women: Kore firm, Zephyr bright, Leda youthful, Aoede breezy, Callirrhoe easy-going, Despina smooth, Laomedeia upbeat, Achernar soft, Gacrux mature, Pulcherrima forward, Vindemiatrix gentle, Sulafat warm")]
public enum Voice
{
    Puck,
    Charon,
    Fenrir,
    Orus,
    Enceladus,
    Algenib,
    Algieba,
    Umbriel,
    Achird,
    Sadachbia,
    Sadaltager,
    Kore,
    Zephyr,
    Leda,
    Aoede,
    Callirrhoe,
    Despina,
    Laomedeia,
    Achernar,
    Gacrux,
    Pulcherrima,
    Vindemiatrix,
    Sulafat,
}

/// <summary>How a figure feels. The names are those of FEELINGS in acting.ts.</summary>
public enum Mood
{
    Calm,
    Happy,
    Sad,
    Angry,
    Surprised,
    Sly,
    Shy,
    Sleepy,
    Proud,
}

/// <summary>What a figure does with its body. The names are those of LENGTH in acting.ts.</summary>
public enum Gesture
{
    None,
    Wave,
    Shrug,
    Nod,
    Shake,
    Jump,
    Dance,
    Think,
    Bow,
    Laugh,
    Cheer,
    Point,
}
