/// <summary>Where a conversation goes. There are five lanes and no others.</summary>
public enum Lane
{
    /// <summary>Answer today.</summary>
    Today,

    /// <summary>Answer this week.</summary>
    Week,

    /// <summary>Waiting on them: the person wrote last, or the other side said that it will come back.</summary>
    Waiting,

    /// <summary>For information: worth reading, nothing to answer.</summary>
    Info,

    /// <summary>No reply needed.</summary>
    None,
}

/// <summary>Where a conversation was put, and who put it there.</summary>
/// <param name="By">"code" when the facts decided alone or no choice of a model could be read, "ai" when the model chose among the lanes that the facts allow, "moved" when the model chose a lane that the facts rule out and code took the nearest allowed one,
/// "you" when the person moved it.</param>
/// <param name="Rule">The rule that decided or overruled, as a sentence for the person. Null when the model's choice stood.</param>
public sealed record Placed(Lane Lane, string By, string? Rule);

/// <summary>The rules of sorting. Change the numbers and the rules here: the tests in SortingTests say what each one promises.
/// A model only ever picks among the lanes that <see cref="Allowed"/> returns, and it is asked only when <see cref="Decided"/> returns nothing.</summary>
public static class Sorting
{
    /// <summary>A question to the person that has waited more than this many days must be answered: it is never "waiting on them", "for information" or "no reply needed", whatever a model makes of it.
    /// That holds for cold sales mail too, which then stands in "this week" until the person moves it.</summary>
    public const int AskedDays = 2;

    /// <summary>A question to the person that has waited this many days or more is for today.</summary>
    public const int TodayDays = 5;

    /// <summary>A limit this many days away or nearer, or already past, makes a conversation that asks the person something one for today. Without a question it is one for today or this week.</summary>
    public const int DeadlineDays = 2;

    /// <summary>The lane that the facts decide by themselves, with the rule in words. Null when a model has to read the conversation.
    /// A newsletter and an automatic message are put away only when nobody waits: a person's question before an out-of-office reply is still a question.</summary>
    public static Placed? Decided(Facts facts)
    {
        // A flagged conversation is put where it is looked at, never where it is out of sight, and the person can lift the flag
        if (facts.Suspicion is { } suspicion)
        {
            return new Placed(Lane.Info, "code", $"{suspicion}. Don\u2019t reply before you have checked it.");
        }

        if (facts.Waiting == Waiting.OnThem)
        {
            return new Placed(Lane.Waiting, "code", facts.Days == 0 ? "You wrote last, less than a day ago." : $"You wrote last, {Days(facts.Days)} ago.");
        }

        if (facts.IsBulk)
        {
            return new Placed(Lane.None, "code", "This is a newsletter or list mail: its headers say that it was sent to many people, and you have not written in the conversation.");
        }

        if (facts.IsRobot)
        {
            return new Placed(Lane.Info, "code", facts.IsNoReply ? "An automatic message: a program sent it, from an address that nobody reads." : "An automatic message: a program sent it.");
        }

        return null;
    }

    /// <summary>The lanes that a model may choose for a conversation which waits on the person, the most pressing first.</summary>
    public static IReadOnlyList<Lane> Allowed(Facts facts, DateOnly today)
    {
        var isDue = facts.Deadline is { } limit && limit.DayNumber - today.DayNumber <= DeadlineDays;

        if (facts.IsAsked && (facts.Days >= TodayDays || isDue))
        {
            return [Lane.Today];
        }

        // More than two days is more than 48 hours: a question of two and a half days ago is one of these
        if (facts.IsAsked && facts.Hours > AskedDays * 24)
        {
            return [Lane.Today, Lane.Week];
        }

        if (facts.IsOnlyCopy && !facts.IsAsked)
        {
            return [Lane.Info, Lane.None];
        }

        if (isDue)
        {
            return [Lane.Today, Lane.Week];
        }

        // A fresh question may be one that needs no answer ("Sounds good?"), which only a reader can tell. The conversation is not waiting on the other side
        if (facts.IsAsked)
        {
            return [Lane.Today, Lane.Week, Lane.Info, Lane.None];
        }

        // Somebody wrote last and asked nothing. They may have said that they will come back, which only a reader can tell too
        return [Lane.Week, Lane.Today, Lane.Waiting, Lane.Info, Lane.None];
    }

    /// <summary>The lanes that a model may choose when the person asked for a draft: a draft is for a conversation that they mean to answer.</summary>
    public static IReadOnlyList<Lane> ForDraft { get; } = [Lane.Today, Lane.Week];

    /// <summary>What a conversation is to a reader after mail was added or the facts changed: "code" when the facts decide alone, so that no model reads it; "waiting" for a model when they no longer do; else what it was.</summary>
    public static string State(Facts facts, string was) => Decided(facts) != null ? "code" : was == "code" ? "waiting" : was;

    /// <summary>What a conversation keeps of the person's work when mail is added or the desk is sorted for another owner.</summary>
    /// <param name="IsSame">The card stays as it is, with the model's reply and the picks: the same messages for the same owner.</param>
    public sealed record Carried(bool IsSame, bool IsDone, bool IsMoved, bool IsLifted);

    /// <summary>The note is always kept. With the same messages, "done", a lane that the person chose and a lifted flag are kept too, and for the same owner the model's reply and the picks.
    /// A conversation that got a new message is read again and is not done: the new message may be the one that needs an answer, or the one that is flagged.</summary>
    public static Carried Carry(bool isSameMail, bool isOwnerChanged) => new(isSameMail && !isOwnerChanged, isSameMail, isSameMail, isSameMail);

    /// <summary>Puts a conversation in its lane.</summary>
    /// <param name="chosen">What the model chose, or null when it was not asked or its reply could not be read.</param>
    public static Placed Place(Facts facts, Lane? chosen, DateOnly today)
    {
        if (Decided(facts) is { } decided)
        {
            return decided;
        }

        var allowed = Allowed(facts, today);

        if (chosen is { } lane && allowed.Contains(lane))
        {
            return new Placed(lane, "ai", null);
        }

        // The nearest allowed lane to what the model chose; without a choice, the first
        var nearest = chosen is { } wanted ? allowed.MinBy(a => Math.Abs((int)a - (int)wanted)) : allowed[0];
        return new Placed(nearest, chosen == null ? "code" : "moved", Why(facts, today));
    }

    /// <summary>The fact that rules lanes out, as a sentence.</summary>
    public static string Why(Facts facts, DateOnly today)
    {
        if (facts.Deadline is { } limit && limit.DayNumber - today.DayNumber <= DeadlineDays && facts.Waiting == Waiting.OnYou && !(facts.IsOnlyCopy && !facts.IsAsked))
        {
            var left = limit.DayNumber - today.DayNumber;
            return left < 0 ? $"The mail names a deadline that passed {Days(-left)} ago." : left == 0 ? "The mail names a deadline that is today." : $"The mail names a deadline {Days(left)} from now.";
        }

        if (facts.IsAsked)
        {
            return facts.Days == 0 ? "The mail asks you something." : $"A question to you has waited {Days(facts.Days)}.";
        }

        if (facts.IsOnlyCopy)
        {
            return "You are only in copy, and the mail asks nothing of you.";
        }

        if (facts.IsUnaddressed)
        {
            return facts.Question != null ? "The mail asks something, and it is not addressed to you by name." : "The mail is not addressed to you by name.";
        }

        return facts.Days == 0 ? "The mail came less than a day ago and waits on you." : $"The mail has waited on you for {Days(facts.Days)}.";
    }

    private static string Days(int days) => days == 1 ? "1 day" : string.Create(CultureInfo.InvariantCulture, $"{days} days");
}
