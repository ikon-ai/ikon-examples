namespace Ikon.App.Demake;

/// <summary>
/// The VOX phoneme ROM ids. The browser chip holds the matching formant table;
/// the wire carries only [id, durationFrames] pairs. Ids are hardware — never
/// renumber, only append.
/// </summary>
public static class Phoneme
{
    public const byte Pause = 0;

    // Vowels.
    public const byte IY = 1;   // bEEt
    public const byte IH = 2;   // bIt
    public const byte EH = 3;   // bEt
    public const byte AE = 4;   // bAt
    public const byte AH = 5;   // bUt
    public const byte AA = 6;   // fAther
    public const byte AO = 7;   // bOUght
    public const byte UH = 8;   // bOOk
    public const byte UW = 9;   // bOOt
    public const byte ER = 10;  // bIRd

    // Nasals.
    public const byte M = 11;
    public const byte N = 12;
    public const byte NG = 13;

    // Liquids and glides.
    public const byte L = 14;
    public const byte R = 15;
    public const byte W = 16;
    public const byte Y = 17;

    // Voiced stops.
    public const byte B = 18;
    public const byte D = 19;
    public const byte G = 20;

    // Unvoiced stops.
    public const byte P = 21;
    public const byte T = 22;
    public const byte K = 23;

    // Fricatives.
    public const byte F = 24;
    public const byte V = 25;
    public const byte TH = 26;  // THin
    public const byte DH = 27;  // THis
    public const byte S = 28;
    public const byte Z = 29;
    public const byte SH = 30;
    public const byte ZH = 31;  // meaSure
    public const byte HH = 32;

    // Affricates.
    public const byte CH = 33;
    public const byte JH = 34;

    public const int Count = 35;

    /// <summary>Default duration in 60 Hz frames per phoneme id.</summary>
    public static readonly byte[] DefaultFrames =
    [
        4,                              // PAUSE
        9, 7, 8, 9, 7, 10, 10, 7, 9, 10, // vowels
        6, 6, 7,                        // nasals
        6, 6, 6, 5,                     // liquids/glides
        4, 4, 4,                        // voiced stops
        4, 4, 4,                        // unvoiced stops
        6, 6, 6, 6, 7, 7, 7, 7, 5,      // fricatives
        6, 6                            // affricates
    ];
}
