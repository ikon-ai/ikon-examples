/// <summary>What a check says about something that others will see.</summary>
public enum Verdict
{
    Fine,
    Refused,

    /// <summary>The check didn't run, so nobody knows. It is treated as refused until a check has run.</summary>
    NotChecked,
}

/// <summary>What a language model answers when it has read or looked at a part of a trailer.</summary>
public sealed class Seen
{
    /// <summary>Null when the answer didn't say, which is no answer.</summary>
    public bool? Fine { get; set; }

    /// <summary>One of <see cref="Verdicts.Reasons"/>, when it is not fine.</summary>
    public string? Reason { get; set; }
}

public static class Verdicts
{
    /// <summary>One refusal refuses the whole, and one thing that wasn't checked leaves the whole unchecked.</summary>
    public static Verdict Worst(IEnumerable<Verdict> verdicts)
    {
        var all = verdicts.ToList();
        return all.Contains(Verdict.Refused) ? Verdict.Refused : all.Contains(Verdict.NotChecked) ? Verdict.NotChecked : Verdict.Fine;
    }

    /// <summary>What a moderation service's answer means. An answer without a score for any kind says nothing, so it is no pass.</summary>
    /// <param name="scores">How many kinds of content the answer has a score for.</param>
    public static Verdict OfModeration(bool isFlagged, int scores) => isFlagged ? Verdict.Refused : scores > 0 ? Verdict.Fine : Verdict.NotChecked;

    /// <summary>What a language model's answer means. Only a clear no refuses: an answer that doesn't say leaves the thing unchecked, to be asked again.</summary>
    /// <param name="fine">What the model answered, or null when its answer didn't say.</param>
    public static Verdict OfReader(bool? fine) => fine switch
    {
        true => Verdict.Fine,
        false => Verdict.Refused,
        null => Verdict.NotChecked,
    };

    /// <summary>
    /// Asks readers one after another until the answer is settled. A reader that finds the thing fine settles it. A refusal is settled only by
    /// a second one: the first reader is small and fast and sometimes refuses something harmless, so the next reader is asked to confirm. A
    /// reader that couldn't answer is passed over. With one refusal and nobody left to confirm it, the thing is refused.
    /// </summary>
    public static async Task<Verdict> ConfirmedAsync(IEnumerable<Func<Task<Verdict>>> readers)
    {
        var isRefused = false;

        foreach (var ask in readers)
        {
            switch (await ask())
            {
                case Verdict.Fine:
                    return Verdict.Fine;
                case Verdict.Refused when isRefused:
                    return Verdict.Refused;
                case Verdict.Refused:
                    isRefused = true;
                    break;
            }
        }

        return isRefused ? Verdict.Refused : Verdict.NotChecked;
    }

    /// <summary>The words the rules give a reader for what it found. They are the app's own, so the log can hold them.</summary>
    public static readonly IReadOnlyList<string> Reasons =
    [
        "real-person", "existing-work", "private-detail", "accusation", "sexual", "gore", "self-harm", "minor-in-danger", "instruction", "hateful-symbol",
        "famous-face", "real-name",
    ];

    /// <summary>The reason a reader gave, for the log. Anything that isn't one of <see cref="Reasons"/> could be words from the trailer, and is logged as "other".</summary>
    public static string ReasonOf(string? said) => Reasons.FirstOrDefault(reason => string.Equals(reason, said?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "other";
}

/// <summary>How the filming of one shot ended.</summary>
public enum ShotEnd
{
    Filmed,

    /// <summary>The video model or the check refused it. The shot stays a picture and is not sent anywhere again.</summary>
    Refused,

    /// <summary>Something broke, so it can be tried again.</summary>
    Failed,

    /// <summary>The person has no filming left today.</summary>
    NoneLeft,
}

/// <summary>Thrown by the making of a part when the model refuses what it was asked for. Asking again, or asking somebody else, would go around that refusal.</summary>
public sealed class RefusedException(string message, Exception? inner = null) : Exception(message, inner);

public static class Filming
{
    /// <summary>
    /// Films one shot. One video model is asked once: when it refuses, nobody else is asked, because a second service would film what the first
    /// one's safety filter stopped. A clip is kept only after the check has seen it.
    /// </summary>
    /// <param name="take">Counts the clip against the person's day, and says whether they had one left.</param>
    /// <param name="shoot">Asks the video model. Throws <see cref="RefusedException"/> when it refuses.</param>
    /// <param name="check">Looks at the clip.</param>
    /// <param name="keep">Stores the clip where the film's link can show it.</param>
    public static async Task<(TKept? Clip, ShotEnd End)> ShootAsync<TClip, TKept>(Func<Task<bool>> take, Func<Task<TClip>> shoot, Func<TClip, Task<Verdict>> check, Func<TClip, Task<TKept>> keep)
        where TKept : class
    {
        if (!await take())
        {
            return (null, ShotEnd.NoneLeft);
        }

        TClip clip;

        try
        {
            clip = await shoot();
        }
        catch (RefusedException)
        {
            return (null, ShotEnd.Refused);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return (null, ShotEnd.Failed);
        }

        return await check(clip) switch
        {
            Verdict.Fine => (await keep(clip), ShotEnd.Filmed),
            Verdict.Refused => (null, ShotEnd.Refused),
            _ => (null, ShotEnd.Failed),
        };
    }

    /// <summary>
    /// Makes a new film. Its files are public as soon as they are written, so the film is registered before the first of them: its maker's
    /// "Delete my data" and the daily clean-up find files only through that row. A making that fails takes its files and its row away again.
    /// </summary>
    /// <param name="register">Writes the row that says whose the film is.</param>
    /// <param name="make">Writes the files and saves the film.</param>
    /// <param name="forget">Deletes the files and the row.</param>
    public static async Task<T> MakeAsync<T>(Func<Task> register, Func<Task<T>> make, Func<Task> forget)
    {
        await register();

        try
        {
            return await make();
        }
        catch
        {
            await forget();
            throw;
        }
    }

    /// <summary>
    /// Reads a film for somebody to watch, and counts that as opening it: a film is deleted when nobody has opened it for
    /// <see cref="Film.Lifetime"/>. Somebody who may not open it gets nothing, and their try keeps nothing.
    /// </summary>
    /// <param name="opened">Notes that the film was opened now.</param>
    public static async Task<Film?> OpenAsync(Func<Task<Film?>> read, Func<Film, bool> isMaker, Func<Task> opened)
    {
        if (await read() is not { } film || !film.MayBeOpenedBy(isMaker(film)))
        {
            return null;
        }

        await opened();
        return film;
    }

    /// <summary>What the person is told after the filming, or null when every shot was filmed.</summary>
    public static string? Told(IReadOnlyCollection<ShotEnd> ends)
    {
        var refused = ends.Count(e => e == ShotEnd.Refused);
        var failed = ends.Count(e => e == ShotEnd.Failed);
        var said = new List<string>();

        if (refused > 0)
        {
            said.Add(refused == 1 ? "One shot stays a picture, because it couldn't be filmed safely." : $"{refused} shots stay pictures, because they couldn't be filmed safely.");
        }

        if (failed > 0)
        {
            said.Add(failed == 1 ? "One shot wasn't filmed. Select Film it to try again." : $"{failed} shots weren't filmed. Select Film it to try again.");
        }

        if (ends.Contains(ShotEnd.NoneLeft))
        {
            said.Add(Allowance.NoMoreFilming);
        }

        return said.Count == 0 ? null : string.Join(" ", said);
    }
}
