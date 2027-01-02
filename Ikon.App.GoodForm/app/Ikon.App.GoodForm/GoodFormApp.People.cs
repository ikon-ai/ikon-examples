/// <summary>What a person keeps, shares and deletes.</summary>
public partial class GoodFormApp
{
    /// <summary>Tells the app's other instances that somebody deleted their data, so that their open pages stop showing it.</summary>
    [Ikon.Teleport.Teleport]
    /// <param name="Mark">The person as the table of deletions has them (<see cref="Ids.Mark"/>), so that no user id travels or stays anywhere after its deletion.</param>
    private sealed partial record Forgotten(string Mark, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private async Task AgreeAsync(Session session)
    {
        await SaveAgreedAsync(session.UserId);

        lock (session.Gate)
        {
            session.HasAgreed = true;
        }

        Show(session);
    }

    /// <summary>Saves the set a page is looking at. A press on "Try saving again" comes here too.</summary>
    private async Task SaveAsync(Session session, string id)
    {
        ShownSet? shown;

        lock (session.Gate)
        {
            shown = session.Shown;

            if (shown?.Id != id || !shown.IsMine || shown.Saved == "yes")
            {
                return;
            }

            session.Shown = shown with { Saved = "saving" };
        }

        Show(session);

        try
        {
            var (isSaved, trimmed) = await SaveSetAsync(session.UserId, shown);
            Debrief? late;

            lock (session.Gate)
            {
                // The coach's words may have come while the set was being saved, when there was no row to put them in yet
                late = isSaved && shown.Words == null && session.Shown?.Id == id ? session.Shown.Words : null;
            }

            if (late != null)
            {
                await SaveWordsAsync(session.UserId, id, late);
            }

            // Not saved means that the person deleted their data while the set was going on
            Change(session, id, s => s with
            {
                Saved = isSaved ? "yes" : "no",
                Trimmed = trimmed > 0 ? $"Your {MostSets} newest sets are kept, so the oldest one was removed." : "",
            });
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Set {Ids.Short(id)} of user {session.UserId} could not be saved and waits for another try: {e.GetType().Name}");
            Change(session, id, s => s with { Saved = "failed" });
        }
    }

    private async Task OpenHistoryAsync(Session session, int no)
    {
        var past = await PastAsync(session.UserId);

        lock (session.Gate)
        {
            if (session.No != no)
            {
                return;
            }

            Begin(session, session.Movement, Stage.History);
            session.Past = past;
        }

        Audio.Stop(MediaTargets.To(session.Client), VoiceSlot);
        Show(session);
    }

    private async Task OpenSetAsync(Session session, string id, int no)
    {
        if (id.Length != IdLength || await FindSetAsync(id, session.UserId) is not { } found)
        {
            throw new UserException("That set is no longer there.");
        }

        lock (session.Gate)
        {
            if (session.No != no)
            {
                return;
            }

            Begin(session, found.Review.Movement, Stage.Review);
            session.Shown = found;
        }

        Audio.Stop(MediaTargets.To(session.Client), VoiceSlot);
        ShowClips(session, found);
        Show(session);
    }

    /// <summary>Opens a set from a link somebody shared. One that is gone or not shared leaves the page on the first screen with a word about it.</summary>
    private async Task VisitAsync(Session session, string id)
    {
        ShownSet? found = null;
        var why = "That set is not shared any more.";

        try
        {
            found = id.Length == IdLength ? await FindSetAsync(id, session.UserId) : null;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A shared set could not be read for client {session.Client}: {e.GetType().Name}");
            why = "The shared set can't be read right now. Try the link again in a moment.";
        }

        lock (session.Gate)
        {
            if (found == null)
            {
                session.Problem = why;
                return;
            }

            Begin(session, found.Review.Movement, Stage.Review);
            session.Shown = found;
        }

        ShowClips(session, found);
    }

    private async Task ShareAsync(Session session, string id, bool isShared)
    {
        if (!await SaveSharedAsync(session.UserId, id, isShared))
        {
            throw new UserException("That set is no longer there.");
        }

        Change(session, id, s => s with { IsShared = isShared });
    }

    private async Task DeleteSetAsync()
    {
        var session = SessionOf(ReactiveScope.ClientId);

        if (_deleting.Value is not { } id)
        {
            return;
        }

        _deleting.Value = null;
        await DeleteSetRowAsync(session.UserId, id);
        int no;

        lock (session.Gate)
        {
            // The page has a Delete button only in a set's review, and goes to the list from there. If it has moved on to another review meanwhile, it stays
            if (session.Stage == Stage.Review && session.Shown?.Id != id)
            {
                return;
            }

            session.Past = [.. session.Past.Where(p => p.Id != id)];
            no = session.No;
        }

        if (session.Stage == Stage.Review)
        {
            await OpenHistoryAsync(session, no);
        }
        else
        {
            Show(session);
        }
    }

    private async Task ForgetMeAsync()
    {
        _isForgetting.Value = false;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows that name the person. This also reaches the pages they have open.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await DeletePersonAsync(userId, now);
        ForgetHere(Ids.Mark(userId), now, isNow: true);
        await SomebodyForgotten.PublishAsync(new Forgotten(Ids.Mark(userId), now.ToUnixTimeMilliseconds()));
    }

    private void HearForgotten(Forgotten somebody) => ForgetHere(somebody.Mark, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At), isNow: true);

    /// <summary>Takes what was deleted off the open pages in this instance: the person's own, and anybody's who is looking at a set they shared.
    /// The database refuses by itself to save a set begun before the deletion.</summary>
    /// <param name="mark">The person who deleted their data, as <see cref="Ids.Mark"/> gives them.</param>
    /// <param name="isNow">The deletion has only just happened, so what the person had set is gone too.</param>
    private void ForgetHere(string mark, DateTimeOffset at, bool isNow)
    {
        foreach (var session in _sessions.Values)
        {
            var no = 0;
            bool isTheirPage;

            lock (session.Gate)
            {
                isTheirPage = Ids.Mark(session.UserId) == mark;

                if (isTheirPage)
                {
                    session.Past = [.. session.Past.Where(p => p.At > at)];
                    (session.HasAgreed, session.IsMuted) = isNow ? (false, false) : (session.HasAgreed, session.IsMuted);
                }

                // A set by camera that began before the deletion is part of what was deleted, and so is the review of one
                var isGone = (session.Shown is { IsSample: false } shown && Ids.Mark(shown.Owner) == mark && shown.At <= at)
                    || (isTheirPage && session.Stage == Stage.Set && session.IsCamera && session.BegunAt <= at);
                no = isGone ? session.No : 0;
            }

            if (no > 0)
            {
                _clips.SetFor(session.Client, "");
                StartSample(session, Samples.First(session.Movement), isLoop: true, no);
            }
            else if (isTheirPage)
            {
                Show(session);
            }
        }
    }

    /// <summary>Word of a deletion did not arrive, so the people on this instance's pages are looked up.</summary>
    private async Task RecheckForgottenAsync()
    {
        try
        {
            var people = _sessions.Values.Select(s => s.UserId).Distinct().ToArray();

            foreach (var (userId, at) in await ForgottenAsync(people))
            {
                ForgetHere(Ids.Mark(userId), at, isNow: false);
            }
        }
        catch (Exception e)
        {
            // Nothing of theirs can be saved after the deletion whatever this instance knows. A page may show an old review until it is closed
            Log.Instance.Warning($"Who deleted their data could not be looked up after a missed message: {e.GetType().Name}");
        }
    }
}
