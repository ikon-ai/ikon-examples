namespace Ikon.App.Demake;

/// <summary>How much one person and one room may cost in a day, and how long what they left is kept.</summary>
internal static class Limits
{
    /// <summary>Answers a game may get from a language model for one person in a day. A long evening of THE LAST BEACON asks about a hundred.</summary>
    public const int AsksAPersonADay = 200;

    /// <summary>The same for a room, so that a row of new guests in one room cannot ask without end.</summary>
    public const int AsksARoomADay = 400;

    /// <summary>Names one person can have checked in a day.</summary>
    public const int NamesAPersonADay = 20;

    /// <summary>A room's scores, and a save nobody has written, are deleted after this many days without use.</summary>
    public const int KeepDays = 90;

    /// <summary>Whether a game gets an answer, given the counts with this question already in them.</summary>
    public static bool MayAsk(int byPersonToday, int inRoomToday) => byPersonToday <= AsksAPersonADay && inRoomToday <= AsksARoomADay;
}
