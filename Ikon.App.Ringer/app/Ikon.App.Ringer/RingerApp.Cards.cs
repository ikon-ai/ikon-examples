/// <summary>The cards, and deleting what is known about a person. Nothing but a card outlives the room.</summary>
public partial class RingerApp
{
    private sealed class Tree(AppFileTree files) : ITree
    {
        public async Task<string?> ReadAsync(string path)
        {
            try
            {
                return await files.ReadTextAsync(path);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }

        public Task WriteAsync(string path, string text) => files.WriteTextAsync(path, text, "application/json");

        public Task DeleteAsync(string path) => files.DeleteAsync(path, permanently: true);

        public Task DeleteFolderAsync(string folder) => files.DeleteFolderAsync(folder, permanently: true);

        public async Task<IReadOnlyList<Entry>> ListAsync(string folder) => [.. (await files.ListAsync(folder)).Where(f => !f.IsShipped).Select(f => new Entry(f.Path, f.LastModified ?? DateTimeOffset.UtcNow))];
    }

    // A card says whose it is only by a hash, which is enough to find it again
    private static string HashOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"ringer:{userId}")))[..24];

    /// <summary>Only the person themselves can make a card, and it holds nothing about anybody else.</summary>
    private Task MakeCardAsync() => WhileBusyAsync("card", async () =>
    {
        var game = _game.Value;
        var id = ReactiveScope.UserId;

        if (game.Phase != Phase.Final || game.Find(id) is not { } me || Rules.BestOf(game, id) is not { } duel)
        {
            throw new UserException("There is nothing to put on a card yet.");
        }

        var card = new Card(NewId(), HashOf(id), me.Name, me.Color, me.Face, duel with { Who = "", Guesses = new Dictionary<string, int>(), IsRealFirst = Coin() }, me.Fooled, me.Judged, Tells.Of(me, game.Players) ?? "");

        if (!await _cards.KeepAsync(card, me.SatAt))
        {
            throw new UserException("Your data was deleted, so there is nothing to put on a card.");
        }

        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { card = card.Id }));
    });

    private async Task DeleteCardAsync(Card card)
    {
        if (card.Owner != HashOf(ReactiveScope.UserId))
        {
            throw new UserException("Only the person on the card can do that.");
        }

        await _cards.DeleteAsync(card);
        _card.Value = null;
    }

    private Task PlayOwnAsync() => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId()[..12] }));

    /// <summary>Deletes what the app keeps about somebody, and what this room knows. Only today's count of games stays, or deleting would lift the limit.</summary>
    private async Task EraseAsync(string userId)
    {
        lock (_gate)
        {
            if (_game.Value.Find(userId) != null && Rules.IsPlaying(_game.Value))
            {
                EndRun();
            }

            Change(g => Rules.Erase(g, userId, Present()));
        }

        await _cards.EraseAsync(HashOf(userId));
    }

    private async Task DeleteMineAsync()
    {
        await EraseAsync(ReactiveScope.UserId);
        (_nameDraft.Value, _draft.Value, _questionDraft.Value) = ("", "", "");

        if (_card.Value?.Owner == HashOf(ReactiveScope.UserId))
        {
            _card.Value = null;
        }
    }

    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => EraseAsync(args.UserId);

    [Scheduled(Weekly = "Monday 04:50", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        if (await _cards.ForgetOldAsync() is > 0 and var count)
        {
            Log.Instance.Info($"{count} cards that nobody opened for {Cards.Lifetime.Days} days were deleted");
        }
    }
}
