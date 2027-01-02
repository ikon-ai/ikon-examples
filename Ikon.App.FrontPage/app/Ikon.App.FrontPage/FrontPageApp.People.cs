/// <summary>A person's stories, their links, and how a person is forgotten.</summary>
public partial class FrontPageApp
{
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    // The deletion of an account runs in the app's shared instance, which has nobody's page. The person's own instance hears of it here
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private enum Checked
    {
        Passed,
        Refused,

        /// <summary>The safety model could not be reached or gave no scores. What nobody could check gets no link.</summary>
        NotChecked,
    }

    /// <summary>Gives a story a link, after a safety model has read every word of it that a reader would see. A story that could not be checked gets none.</summary>
    /// <param name="version">The wording that the page showed when the button was pressed. Only that wording is checked and shared.</param>
    private async Task ShareAsync(string id, int version)
    {
        var userId = ReactiveScope.UserId;

        if (_page.Value is not { IsMine: true, Story: { } story } page || page.Id != id || page.Version != version)
        {
            return;
        }

        // "Write again" switches a link off, and would do so the moment this link was made
        if (_isWriting.Value)
        {
            throw new UserException("A story is being written. Share this one when it is done.");
        }

        var words = story.Words().ToList();

        if (words.Select(Decency.Address).FirstOrDefault(a => a != null) is { } address)
        {
            throw new UserException($"A story that holds a link, an address or a phone number can't be shared. This one has “{address}” in it.");
        }

        if (await WhyNotAsync(userId, Costly.Share) is { } reason)
        {
            throw new UserException(reason);
        }

        switch (await CheckAsync(userId, string.Join("\n", words)))
        {
            case Checked.Refused:
                throw new UserException("This story can't be given a link.");
            case Checked.NotChecked:
                throw new UserException("A link can't be made right now. Try again in a moment.");
        }

        if (!await SetSharedAsync(id, userId, version, true))
        {
            throw new UserException("The story changed or was deleted on another page, so it got no link. Look at it and share it again.");
        }

        Shared(id, version, true);
        await LoadMineAsync(userId);
    }

    private async Task UnshareAsync(string id)
    {
        var userId = ReactiveScope.UserId;

        if (!await SetSharedAsync(id, userId, null, false))
        {
            throw new UserException("This story is gone.");
        }

        Shared(id, null, false);
        await LoadMineAsync(userId);
    }

    private void Shared(string id, int? version, bool isShared)
    {
        foreach (var client in app.Clients)
        {
            if (_page.ValueFor(client.SessionId) is { IsMine: true } page && page.Id == id && (version == null || page.Version == version))
            {
                _page.SetFor(client.SessionId, page with { IsShared = isShared, Note = "" });
            }
        }
    }

    private async Task<Checked> CheckAsync(string userId, string words)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestCheck);
                var scores = result.Details.Select(d => (d.OriginalCategory, (double)d.Score)).ToList();

                // An answer without scores is no check
                return scores.Count == 0 ? Checked.NotChecked : Decency.MayShow(scores) ? Checked.Passed : Checked.Refused;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} at a safety check for user {userId} failed: {e.GetType().Name}");
            }
        }

        return Checked.NotChecked;
    }

    private async Task DeleteOneAsync(string id)
    {
        var userId = ReactiveScope.UserId;
        await DeleteStoryAsync(id, userId);
        await ForgetFileAsync(id);

        // No page of the person goes on showing a story that is deleted
        foreach (var client in app.Clients)
        {
            // A page that is still opening the story is taken off it too, or the read that is under way would show it after all
            if (_page.ValueFor(client.SessionId) is { } page && page.Id == id && (page.IsMine || !page.IsLoaded))
            {
                await LeaveAsync(client.SessionId, client.Parameters.Story == id);
            }
        }

        await LoadMineAsync(userId);
    }

    /// <summary>Takes a page off a story that is deleted: to a ready story, or, when the page was opened by the story's own link, to the words that it is gone.</summary>
    private async Task LeaveAsync(int client, bool cameByLink)
    {
        _rows.SetFor(client, "");

        if (cameByLink)
        {
            _page.SetFor(client, Gone(null));
        }
        else
        {
            await OpenStoryAsync(client, UserId, Samples.All[0].Id);
        }
    }

    private async Task ForgetFileAsync(string? id)
    {
        await _reading.WaitAsync();

        try
        {
            if (id == null || _read?.Id == id)
            {
                _read = null;
            }
        }
        finally
        {
            _reading.Release();
        }
    }

    private async Task DeleteMineAsync()
    {
        _isAbout.Value = false;
        await ForgetAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. A file that is still on its way to a story would write a row for them again.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetAsync(args.UserId);

    private async Task ForgetAsync(string userId)
    {
        var at = DateTimeOffset.UtcNow;
        await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId, at));
        await ForgetHereAsync(userId);

        try
        {
            await SomebodyForgotten.PublishAsync(new Forgotten(userId, at.ToUnixTimeMilliseconds()));
        }
        catch (Exception e)
        {
            // The rows are deleted, and the mark in the database keeps every instance from saving a file that began to arrive before. Only an open page of theirs elsewhere shows a story until it is reloaded
            Log.Instance.Warning($"The other instances were not told that user {userId} deleted their data: {e.GetType().Name}");
        }
    }

    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody).ObserveInBackground(e => Log.Instance.Warning($"What user {somebody.UserId} deleted could not be cleared from this instance: {e.GetType().Name}"));

    /// <summary>Another instance deleted somebody's data. When it is this instance's person, nothing of theirs stays in memory or on a page here, and a file on its way is not saved.</summary>
    private async Task HearForgottenAsync(Forgotten somebody)
    {
        if (somebody.UserId != UserId)
        {
            return;
        }

        // The rows are gone already. The mark is set here so that a file, a read or a draft that began before the deletion is dropped when it is done
        await _keeping.ForgetAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At), () => Task.CompletedTask);
        await ForgetHereAsync(somebody.UserId);
    }

    /// <summary>Clears what this instance has of a person in memory and on its pages. Only the person's own instance has anything.</summary>
    private async Task ForgetHereAsync(string userId)
    {
        if (userId != UserId)
        {
            return;
        }

        await ForgetFileAsync(null);
        _mine.Value = [];

        foreach (var client in app.Clients)
        {
            // A file that is still being written is not shown when it is ready, and it is not saved
            _wait.SetFor(client.SessionId, null);

            if (_page.ValueFor(client.SessionId) is { IsMine: true } page)
            {
                await LeaveAsync(client.SessionId, client.Parameters.Story == page.Id);
            }
        }
    }
}
