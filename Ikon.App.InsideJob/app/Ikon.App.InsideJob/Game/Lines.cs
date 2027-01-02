/// <summary>What guards say without an AI.</summary>
public static class Lines
{
    public static readonly string[] Wonder = ["Hm?", "What was that?", "Hello?", "Is somebody there?", "Did that plant move?"];
    public static readonly string[] Nothing = ["Just the pipes.", "Must have been the wind.", "I need more sleep.", "Nobody. As always."];
    public static readonly string[] Yawn = ["Haaaah", "Uaaah", "So tired"];
    public static readonly string[] Alone = ["La la la", "Is it Tuesday?", "I smell toast.", "My feet hurt.", "Quiet night."];
    public static readonly string[] Dark = ["Who turned that off?", "Not the fuse again.", "Lights, please!"];
    public static readonly string[] Hey = ["Hey! No running!", "Come back here!", "Stop, please!"];
    public static readonly string[] Lost = ["Now where did they go?", "I'm too old for this.", "Gone. Like my hair."];
    public static readonly string[] Knees = ["Not the stairs. My knees.", "You win this floor!"];
    public static readonly string[] First = ["Good evening. And who are you?", "Stop there, please. Who are you?", "Oh! What are you doing here?"];

    /// <summary>A room's name in the middle of a sentence. The Royal Suite keeps its capitals, the kitchen doesn't get any.</summary>
    public static string The(string name, bool isFirst = false) =>
        name.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? (isFirst ? "The " : "the ") + name[4..] : (isFirst ? "The " : "the ") + name;
}
