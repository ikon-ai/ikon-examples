/// <summary>Counts each person's day, keeps the transcripts two people chose to keep, and forgets.</summary>
public sealed class Keeper(IStore store, TimeProvider clock)
{
    /// <summary>How long a transcript stays after it was kept or last read, and a person's languages after they last chose them.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>How long it is remembered that a person deleted their data. A conversation lasts minutes, so a day covers what was under way.</summary>
    public static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(1);

    public DateTimeOffset Now => clock.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    /// <summary>Counts something that costs against the person's day, before it is done.</summary>
    /// <returns>False when the day has no room for it. Nothing is counted then.</returns>
    public Task<bool> TakeAsync(string userId, Costly what, int amount = 1) => store.TakeAsync(userId, Today, what, amount, Allowance.Most(what));

    public Task<Choice?> ChoiceAsync(string userId) => store.ChoiceAsync(userId);

    /// <param name="begun">When the person chose. A choice made before they deleted their data is not kept.</param>
    public async Task ChooseAsync(string userId, Choice choice, DateTimeOffset begun)
    {
        await store.ChooseAsync(userId, choice, Now);

        if (await WasForgottenSinceAsync(userId, begun))
        {
            await store.ClearAsync(userId);
        }
    }

    /// <summary>
    /// What a conversation looks like as a transcript: only what was delivered, so nothing that one half never read is kept. A line from
    /// before the second phone was let in stays readable by the first phone only. What was said into a phone that has left is not kept:
    /// its owner was not asked.
    /// </summary>
    public static IReadOnlyList<KeptLine> Keepable(Room room) =>
        [.. room.Lines.Where(l => l.State == LineState.Delivered && room.IsHere(l.By)).Select(l => new KeptLine(l.Number, l.Side, l.By, l.Original, l.Translation!, l.From, l.To, l.OnlyFor))];

    /// <summary>Keeps a transcript for the phones of the conversation. Kept again under the same id, it replaces what was written before.</summary>
    /// <param name="begun">
    /// When the conversation began for these people. Somebody who deleted their data since then holds no copy, and what was said into their
    /// phone is in nobody's copy, wherever the deletion ran. Nothing else of theirs is touched: what they kept since the deletion stays.
    /// </param>
    /// <param name="since">When each person came into the conversation, for those who came after it began.</param>
    /// <returns>Whether anybody holds it now.</returns>
    public async Task<bool> KeepAsync(Kept kept, IReadOnlyCollection<string> holders, DateTimeOffset begun, IReadOnlyDictionary<string, DateTimeOffset>? since = null)
    {
        if (kept.Lines.Count == 0 || holders.Count == 0)
        {
            return false;
        }

        var isHeld = false;

        try
        {
            await store.WriteAsync(kept, holders, Now + Lifetime);

            // Read only now that it is written. A deletion marks first and deletes after, so one that ran meanwhile has left its mark or taken the rows
            foreach (var person in holders.Concat(kept.Lines.Select(l => l.By)).Distinct())
            {
                if (await WasForgottenSinceAsync(person, since?.GetValueOrDefault(person, begun) ?? begun))
                {
                    await store.TakeOutAsync(kept.Id, person);
                }
                else if (holders.Contains(person))
                {
                    isHeld = true;
                }
            }
        }
        catch (Exception)
        {
            try
            {
                // Nobody was told that it is kept, so nothing of it may stay
                await store.DropAsync(kept.Id);
            }
            catch (Exception)
            {
                // The first failure is the one to report. The rows are replaced when the save is tried again under the same id,
                // dropped again when the person chooses not to keep, and expire with the nightly clean-up otherwise
            }

            throw;
        }

        return isHeld;
    }

    /// <summary>Deletes a transcript whose saving failed, when the person then chooses not to keep it.</summary>
    public Task DropAsync(string id) => store.DropAsync(id);

    public Task<IReadOnlyList<KeptTitle>> TitlesAsync(string userId) => store.TitlesAsync(userId, Now);

    public Task<Kept?> ReadAsync(string userId, string id) => store.ReadAsync(userId, id, Now, Now + Lifetime);

    public Task LetGoAsync(string userId, string id) => store.LetGoAsync(userId, id);

    /// <returns>Whether the person has deleted their data in any conversation since <paramref name="since"/>.</returns>
    public async Task<bool> WasForgottenSinceAsync(string userId, DateTimeOffset since) => await store.ForgottenAtAsync(userId) is { } at && at >= since;

    /// <summary>Deletes what is kept of one person. What they used today stays counted, or deleting would lift the limit.</summary>
    public async Task ForgetAsync(string userId)
    {
        await store.MarkForgottenAsync(userId, Now);
        await store.ClearAsync(userId);
    }

    /// <returns>How many expired transcripts were deleted.</returns>
    public Task<int> SweepAsync() => store.SweepAsync(Now, Now - Lifetime, Today, Now - MarkLifetime);
}
