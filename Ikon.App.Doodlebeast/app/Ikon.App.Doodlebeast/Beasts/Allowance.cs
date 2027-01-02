/// <summary>What costs money and has a limit for each day.</summary>
public enum Costly { Beasts, Talks, Names, Presses }

/// <summary>What one person has used today. Looking at a drawing, checking it, listening and answering cost money, so there is a limit for each day.</summary>
/// <param name="Presses">How often the microphone was pressed, heard or not.</param>
public sealed record Allowance(DateOnly Day, int Beasts = 0, int Talks = 0, int Names = 0, int Presses = 0)
{
    public const int MostBeasts = 12;
    public const int MostTalks = 40;
    public const int MostNames = 20;

    /// <summary>Three presses for every talk. A press costs money even when no words were heard in it, so presses have a limit of their own.</summary>
    public const int MostPresses = 120;

    public Allowance On(DateOnly today) => Day == today ? this : new Allowance(today);

    public static int Most(Costly what) => what switch { Costly.Beasts => MostBeasts, Costly.Talks => MostTalks, Costly.Names => MostNames, _ => MostPresses };

    /// <summary>What a person is told when the day's limit of one kind is used up. It names the kind.</summary>
    public static string UsedUp(Costly what) => what switch
    {
        Costly.Beasts => $"You have made {MostBeasts} creatures today. Come back tomorrow for more.",
        Costly.Talks => "Your creatures have talked enough for today. They will answer again tomorrow.",
        Costly.Names => "That is enough new names for today. Try again tomorrow.",
        _ => "Your creatures have listened enough for today. Type to them, or come back tomorrow.",
    };

    public int Of(Costly what) => what switch { Costly.Beasts => Beasts, Costly.Talks => Talks, Costly.Names => Names, _ => Presses };

    /// <summary>The same day with a count that the database gave. A count never goes down within a day, so an older answer that arrives late changes nothing.</summary>
    public Allowance With(Costly what, int used) => what switch
    {
        Costly.Beasts => this with { Beasts = Math.Max(Beasts, used) },
        Costly.Talks => this with { Talks = Math.Max(Talks, used) },
        Costly.Names => this with { Names = Math.Max(Names, used) },
        _ => this with { Presses = Math.Max(Presses, used) },
    };

    public string? WhyNot(Costly what) => Of(what) >= Most(what) ? UsedUp(what) : null;

    public string? WhyNotMake() => WhyNot(Costly.Beasts);

    public string? WhyNotTalk() => WhyNot(Costly.Talks);

    public string? WhyNotListen() => WhyNot(Costly.Presses);

    /// <summary>A press of the microphone is listened to and then answered, so it needs one of each.</summary>
    public string? WhyNotPress() => WhyNotTalk() ?? WhyNotListen();

    /// <summary>Whether a page has a microphone. It goes when the day is used up, but never from under a finger that holds it, and not while the words of the last press are on their way.</summary>
    public bool HasMicrophone(bool isHeld, bool isOwed) => isHeld || isOwed || WhyNotPress() == null;

    public string? WhyNotName() => WhyNot(Costly.Names);
}
