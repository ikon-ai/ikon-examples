/// <summary>Where the day's counts, the kept transcripts, the last languages and the marks of deletions are. It decides nothing: the rules are in <see cref="Keeper"/>.</summary>
public interface IStore
{
    /// <summary>Adds to a count of a person's day unless that takes it over <paramref name="most"/>, in one step with reading the count.</summary>
    /// <returns>False when it did not fit. Nothing is counted then.</returns>
    Task<bool> TakeAsync(string userId, DateOnly day, Costly what, int amount, int most);

    Task<Choice?> ChoiceAsync(string userId);

    Task ChooseAsync(string userId, Choice choice, DateTimeOffset at);

    /// <summary>Writes a transcript, its lines and who holds it, all or nothing. A transcript with the same id is replaced.</summary>
    Task WriteAsync(Kept kept, IReadOnlyCollection<string> holders, DateTimeOffset expires);

    /// <summary>The newest 100 of the transcripts a person holds that have not expired, newest first.</summary>
    Task<IReadOnlyList<KeptTitle>> TitlesAsync(string userId, DateTimeOffset now);

    /// <summary>A transcript, for somebody who holds it, with the lines that holder may read. Reading it keeps it until <paramref name="expires"/>.</summary>
    /// <returns>Null when there is none, it has expired or the person does not hold it.</returns>
    Task<Kept?> ReadAsync(string userId, string id, DateTimeOffset now, DateTimeOffset expires);

    /// <summary>One person gives up a transcript, and the lines only they could read are deleted. The rest is deleted when nobody holds it any more, and stays for the other holder until then.</summary>
    Task LetGoAsync(string userId, string id);

    /// <summary>Takes one person out of one transcript: their hold on it, every line said into their phone and every line only they could read. It is deleted when nobody holds it after that.</summary>
    Task TakeOutAsync(string id, string userId);

    /// <summary>Deletes one transcript for everybody.</summary>
    Task DropAsync(string id);

    /// <summary>
    /// Deletes everything of one person but the day's counts: their languages, their hold on every transcript, every line said into their
    /// phone, also in the copy another person holds, and every line only they could read. A transcript that nobody holds after that is deleted.
    /// </summary>
    Task ClearAsync(string userId);

    /// <summary>Remembers when a person deleted their data, where every conversation reads it.</summary>
    Task MarkForgottenAsync(string userId, DateTimeOffset at);

    /// <returns>When the person last deleted their data, or null.</returns>
    Task<DateTimeOffset?> ForgottenAtAsync(string userId);

    /// <summary>Deletes transcripts that expired before <paramref name="now"/>, languages not chosen since <paramref name="since"/>, counts of days before <paramref name="today"/> and marks of deletions before <paramref name="marksSince"/>.</summary>
    /// <returns>How many transcripts were deleted.</returns>
    Task<int> SweepAsync(DateTimeOffset now, DateTimeOffset since, DateOnly today, DateTimeOffset marksSince);
}
