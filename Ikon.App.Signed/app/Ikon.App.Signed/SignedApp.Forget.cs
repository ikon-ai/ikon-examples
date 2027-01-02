/// <summary>Deletes a card, everything that one person made, and cards whose time is over.</summary>
public partial class SignedApp
{
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly ClientReactive<bool> _isForgetting = new(false);

    /// <summary>Tells the other cards that somebody's things were deleted, because each open card has its own copy.</summary>
    [Teleport]
    private sealed partial record Forgotten(string UserId);

    /// <summary>Deletes the card with everything on it, for everybody and for good.</summary>
    private async Task DeleteCardAsync()
    {
        OnlyHumansAct.Require("delete a card");
        await DeleteCardsAsync([CardId!]);
        await CloseCardAsync();
    }

    /// <summary>Shows everybody that the card is gone, and saves nothing of it any more.</summary>
    private async Task CloseCardAsync()
    {
        await _saving.WaitAsync();

        try
        {
            lock (_gate)
            {
                _card = null;
            }
        }
        finally
        {
            _saving.Release();
        }

        foreach (var client in _places.Keys)
        {
            _place.SetFor(client, Place.Nowhere);
        }

        Show();

        // A front or a song that was finished while the card was being deleted
        await app.Files.Private.DeleteFolderAsync($"{Folder}/{CardId}", permanently: true);
    }

    private async Task DeleteCardsAsync(IReadOnlyList<string> ids)
    {
        foreach (var id in ids)
        {
            await app.Files.Private.DeleteFolderAsync($"{Folder}/{id}", permanently: true);
        }

        await using var db = await OpenDatabaseAsync();
        var gone = ids.ToArray();
        await db.ExecuteAsync("DELETE FROM signed_signature WHERE card = ANY(@gone); DELETE FROM signed_card WHERE id = ANY(@gone)", new { gone });
    }

    /// <summary>Deletes the cards that somebody made, and what they put on the cards of others. It works without an account too.</summary>
    private async Task ForgetMeAsync()
    {
        OnlyHumansAct.Require("delete data");
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        await using (var db = await OpenDatabaseAsync())
        {
            await DeleteCardsAsync([.. await db.QueryAsync<string>("SELECT id FROM signed_card WHERE user_id = @userId", new { userId })]);
            var photos = await db.QueryAsync<string>("DELETE FROM signed_signature WHERE user_id = @userId RETURNING card || '/' || (body->>'Photo')", new { userId });

            foreach (var photo in photos.Where(p => !p.EndsWith('/')))
            {
                await app.Files.Private.DeleteAsync($"{Folder}/{photo}", permanently: true);
            }

            await ForgetSongsAsync(db);
            await ForgetThanksAsync(db, userId);
        }

        await SomebodyForgotten.PublishAsync(new Forgotten(userId));
        await ForgetHereAsync(userId);
        _isAbout.SetFor(client, false);
        _shelf.SetFor(client, []);
        _nameDraft.SetFor(client, "");
    }

    private void HearForgotten(Forgotten somebody) => ForgetHereAsync(somebody.UserId).ObserveInBackground();

    /// <summary>A message may have been lost, so this looks for what isn't in the database any more.</summary>
    private async Task ForgetMissedAsync()
    {
        if (_card is not { } card)
        {
            return;
        }

        // A signature that has just been made is in the database by then
        await Task.Delay(TimeSpan.FromSeconds(5));
        await using var db = await OpenDatabaseAsync();

        if (await db.ExecuteScalarAsync<int>("SELECT count(*) FROM signed_card WHERE id = @Id", new { card.Id }) == 0)
        {
            await CloseCardAsync();
            return;
        }

        var kept = (await db.QueryAsync<string>("SELECT id FROM signed_signature WHERE card = @Id", new { card.Id })).ToHashSet();

        foreach (var gone in card.Signatures.Where(s => !kept.Contains(s.Id) && _card?.Find(s.Id) != null))
        {
            await TakeOffAsync(gone.Id, _ => null);
        }
    }

    /// <summary>Takes somebody's things off the card that is open here.</summary>
    private async Task ForgetHereAsync(string userId)
    {
        if (_card is not { } card)
        {
            return;
        }

        if (card.UserId == userId)
        {
            await CloseCardAsync();
            return;
        }

        foreach (var mine in card.Signatures.Where(s => s.UserId == userId))
        {
            await TakeOffAsync(mine.Id, _ => null);
        }

        if (card.ThankedBy == userId)
        {
            Change(_ => null, c => CardRules.WithoutThanksOf(c, userId));
            await SaveCardAsync();
        }
    }

    /// <summary>Deletes the cards whose time is over.</summary>
    [Scheduled(Daily = "03:30", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenDatabaseAsync();
        var old = (await db.QueryAsync<string>("SELECT id FROM signed_card WHERE (given IS NULL AND changed < now() - @KeepUngiven) OR given < now() - @KeepGiven", new { CardRules.KeepUngiven, CardRules.KeepGiven })).ToList();
        await DeleteCardsAsync(old);
        await db.ExecuteAsync("DELETE FROM signed_use WHERE day < current_date - 1");
        var files = await ForgetStraysAsync(db);

        if (old.Count > 0 || files > 0)
        {
            Log.Instance.Info($"Deleted {old.Count} old cards and {files} files that belonged to nothing");
        }
    }

    /// <summary>The platform has deleted the person's cards and signatures. This deletes the songs that sing their words, and the files that no card needs any more.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task ForgetPersonAsync(UserDataErasureEventArgs args)
    {
        await using var db = await OpenDatabaseAsync();
        await ForgetSongsAsync(db);
        await ForgetThanksAsync(db, args.UserId);
        await ForgetStraysAsync(db);
        await SomebodyForgotten.PublishAsync(new Forgotten(args.UserId));
    }

    /// <summary>
    /// Deletes each song that sings words of somebody whose signature is not in the database any more, on cards that were given too. The rule is
    /// the one that an open card follows when a signature is taken off (<see cref="CardRules.Settled"/>).
    /// </summary>
    private async Task ForgetSongsAsync(DbConnection db)
    {
        var ids = await db.QueryAsync<string>("""
            SELECT id FROM signed_card c WHERE jsonb_typeof(card->'Song') = 'object' AND EXISTS (
                SELECT 1 FROM jsonb_array_elements(card->'Song'->'Lines') line, jsonb_array_elements_text(line->'From') signer
                WHERE NOT EXISTS (SELECT 1 FROM signed_signature s WHERE s.card = c.id AND s.id = signer))
            """);
        var files = new List<string>();

        foreach (var id in ids)
        {
            if (await LoadAsync(id) is not ({ } card, _) || card.Song is not { } song || CardRules.Settled(card, DateTimeOffset.UtcNow) is not { Song: null } settled)
            {
                continue;
            }

            // Only these two values, because an instance that has the card open saves the rest of it
            await db.ExecuteAsync("UPDATE signed_card SET card = card || @without::jsonb WHERE id = @id", new { id, without = JsonSerializer.Serialize(new { settled.Song, settled.IsSongTaken }) });
            files.Add($"{Folder}/{id}/{song.File}");
        }

        foreach (var file in files)
        {
            await app.Files.Private.DeleteAsync(file, permanently: true);
        }
    }

    /// <summary>What somebody wrote back on a card that was for them is theirs too, though the card isn't.</summary>
    private static Task ForgetThanksAsync(DbConnection db, string userId) =>
        db.ExecuteAsync("UPDATE signed_card SET card = card || '{\"Thanks\": \"\", \"ThankedBy\": \"\"}'::jsonb WHERE card->>'ThankedBy' = @userId", new { userId });

    /// <summary>Deletes signatures without a card, and files that no card needs.</summary>
    /// <returns>How many files were deleted.</returns>
    private async Task<int> ForgetStraysAsync(DbConnection db)
    {
        await db.ExecuteAsync("DELETE FROM signed_signature s WHERE NOT EXISTS (SELECT 1 FROM signed_card c WHERE c.id = s.card)");
        var needed = (await db.QueryAsync<string>("""
            SELECT card || '/' || (body->>'Photo') FROM signed_signature WHERE body->>'Photo' <> ''
            UNION SELECT id || '/' || (card->'Front'->>'Art') FROM signed_card WHERE card->'Front'->>'Art' <> ''
            UNION SELECT id || '/' || (card->'Song'->>'File') FROM signed_card WHERE card->'Song'->>'File' <> ''
            """)).ToHashSet();
        var count = 0;

        foreach (var file in await app.Files.Private.ListAsync(Folder))
        {
            var parts = file.Path.Split('/');

            // A file is written a moment before the row that names it
            if (file.IsShipped || parts.Length != 3 || file.LastModified > DateTimeOffset.UtcNow.AddHours(-1) || needed.Contains($"{parts[1]}/{parts[2]}"))
            {
                continue;
            }

            await app.Files.Private.DeleteAsync(file.Path, permanently: true);
            count++;
        }

        return count;
    }
}
