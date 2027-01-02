using System.Collections.Concurrent;
using System.Globalization;
using Planet.Feeds;

namespace Planet.Fusion;

// A draft as it is kept with the edition between refreshes, whichever room makes the next one.
public sealed record KeptDraft(string Key, BriefingDraft Draft, DateTimeOffset WrittenUtc);

// The drafts the model already wrote, keyed by exactly what it was shown, so a refresh that finds the
// same events and the same headlines pays for nothing. Only drafts that passed the check are kept.
public sealed class BriefingDraftCache
{
    // Long enough to cover a quiet afternoon, short enough that a paragraph written this morning is
    // not still on the wall tonight; the timestamps under it are composed live either way.
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);

    private readonly ConcurrentDictionary<string, (BriefingDraft Draft, DateTimeOffset WrittenUtc)> _drafts = new();
    private int _written;

    // Everything the prompt is built from, in a stable order. Two clusters that would produce the
    // same prompt produce the same key, and one new detection or headline produces a new one.
    public static string KeyFor(
        SignalCluster cluster,
        IReadOnlyList<Signal> headlines,
        int instrumentsInPrompt,
        int headlinesInPrompt)
    {
        var instruments = cluster.Signals.Where(s => !s.IsCoverage).Take(instrumentsInPrompt).Select(s => s.Id);
        var reports = headlines.Take(headlinesInPrompt).Select(h => h.Url ?? h.Id);
        var centre = string.Create(CultureInfo.InvariantCulture,
            $"{cluster.Latitude:F2},{cluster.Longitude:F2},{cluster.SpanKilometres:F0}");

        return string.Join("|", instruments.Append(centre).Concat(reports));
    }

    public bool TryGet(string key, DateTimeOffset utcNow, out BriefingDraft draft)
    {
        if (_drafts.TryGetValue(key, out var kept) && utcNow - kept.WrittenUtc < Lifetime)
        {
            draft = kept.Draft;
            return true;
        }

        draft = null!;
        return false;
    }

    // How many drafts the model has written into this cache over its life, for the refresh log.
    public int Written => _written;

    public void Put(string key, BriefingDraft draft, DateTimeOffset utcNow)
    {
        Interlocked.Increment(ref _written);
        _drafts[key] = (draft, utcNow);

        foreach (var entry in _drafts)
        {
            if (utcNow - entry.Value.WrittenUtc >= Lifetime)
            {
                _drafts.TryRemove(entry.Key, out _);
            }
        }
    }

    public int Count => _drafts.Count;

    public IReadOnlyList<KeptDraft> Export()
    {
        return _drafts.Select(d => new KeptDraft(d.Key, d.Value.Draft, d.Value.WrittenUtc)).ToArray();
    }

    // Takes over what another room's refresh wrote. These were paid for already, so they do not count as written.
    public void Import(IEnumerable<KeptDraft> drafts)
    {
        foreach (var kept in drafts)
        {
            _drafts[kept.Key] = (kept.Draft, kept.WrittenUtc);
        }
    }
}
