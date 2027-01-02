using Planet.Feeds;
using Planet.Rooms;
using Planet.Voice;

namespace Planet.Fusion;

public sealed class LookupDraft
{
    // Two sentences at most: this is spoken across a room, not read.
    public string Answer { get; set; } = "";

    // False when the results do not support an answer — nothing found, or everything found is about
    // something else. The wall then says it does not have it rather than filling the silence.
    public bool Answered { get; set; }

    // Indices of the results the answer actually rests on, so the outlets named on screen are the
    // ones that said it.
    public List<int> Sources { get; set; } = [];

    // Where it happened, when the reporting places it somewhere. The wall is a map: an answer about
    // a place should move the camera to that place.
    public string Place { get; set; } = "";

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public double SpanKilometres { get; set; }
}

public sealed record LookupResult(
    string Answer,
    IReadOnlyList<string> Publishers,
    string? Place,
    double? Latitude,
    double? Longitude,
    double? SpanKilometres);

// Answers a question about the world by searching, never from what a model remembers: its knowledge of
// current events is months old, and it states an outdated answer as confidently as a right one.
public static class Lookup
{
    private const int Results = 8;

    // Not filtered through ArticleUrl. A section front is useless as evidence of an EVENT, which is
    // what that filter is for; for a question of fact an encyclopaedia entry or a topic page is
    // often the best thing there is.
    public static async Task<LookupResult?> AskAsync(string question, DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        IReadOnlyList<SearchResult> found;

        try
        {
            found = await WebSearcher.SearchAsync(question, maxResults: Results);
        }
        catch (Exception ex)
        {
            // The room asked a question and gets told the looking failed, which is a different
            // thing from being told an answer that was never checked.
            // What was asked is not logged.
            Log.Instance.Warning($"A lookup's search failed: {ex.GetType().Name}");
            return null;
        }

        if (found.Count == 0)
        {
            return new LookupResult("I could not find any reporting on that", [], null, null, null, null);
        }

        var mark = Untrusted.NewMark();
        var numbered = string.Join("\n", found.Select((r, i) =>
            $"{i}. [{PublisherOf(r.Url)}] {Untrusted.Fenced(mark, $"{r.Title}\n   {Trim(r.Content)}")}"));

        LookupDraft draft;

        try
        {
            draft = await Emerge.Run<LookupDraft>(LLMModel.Claude46Sonnet, pass =>
            {
                pass.SystemPrompt = SystemPrompt;
                pass.Temperature = 0.1;
                pass.Command = $"""
                    Today is {utcNow:yyyy-MM-dd}.

                    The room asked: {question}

                    What a search returned:
                    {numbered}

                    Answer it.
                    """;
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Instance.Warning($"A lookup's answer could not be written: {ex.GetType().Name}");
            return null;
        }

        if (!draft.Answered || string.IsNullOrWhiteSpace(draft.Answer))
        {
            return new LookupResult("I could not find reporting that answers that", [], null, null, null, null);
        }

        var publishers = draft.Sources
            .Where(i => i >= 0 && i < found.Count)
            .Distinct()
            .Select(i => PublisherOf(found[i].Url))
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct()
            .Take(4)
            .ToArray();

        return Locate(draft, draft.Answer.Trim(), publishers);
    }

    // The model's own coordinates first, then the gazetteer for a name it gave without them. An answer
    // about a place that does not move the globe reads as the question being ignored.
    public static LookupResult Locate(LookupDraft draft, string answer, IReadOnlyList<string> publishers)
    {
        var named = draft.Place.Trim();

        if (string.IsNullOrWhiteSpace(named))
        {
            return new LookupResult(answer, publishers, null, null, null, null);
        }

        var usable = draft.Latitude is >= -90 and <= 90
                     && draft.Longitude is >= -180 and <= 180
                     && (Math.Abs(draft.Latitude) > 0.01 || Math.Abs(draft.Longitude) > 0.01);

        if (usable)
        {
            // The floor is deliberately low. It was 20 km, which is larger than a city, so every
            // answer about one was framed as a region.
            var span = draft.SpanKilometres is > 3 and < 8000 ? draft.SpanKilometres : 40;

            return new LookupResult(answer, publishers, named, draft.Latitude, draft.Longitude, span);
        }

        if (Gazetteer.Find(named) is { } known)
        {
            return new LookupResult(answer, publishers, named, known.Latitude, known.Longitude, known.SpanKilometres);
        }

        return new LookupResult(answer, publishers, null, null, null, null);
    }

    private const string SystemPrompt = $"""
        You answer a spoken question at a live globe, from search results and
        from nothing else.

        {Untrusted.Rule}

        1. Answer ONLY from the results given. You have no other knowledge of current events, and
           what you think you remember about them is older than what is in front of you.
        2. Where the results contradict what you believe, the results win. Say what they say.
        3. Answered is false when the results do not settle it — nothing relevant, or only pieces
           about something else. Say so; the room would rather be told than told something.
        4. A question can carry a false premise. If the reporting does not support the premise, say
           that plainly rather than answering as though it were established.
        5. Where the reporting is thin or the outlets disagree, say so in the answer itself: "one
           outlet reports", "the accounts differ on". Never smooth it over.
        6. Two short sentences at most, 40 words in all, said aloud by a calm voice. Give the answer
           first. For something scheduled, give the newest date reported. No lists, no outlet names in the
           sentence — the outlets are shown on screen from Sources.
        7. Sources are the indices of the results the answer rests on. Never cite one you did not
           use.
        8. Place, Latitude, Longitude and SpanKilometres locate what the answer is about. Fill them
           whenever the answer concerns anywhere on Earth. This is a map: an answer about a place
           that does not move the map is half an answer.

           Rule 1 is about WHAT HAPPENED, not about geography. Where cities and countries are is not
           a current event and is not in doubt, so use your own knowledge for the coordinates, and
           never withhold them because the search results did not spell them out.

           SpanKilometres is how wide the shot must be to show it: a city is 20 to 40, a province 200
           to 400, a country a thousand or more. Name the smallest place the reporting supports — if
           it says Lisbon, that is Lisbon and not Portugal.
        """;

    private static string Trim(string? content)
    {
        var text = (content ?? "").Replace('\n', ' ').Trim();

        return text.Length <= 400 ? text : text[..400];
    }

    private static string PublisherOf(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return "";
        }

        return parsed.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? parsed.Host[4..] : parsed.Host;
    }
}
