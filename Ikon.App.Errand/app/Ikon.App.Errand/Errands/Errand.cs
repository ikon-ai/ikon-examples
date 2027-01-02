using System.Collections.Immutable;

/// <summary>Where an errand is on its way from a sentence to three choices.</summary>
public enum Stage
{
    Briefing,
    Asking,
    Refused,
    Running,
    Paused,
    Wrapping,
    Done,
}

/// <summary>One errand as it is now. It never changes in place: every step makes a new one, which the screens draw and a file keeps.</summary>
/// <param name="Owner">A hash of the person who sent it.</param>
/// <param name="Wish">What they asked for, in their words.</param>
public sealed record Errand(string Id, string Owner, string Wish, DateTimeOffset SentAt)
{
    public Stage Stage { get; init; } = Stage.Briefing;

    /// <summary>The one question that may be asked before setting out.</summary>
    public string Question { get; init; } = "";
    public string Answer { get; init; } = "";

    /// <summary>Why nobody sets out.</summary>
    public string Refusal { get; init; } = "";

    public Brief? Brief { get; init; }
    public ImmutableList<Job> Jobs { get; init; } = [];
    public ImmutableList<Page> Pages { get; init; } = [];
    public ImmutableList<Option> Options { get; init; } = [];
    public ImmutableList<Step> Steps { get; init; } = [];
    public Handover? Handover { get; init; }

    /// <summary>How often the person changed the course. What was read before a change is looked at again.</summary>
    public int Turn { get; init; }

    /// <summary>Milliseconds that the runners have been out, without pauses.</summary>
    public int Spent { get; init; }

    /// <summary>When the runners must be back, on the clock of <see cref="Spent"/>. A change of course gives them more time.</summary>
    public int Until { get; init; } = Limits.RunFor;

    /// <summary>What the same errand brought last time.</summary>
    public Earlier? Earlier { get; init; }

    /// <summary>Names the replay that a link opens. Empty while it isn't shared.</summary>
    public string ShareId { get; init; } = "";

    public Page? PageOf(int id) => Pages.Find(p => p.Id == id);

    public Errand With(Option option) => this with { Options = Options.Any(o => o.Id == option.Id) ? [.. Options.Select(o => o.Id == option.Id ? option : o)] : Options.Add(option) };

    public Errand With(Page page) => this with { Pages = Pages.Any(p => p.Id == page.Id) ? [.. Pages.Select(p => p.Id == page.Id ? page : p)] : Pages.Add(page) };

    public Errand With(Job job) => this with { Jobs = Jobs.Any(j => j.Id == job.Id) ? [.. Jobs.Select(j => j.Id == job.Id ? job : j)] : Jobs.Add(job) };

    public Errand Log(StepKind kind, int runner = -1, int page = -1, string text = "") => this with { Steps = Steps.Add(new Step(Spent, kind, runner, page, text)) };
}

/// <summary>What an errand is about, as understood from the sentence.</summary>
/// <param name="Title">A few words in the person's language.</param>
/// <param name="Language">Two letters: the language that the person wrote in.</param>
/// <param name="Noun">What is looked for, in one or two words.</param>
/// <param name="Wants">How many choices are wanted: 3, or 1 when the errand has one answer.</param>
/// <param name="Country">Two letters: where to search.</param>
/// <param name="SearchLanguage">Two letters: the language of the pages that know most.</param>
public sealed record Brief(string Title, string Language, string Noun, int Wants, string Country, string SearchLanguage)
{
    public ImmutableList<Condition> Conditions { get; init; } = [];
    public ImmutableList<Trail> Trails { get; init; } = [];

    /// <summary>What the person doesn't want to see, in their words.</summary>
    public ImmutableList<string> Avoid { get; init; } = [];
}

/// <summary>One part of an errand, which one runner takes.</summary>
public sealed record Trail(string Task, ImmutableList<string> Searches);

public enum ConditionKind
{
    /// <summary>Something is so or isn't: dogs are allowed.</summary>
    Is,
    AtMost,
    AtLeast,

    /// <summary>Not further from a place than <see cref="Condition.Number"/> minutes or kilometres.</summary>
    Near,
}

/// <summary>Something the answer has to be. A fact that bears on it decides whether it is met (<see cref="Judge"/>).</summary>
/// <param name="Label">A few words in the person's language.</param>
/// <param name="IsMust">False for what would only be nice.</param>
/// <param name="Ask">What to look for on a page, in plain English.</param>
/// <param name="Words">Words to search with, in the language of the pages.</param>
public sealed record Condition(string Id, string Label, ConditionKind Kind, bool IsMust, string Ask, string Words)
{
    public double Number { get; init; }

    /// <summary>EUR, USD, people, m2, or min and km for <see cref="ConditionKind.Near"/>.</summary>
    public string Unit { get; init; } = "";

    /// <summary>How many of each the errand needs, such as 2 nights, so that a price per night can be compared with a price for all.</summary>
    public ImmutableList<Times> Times { get; init; } = [];

    public Spot? From { get; init; }
}

public sealed record Times(string Per, double Factor);

public sealed record Spot(string Name, double Lat, double Lon);

public enum JobKind
{
    Search,
    Read,

    /// <summary>Look through a page again that was read before, for something new. Nothing is fetched.</summary>
    LookAgain,
}

public enum JobState
{
    Todo,
    Doing,
    Done,
}

/// <summary>One thing a runner goes and does.</summary>
/// <param name="What">The words to search with, the address, or the number of the page.</param>
/// <param name="For">The option that it is about, or empty.</param>
public sealed record Job(int Id, JobKind Kind, int Runner, string What, string For = "")
{
    public JobState State { get; init; }
    public string Title { get; init; } = "";

    /// <summary>What the person or the plan wants to know there, beside the conditions.</summary>
    public string Focus { get; init; } = "";
}

public enum PageState
{
    /// <summary>A runner is there now.</summary>
    Visiting,
    Read,

    /// <summary>It could not be opened.</summary>
    Closed,

    /// <summary>It was read and is of no use.</summary>
    Thrown,
}

/// <summary>A page that a runner went to. Its text is kept beside the errand, for quotes and for looking again.</summary>
public sealed record Page(int Id, string Url, string Title, int Runner, DateTimeOffset ReadAt)
{
    public PageState State { get; init; }

    /// <summary>Why it was thrown away or couldn't be opened.</summary>
    public string Reason { get; init; } = "";

    /// <summary>The address that the runner set out for, when it led on to <see cref="Url"/>. Empty when they are the same.</summary>
    public string Asked { get; init; } = "";

    /// <summary>Its name or its words aren't fit to show, or it gave orders to assistants. Nobody is told its name or sent there.</summary>
    public bool IsBarred { get; init; }

    public string Host => Address.HostOf(Url);

    /// <summary>Whether an address is this page, by the address it was asked for or the one it led to.</summary>
    public bool Is(string url) => Address.IsSame(Url, url) || (Asked.Length > 0 && Address.IsSame(Asked, url));
}

public enum Answer
{
    Unclear,
    Yes,
    No,
}

public enum Trust
{
    /// <summary>The words are on the page. Whether they mean this has not been checked yet.</summary>
    Quoted,

    /// <summary>The words are on the page, and a second look says that they mean this.</summary>
    Checked,

    /// <summary>The words are on the page, but they may mean something else.</summary>
    Guess,
}

/// <summary>Something a page says about an option, with the words it says it in.</summary>
/// <param name="About">A condition's id, or one of <see cref="Topic"/>.</param>
/// <param name="Quote">Copied from the page's text by code, never by a model.</param>
public sealed record Fact(int Id, string About, string Label, string Value, string Quote, int Page)
{
    /// <summary>What stands before and after the quote on the page.</summary>
    public string Before { get; init; } = "";
    public string After { get; init; } = "";

    public double? Number { get; init; }
    public string Unit { get; init; } = "";

    /// <summary>What the number is for: a night, a person. Empty for all of it.</summary>
    public string Per { get; init; } = "";

    /// <summary>The number is the lowest there is: "from 95 €".</summary>
    public bool IsFrom { get; init; }
    public Answer Answer { get; init; }
    public Spot? Place { get; init; }
    public Trust Trust { get; init; }
}

/// <summary>What a fact can be about beside the conditions.</summary>
public static class Topic
{
    public const string Phone = "phone";
    public const string Hours = "hours";
    public const string Email = "email";
    public const string Address = "address";
    public const string Price = "price";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All = [Phone, Hours, Email, Address, Price, Other];
}

/// <summary>One of the things that could be the answer.</summary>
/// <param name="What">What kind of thing it is: hotel, cottage.</param>
/// <param name="Link">The page that is about it, checked by <see cref="Address"/>.</param>
public sealed record Option(int Id, string Name, string What, string Link)
{
    public ImmutableList<Fact> Facts { get; init; } = [];

    /// <summary>Why the person doesn't want it. Empty when it is still in.</summary>
    public string Dropped { get; init; } = "";

    /// <summary>One sentence about why it is a good choice.</summary>
    public string Why { get; init; } = "";
}

/// <summary>What is ready for the person to do. The app does none of it.</summary>
/// <param name="Message">A draft to copy, or empty.</param>
public sealed record Handover(string Summary, string Message);

/// <summary>What an errand had brought when it was sent the last time.</summary>
public sealed record Earlier(DateTimeOffset SentAt, ImmutableList<Option> Picks);

public enum StepKind
{
    SetOut,
    Search,
    Found,
    Go,
    Note,
    Toss,
    Closed,
    Again,
    Steer,
    Pause,
    Resume,
    Home,
    Done,
}

/// <summary>One thing that happened on the way. The map draws these, live and as a replay.</summary>
/// <param name="At">Milliseconds since the runners set out, without pauses.</param>
/// <param name="Text">A few words, in the person's language where a model wrote them.</param>
public sealed record Step(int At, StepKind Kind, int Runner, int Page, string Text);

/// <summary>What an errand may use. Change these to make errands longer, deeper or cheaper.</summary>
public static class Limits
{
    public const int RunFor = 100_000;
    public const int MoreAfterChange = 45_000;
    public const int Runners = 4;
    public const int Pages = 18;
    public const int Searches = 9;
    public const int PagesPerSearch = 3;
    public const int OptionsPerPage = 5;
    public const int FactsPerOption = 8;
    public const int LongestWish = 400;

    public const int ErrandsPerDay = 6;
    public const int ChangesPerDay = 40;

    // Everything somebody says or types is checked before it counts as an errand or a change, so that has a limit of its own
    public const int SaysPerDay = 120;
    public const int MostKept = 30;
    public const int ReachFor = 6_000;
    public const int DaysKept = 90;
}
