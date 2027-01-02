/// <summary>The court sits in the language of its case. The lawyers' AI writes in it, a model reads in it what the English word lists can't, and the court's own lines are translated into it once, checked and kept as a file for every room after that.</summary>
public partial class SmallClaimsApp
{
    private const int LinesAtOnce = 21;

    // The court's own lines in the language of this room's case. Guarded by the gate
    private Task<IReadOnlyDictionary<string, string>>? _lines;
    private string _linesTongue = Tongues.English;

    /// <summary>The language that the court sits in for the case of this room.</summary>
    private string Tongue => Tongues.Of(_trial.Value.Case?.Language);

    /// <returns>One of the court's own lines in the language that the court sits in, or as it is while there is no translation of it.</returns>
    private string Own(string line) => _lines is { IsCompletedSuccessfully: true } lines && lines.Result.TryGetValue(line, out var translated) ? translated : line;

    /// <summary>Whether all of the court's own lines are there in the language of the case, so that nobody has to be told that some of them are in English.</summary>
    private bool HasOwnLines => Tongue == Tongues.English || (_lines is { IsCompletedSuccessfully: true } lines && Tongues.IsWhole(lines.Result));

    /// <summary>What the room is told about the language, when the court can't sit in that of the case.</summary>
    private string? TongueNote(Case tried) =>
        Tongues.IsBeyond(tried.Language) ? "The court can't sit in that language yet, so this trial is in English." :
        !HasOwnLines ? "The judge is still learning that language, so some of the court's lines are in English." : null;

    /// <summary>Gets the court's own lines ready in the language of a new case. Call it with the gate held.</summary>
    /// <param name="userId">Whoever brought the case. A translation that no room has yet counts towards their day.</param>
    private void Interpret(Case filed, string userId)
    {
        var tongue = Tongues.Of(filed.Language);

        if (tongue == Tongues.English)
        {
            (_lines, _linesTongue) = (null, tongue);
        }
        else if (tongue != _linesTongue || _lines is null or { IsCompleted: true, IsCompletedSuccessfully: false } or { IsCompletedSuccessfully: true, Result.Count: 0 })
        {
            // LinesInAsync catches what goes wrong itself
            (_lines, _linesTongue) = (Task.Run(() => LinesInAsync(tongue, userId)), tongue);
        }
    }

    private static string LinesFile(string tongue) =>
        $"lines/{tongue}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', Ready.ForAnyCase))))[..12].ToLowerInvariant()}.json";

    /// <returns>The court's own lines in a language, by their English. Lines that could not be translated or did not pass the checks are left out, and are said in English.</returns>
    private async Task<IReadOnlyDictionary<string, string>> LinesInAsync(string tongue, string userId)
    {
        var file = LinesFile(tongue);

        try
        {
            if (await app.Files.Private.ExistsAsync(file))
            {
                var kept = JsonSerializer.Deserialize<Dictionary<string, string>>(await app.Files.Private.ReadBytesAsync(file), Json) ?? [];

                // A file is trusted no further than a fresh translation
                return kept.Where(l => Tongues.CanStandFor(l.Key, l.Value)).ToDictionary(l => l.Key, l => l.Value, StringComparer.Ordinal);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The court's lines in {tongue} could not be read from {file}, so they are translated again: {e.GetType().Name}");
        }

        // A translation that has to be made costs money, so it counts for whoever brought the case. Without it the court's lines are in English, and the room is told
        if (await WhyNotAsync(userId, Costly.Lines) != null)
        {
            return new Dictionary<string, string>();
        }

        var parts = await Task.WhenAll(Ready.ForAnyCase.Chunk(LinesAtOnce).Select(lines => TranslateAsync(tongue, lines)));
        var translated = parts.OfType<Dictionary<string, string>>().SelectMany(p => p).ToDictionary(l => l.Key, l => l.Value, StringComparer.Ordinal);
        Log.Instance.Info($"The court's lines were translated into {tongue}: {translated.Count} of {Ready.ForAnyCase.Count} passed the checks");

        // Only a translation whose every page was answered and passed moderation is kept, so that a page that failed is tried again by the next room
        if (parts.All(p => p != null))
        {
            try
            {
                await app.Files.Private.WriteBytesAsync(file, JsonSerializer.SerializeToUtf8Bytes(translated, Json), "application/json");
            }
            catch (Exception e)
            {
                // This room has its lines, and the next one translates them again
                Log.Instance.Warning($"The court's lines in {tongue} could not be kept as {file}: {e.GetType().Name}");
            }
        }

        return translated;
    }

    /// <summary>Translates some of the court's lines, and has a moderation model and a second reading pass each of them.</summary>
    /// <returns>The lines that passed, by their English, or null when the page has to be translated again: no model could be reached, the answer was no translation of these lines, or the moderation model refused it.</returns>
    private static async Task<Dictionary<string, string>?> TranslateAsync(string tongue, string[] lines)
    {
        try
        {
            var numbered = string.Join('\n', lines.Select((line, i) => $"{i + 1}. {line}"));
            var answer = await Guard.AskAsync<Script.Translation>(Script.Interpreter(tongue), numbered, longest: Guard.LongestTranslation);

            if (Tongues.Pair(lines, answer.Lines) is not { } pairs)
            {
                Log.Instance.Warning($"A translation into {tongue} came back with {answer.Lines.Count} lines for {lines.Length} or with none that can be said, so those stay in English in this room");
                return null;
            }

            var moderating = Guard.IsForEverybodyAsync(string.Join('\n', pairs.Select(p => p.Translated)));
            var proving = Guard.AskAsync<Script.Proof>(Script.Proofreader(tongue), string.Join('\n', pairs.Select(p => $"{p.Number}. «{p.Line}» => «{p.Translated}»")), longest: Guard.LongestTranslation);
            await Task.WhenAll(moderating, proving);

            if (!moderating.Result)
            {
                Log.Instance.Warning($"A translation into {tongue} did not pass the moderation model, so {lines.Length} lines stay in English in this room");
                return null;
            }

            var wrong = proving.Result.Wrong.ToHashSet();
            return pairs.Where(p => !wrong.Contains(p.Number)).ToDictionary(p => p.Line, p => p.Translated, StringComparer.Ordinal);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Some of the court's lines could not be translated into {tongue} and stay in English: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>Whether a line or a sentence that an AI wrote may be said. In English the word lists have read it already; in any other language a model reads it, by the same rules.</summary>
    /// <exception cref="Guard.NotCheckedException">A check failed.</exception>
    private async Task<bool> MayBeSaidAsync(Said what, string text, string tongue, CancellationToken stop)
    {
        var moderating = Guard.IsForEverybodyAsync(text, stop);

        if (tongue == Tongues.English)
        {
            return await moderating;
        }

        var reading = Guard.ReadAsync(what, text, stop);
        await Task.WhenAll(moderating, reading);
        return moderating.Result && Decency.Take(what, reading.Result).May;
    }
}
