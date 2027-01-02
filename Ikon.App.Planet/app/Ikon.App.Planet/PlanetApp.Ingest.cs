using System.Collections.Concurrent;
using System.Net.Http;
using Planet.Feeds;
using Planet.Fusion;
using Planet.Gibs;
using Planet.Rooms;
using Planet.Voice;

public partial class PlanetApp
{
    private const int MaxStories = 9;

    // How many of the top satellite events get a news search of their own.
    private const int ClustersGivenNews = 3;

    private static readonly HttpClient s_http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    // Paragraphs the model already wrote, so a refresh that finds the same events pays for none of them.
    // They are kept with the edition, so they hold whichever room makes the next refresh.
    private readonly BriefingDraftCache _briefingDrafts = new();

    private readonly ConcurrentDictionary<string, Signal> _signals = new();

    private void StartIngest(CancellationToken cancellationToken)
    {
        _ = Task.Run(() => EditionLoopAsync(new EonetClient(s_http), cancellationToken), cancellationToken);
        _ = Task.Run(() => ImageryDayLoopAsync(new GibsImagery(s_http), cancellationToken), cancellationToken);
    }

    // Asks again whenever the camera moves or the layer changes. GibsImagery caches the answers, so no
    // request goes to NASA while the globe stands still.
    private async Task ImageryDayLoopAsync(GibsImagery imagery, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var viewport = _viewport.Value;
                var day = await imagery.NewestWithImageryAsync(ActiveLayer, viewport.Latitude, viewport.Longitude, DateTimeOffset.UtcNow, cancellationToken);

                _imageryDay.Value = day?.ToString("yyyy'-'MM'-'dd", CultureInfo.InvariantCulture) ?? "";

                await Task.Delay(TimeSpan.FromSeconds(6), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The app is stopping.
        }
    }

    // The edition this room shows. Minus one until the first one is read.
    private long _editionVersion = -1;

    // Reads the stories every room shares, and writes them when they are due and no other room is
    // already doing so. A room nobody is in reads on but starts no refresh.
    private async Task EditionLoopAsync(EonetClient eonet, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var pause = EditionRules.PollOtherwise;

                try
                {
                    var stored = await ReadEditionAsync(_editionVersion);
                    var now = DateTimeOffset.UtcNow;

                    if (stored.Stories != null)
                    {
                        var isShown = EditionRules.MayShow(stored.WrittenAt, now);

                        _editionVersion = stored.Version;
                        Publish(isShown ? EditionRules.StoriesFromJson(stored.Stories) : [], isShown && stored.HasNews);
                    }

                    if (EditionRules.IsDue(stored.RefreshedAt, now) && app.Clients.Any())
                    {
                        pause = EditionRules.PollWhileDue;

                        if (await ClaimRefreshAsync() is { } drafts)
                        {
                            await RefreshAsync(eonet, drafts, cancellationToken);
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The stories on screen stay up, and the next pass tries again.
                    Log.Instance.Warning($"The stories could not be read or refreshed in room {Short.Hash(Room)}: {ex.GetType().Name}: {ex.Message}");
                }

                await Task.Delay(pause, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The app is stopping.
        }
    }

    // Fetches the day's events once for every room. Nothing of this room goes into it: not what it
    // follows, not what was said in it.
    //
    // A source that is down never empties the edition. Without the news nothing is written as
    // complete, and without NASA's events the stored ones stay beside the news.
    private async Task RefreshAsync(EonetClient eonet, string keptDrafts, CancellationToken cancellationToken)
    {
        _briefingDrafts.Import(EditionRules.DraftsFromJson(keptDrafts));

        // The edition this room shows is the stored one, read a moment ago.
        var stored = _found.ToArray();
        var eventsRead = true;

        try
        {
            Absorb(await eonet.FetchOpenAsync(days: 12, limit: 400, cancellationToken));
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The news can be shown without EONET. The events this room read at its last refresh are
            // still in `_signals`, and the stored edition's are put back below.
            Log.Instance.Warning($"EONET could not be read: {ex.GetType().Name}: {ex.Message}");
            eventsRead = false;
        }

        var now = DateTimeOffset.UtcNow;

        var ranked = SignalClusterer.Cluster(_signals.Values.ToArray())
            .OrderByDescending(c => BriefingPriority.Score(c, 0, now))
            .Take(MaxStories)
            .ToList();

        // Shows the stories from satellite events first, because the news takes longer. They are
        // written from NASA's own records without a model, so they need no check.
        if (_found.Count == 0 && ranked.Count > 0)
        {
            var observedOnly = ranked.Select(c => BriefingSynthesizer.Compose(c, [], new BriefingDraft(), now)).ToArray();

            _editionVersion = await SaveEditionAsync(observedOnly, isComplete: false);
            Publish(observedOnly, hasNews: false);
        }

        var sweep = await WebNewsSearch.SweepAsync(now, cancellationToken);

        if (!sweep.WasRead)
        {
            // Every search failed. Writing now would save an edition without news as complete, and
            // every room would lose its news until the next refresh. The stored stories stay, nothing
            // is paid for captions, and the claim runs out by itself, so a room tries again then.
            Log.Instance.Warning($"No news search answered, so the stored stories stay. Trying again in {EditionRules.ClaimFor.TotalMinutes:0} minutes");
            return;
        }

        var stories = await NewsSweep.GroupAsync(sweep.Reports, now, cancellationToken);
        var headlines = new Dictionary<SignalCluster, IReadOnlyList<Signal>>();

        // Matched only against what the satellites saw: letting one story
        // absorb another would undo the grouping that decided they are separate.
        var observed = ranked.ToArray();

        foreach (var story in stories)
        {
            var match = observed.FirstOrDefault(c => c.IsCoveredBy(story.Cluster));

            if (match == null)
            {
                ranked.Add(story.Cluster);
            }

            headlines[match ?? story.Cluster] = story.Headlines;
        }

        var uncovered = ranked.Where(c => !headlines.ContainsKey(c)).Take(ClustersGivenNews).ToArray();
        var coverage = await Task.WhenAll(uncovered.Select(c =>
            WebNewsSearch.SearchAsync($"{c.Title} {Gazetteer.Describe(c.Latitude, c.Longitude)} latest", now)));

        for (var i = 0; i < uncovered.Length; i++)
        {
            headlines[uncovered[i]] = coverage[i];
        }

        var writtenBefore = _briefingDrafts.Written;

        var briefings = (await Task.WhenAll(ranked.Select(cluster =>
            BriefingSynthesizer.SynthesiseAsync(cluster, headlines.GetValueOrDefault(cluster, []), now, cancellationToken, _briefingDrafts, IsFitForEveryRoomAsync))))
            .OfType<Briefing>()
            .ToArray();

        if (!eventsRead)
        {
            briefings = [.. EditionRules.WithStoredEvents(briefings, stored, now)];
        }

        _editionVersion = await SaveEditionAsync(briefings, isComplete: true);

        Log.Instance.Info(
            $"Refreshed {ranked.Count} stories for every room from {observed.Length} satellite events and {sweep.Reports.Count} reports, {_briefingDrafts.Written - writtenBefore} newly written");

        Publish(briefings, hasNews: true);
    }

    private static async Task<bool> IsFitForEveryRoomAsync(string words)
    {
        return await Guard.CheckAsync(words) == Fit.Fine;
    }

    private void Absorb(IReadOnlyList<Signal> signals)
    {
        foreach (var signal in signals)
        {
            _signals[signal.Id] = signal;
        }

        var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromDays(6);

        foreach (var entry in _signals.Where(e => e.Value.ObservedUtc < cutoff))
        {
            _signals.TryRemove(entry.Key, out _);
        }
    }

    // Puts an edition on this room's pages, narrowed to what the room follows.
    private void Publish(IReadOnlyList<Briefing> briefings, bool hasNews)
    {
        _sweptNews.Value = hasNews;

        _found.ReplaceAll(briefings
            .GroupBy(b => b.Id)
            .Select(g => g.First())
            .OrderByDescending(b => b.Priority));

        _briefings.ReplaceAll(BriefingPriority.ForFocus(_found, _focus.Value, _focusTopic.Value));

        if (_shown.Value is { } shown && _found.FirstOrDefault(b => b.Id == shown.Id) is { } updated)
        {
            _shown.Value = updated;
        }
    }
}
