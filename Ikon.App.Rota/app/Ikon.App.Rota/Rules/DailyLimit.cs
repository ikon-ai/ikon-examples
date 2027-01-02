/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A model turns one wish into a rule.</summary>
    Wish,

    /// <summary>One press of the microphone, counted when it is pressed.</summary>
    Talk,

    /// <summary>A safety model reads names or the words of a wish before anybody else sees them.</summary>
    Check,
}

/// <summary>How much of it one person gets in a day, and how much everybody together. Solving, checking a drag and "why me?" are the app's own code and cost no money; solving has a limit of its own (<see cref="Busy"/>).</summary>
public static class DailyLimit
{
    /// <summary>The row of the day's counts that is nobody's: what everybody used together.</summary>
    public const string Everybody = "*";

    public static int Most(Costly what) => what switch
    {
        Costly.Wish => 40,
        Costly.Talk => 30,
        _ => 80,
    };

    /// <summary>The most in a day for everybody together, so that many new visitors can't spend without an end. About 2.5 credits a day at the measured prices.</summary>
    public static int MostForAll(Costly what) => what switch
    {
        Costly.Wish => 4000,
        Costly.Talk => 1500,
        _ => 6000,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It says that something failed, not that the day's limit is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Wish => "Wishes can't be read right now. Try again in a moment.",
        Costly.Talk => "The microphone can't be used right now. Type the wish, or try again in a moment.",
        _ => "Names and words can't be checked right now. Try again in a moment.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <param name="usedByAll">How many everybody has used today, this one included. Null when the person's own day was used up, so this one was not counted for everybody.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used, int? usedByAll) => used > Most(what)
        ? what switch
        {
            Costly.Wish => string.Create(CultureInfo.InvariantCulture, $"The AI has read {Most(what)} wishes for you today, which is the most for one day. The plan still works."),
            Costly.Talk => "You have used all your microphone presses for today. You can still type a wish.",
            _ => "You have used all of today's checks of names and words.",
        }
        : usedByAll is { } all && all <= MostForAll(what) ? null
        : what switch
        {
            Costly.Wish => "The AI has read all the wishes it reads in a day, for everybody. It reads again tomorrow. The plan still works.",
            Costly.Talk => "The microphone has heard all it hears in a day, for everybody. You can still type a wish.",
            _ => "All the names and words that can be checked in a day are checked, for everybody. Try again tomorrow.",
        };
}

/// <summary>How much solving one instance does. Solving costs no money, but it takes a processor, and on the example every visitor shares one.</summary>
public static class Busy
{
    /// <summary>Solves one person may start in a minute.</summary>
    public const int SolvesAMinute = 10;

    /// <summary>The most people in a plan on the example. A saved team holds <see cref="Team.MostPeople"/>.</summary>
    public const int MostPeopleOnExample = 30;

    /// <summary>Milliseconds for trying fixes on the example, where the processor is shared.</summary>
    public const double TrialsOnExample = 1500;
}
