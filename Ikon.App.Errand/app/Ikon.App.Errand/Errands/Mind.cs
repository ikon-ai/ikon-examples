using System.Collections.Immutable;

/// <summary>What the models are asked. <see cref="Models"/> asks them, and in the tests a made-up mind answers.</summary>
public interface IMind
{
    Task<Understood> UnderstandAsync(string wish, string question, string answer, CancellationToken stop);

    /// <summary>Which of the pages that a search found are worth a visit, the best first.</summary>
    Task<IReadOnlyList<int>> ChooseAsync(Errand errand, Job search, IReadOnlyList<Hit> hits, CancellationToken stop);

    /// <summary>What a page says about the errand. Nothing in it has been checked.</summary>
    Task<Notes> ReadAsync(Errand errand, Job job, PageText page, CancellationToken stop);

    /// <summary>Whether quotes mean what was read from them, one for each.</summary>
    Task<IReadOnlyList<Meaning>> CheckAsync(IReadOnlyList<Claim> claims, CancellationToken stop);

    Task<Change> ChangeAsync(Errand errand, string said, CancellationToken stop);

    /// <param name="wrong">What was wrong with the words before, when this is the second try.</param>
    Task<Words> WriteAsync(Errand errand, IReadOnlyList<Option> picks, IReadOnlyList<string> wrong, CancellationToken stop);

    /// <summary>What in each sentence doesn't follow from what is known about the choices, or nothing.</summary>
    Task<IReadOnlyList<string>> HoldAsync(Errand errand, IReadOnlyList<Option> picks, IReadOnlyList<string> sentences, CancellationToken stop);

    /// <summary>Whether words are fit to be shown to everybody, however many they are. It throws when they can't be checked, and then they aren't shown.</summary>
    Task<bool> IsFitAsync(string words, CancellationToken stop);
}

public interface IWeb
{
    Task<IReadOnlyList<Hit>> SearchAsync(string words, string country, string language, CancellationToken stop);

    /// <exception cref="ClosedException">The page can't be opened or has no words.</exception>
    Task<PageText> OpenAsync(string url, CancellationToken stop);
}

/// <summary>Keeps an errand and the texts of its pages.</summary>
public interface IKeep
{
    Task WritePageAsync(string errand, int page, PageText text);

    Task<PageText?> ReadPageAsync(string errand, int page);
}

/// <summary>A page can't be read.</summary>
/// <param name="reason">A few words for the person.</param>
public sealed class ClosedException(string reason, Exception? cause = null) : Exception(reason, cause);

public sealed record Hit(string Url, string Title, string Snippet);

/// <summary>What the sentence means. One of the three is set.</summary>
public sealed record Understood(Brief? Brief, string Question = "", string Refusal = "");

/// <summary>What a model read on a page.</summary>
/// <param name="Useless">Why the page is of no use, or empty.</param>
public sealed record Notes(IReadOnlyList<Found> Found, string Useless = "", bool GivesOrders = false);

/// <param name="Link">The number of the link to its own page, or -1.</param>
/// <param name="Against">Why it is not what was asked for, or empty.</param>
public sealed record Found(string Name, string What, int Link, string Against, IReadOnlyList<Fact> Facts);

public sealed record Claim(string Option, string Known, string Condition, string Value, string Page, string Before, string Quote, string After);

public enum Meaning
{
    Same,
    Unsure,
    Other,
}

/// <summary>What the person changes on the way.</summary>
/// <param name="Conditions">All that count from now on. Those that stay keep their ids.</param>
/// <param name="Drop">Options that they don't want, with a few words why.</param>
/// <param name="SkipJobs">Jobs of runners that aren't needed any more.</param>
/// <param name="LookCloser">Options that somebody should go back to.</param>
public sealed record Change(string Refusal, ImmutableList<Condition> Conditions, ImmutableList<string> Avoid, IReadOnlyDictionary<int, string> Drop, IReadOnlyList<int> TakeBack, IReadOnlyList<int> SkipJobs, IReadOnlyList<int> LookCloser, IReadOnlyList<string> Searches);

/// <param name="Whys">One sentence for each option, by its id.</param>
public sealed record Words(string Summary, IReadOnlyDictionary<int, string> Whys, string Message);
