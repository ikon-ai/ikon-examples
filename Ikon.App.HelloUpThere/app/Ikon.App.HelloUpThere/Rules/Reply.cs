/// <summary>How somebody takes what the sky said. The model fills this in, and Settle decides what it does to the world.</summary>
[Description("How the person takes it")]
public sealed class Reply
{
    [Description("The language of the voice, in English, such as English or Finnish")]
    public string Language { get; set; } = "";

    [Description("The sort of misunderstanding or understanding that fits this person")]
    public Take Takes { get; set; }

    [Description("What they do about it now, from the list. Choose something others can see. Nothing only when they refuse or nothing fits")]
    public Deed Does { get; set; }

    [Description("The name of the person it is done to, from the world. Empty when it is done to nobody")]
    public string Whom { get; set; } = "";

    [Description("What they call back, in that same language, at most 20 words")]
    public string Says { get; set; } = "";

    [Description("What they will remember of this, in English, first person, past tense, at most 13 words")]
    public string Remembers { get; set; } = "";

    [Description("What they now think of this voice, in English, starting with a verb such as Thinks, Is sure or Wonders, at most 9 words. No name")]
    public string Opinion { get; set; } = "";

    [Description("What this did to how they feel about the voice")]
    public Turn Feels { get; set; }

    /// <summary>Changes the world by the reply. The model only chooses, and this code decides how much each choice changes.</summary>
    public static void Settle(World world, Person person, string god, string words, Reply reply)
    {
        if (world.Prayer?.Who == person.Id)
        {
            Prayers.Close(world);
        }

        Life.Trust(person, god, reply.Feels switch { Turn.Closer => 9, Turn.Cooler => -9, _ => 2 });
        person.Lonely = Math.Max(0, person.Lonely - 0.4f);

        if (Clip(reply.Opinion, 70) is { Length: > 0 } opinion)
        {
            person.Thinks[god] = opinion;
        }

        if (Clip(reply.Remembers, 110) is { Length: > 0 } remembers)
        {
            Life.Remember(world, person, new Memory(world.Day, remembers, god, 4));
        }

        if (reply.Language.Trim() is { Length: > 2 and < 24 } language && words.Contains(' '))
        {
            world.Language = language;
        }

        if (!Vows.Make(world, person, reply.Does, Cast.Find(reply.Whom), reply.Takes, god, Clip(words, 60)) && person.HeldBy.Length == 0)
        {
            person.Until = world.Time + 3;
        }
    }

    private static string Clip(string text, int longest)
    {
        text = text.Trim().TrimEnd('.');
        return text.Length <= longest ? text : text[..longest].TrimEnd();
    }
}
