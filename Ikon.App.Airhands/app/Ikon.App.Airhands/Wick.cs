/// <summary>The ready lines of Wick, the pilot flame of the furnace. It is small, curious and a little vain about its glass.</summary>
public static class Wick
{
    public static readonly string[] Fresh = ["A fresh gather. Go on, poke it.", "New glass! Still warm.", "Round again. Not for long, I hope."];
    public static readonly string[] Kept = ["On the shelf it goes.", "I will keep an eye on it.", "Careful. It is still warm."];
    public static readonly string[] Go = ["Sixty seconds. Hands up!", "The clock is on. Shape!"];
    public static readonly string[] TimeUp = ["Hands off! Let me look.", "Time! Now, what have we here?"];
    public static readonly string[] NoGuess = ["I am lost for words. It happens.", "No idea. Truly none."];
    public static readonly string[] Busy = ["One thing at a time. I am small."];

    public static string One(string[] lines) => lines[Random.Shared.Next(lines.Length)];
}
