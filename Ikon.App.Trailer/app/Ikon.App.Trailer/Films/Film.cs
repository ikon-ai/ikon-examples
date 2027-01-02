/// <summary>A trailer as the writer wrote it.</summary>
public sealed record Script(
    [property: Description("The film's title, at most four words")] string Title,
    [property: Description("The line under the title, at most eight words")] string Tagline,
    [property: Description("What the last card says about when to see it, such as THIS TUESDAY")] string Release,
    [property: Description("How every picture looks: film stock, lens, light, palette, decade. One sentence")] string Look,
    [property: Description("Every person or creature who comes back in more than one shot: age, build, face, hair, exact clothes. All invented")] string Cast,
    [property: Description("The music, as one of these words and nothing else: epic, tense, comic, tender, eerie, heroic")] string Music,
    [property: Description("How the narrator speaks, in a few words")] string Delivery,
    [property: Description("The narrator: deep, warm or bright")] string Narrator,
    [property: Description("The letters of the title: bold, epic, elegant, typed or modern")] string Letters,
    IReadOnlyList<Scene> Scenes);

/// <summary>One shot as it is written.</summary>
public sealed record Scene(
    [property: Description("The picture: who, where, what is happening, framing, lens and light")] string Picture,
    [property: Description("What moves in four seconds, and how the camera moves. One sentence")] string Motion,
    [property: Description("What the narrator says over it, at most nine words. Empty for a shot that needs none")] string Line,
    [property: Description("Words on a black card just before the shot, at most four. Empty for most shots")] string Card);

/// <summary>A file of a film: its name in the film's folder, and the address a browser loads it from.</summary>
public sealed record Made(string Name, string Url);

/// <summary>A shot with what has been made for it.</summary>
/// <param name="IsStill">The video model or the check refused to film it, so it stays a picture and is not sent again.</param>
public sealed record Shot(Scene Scene, Made? Picture = null, Made? Clip = null, Made? Voice = null, double VoiceSeconds = 0, bool IsStill = false);

/// <summary>
/// A trailer with what has been made for it. What the person typed is not part of it: it is used once, for the script, and not kept.
/// </summary>
/// <param name="Id">What a link to the film says: a number nobody can guess, which says nothing about its maker.</param>
/// <param name="IsChecked">Every word, picture and clip in it passed the check, so its link opens for others.</param>
public sealed partial record Film(string Id, Script Script, IReadOnlyList<Shot> Shots, Made? Music = null, bool IsChecked = false)
{
    /// <summary>A film that nobody has opened for this long is deleted.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    // An older film has its maker's folder in front of the id. Newer ids say nothing about the maker
    [GeneratedRegex("^(?:[0-9a-f]{24}-)?[0-9a-f]{32}$")]
    private static partial Regex IdPattern { get; }

    /// <summary>
    /// How long a film may be in the making. The making itself ends within minutes, so what has no <c>film.json</c> after this was cut off, and
    /// its files are deleted.
    /// </summary>
    public static readonly TimeSpan LongestMaking = TimeSpan.FromDays(1);

    /// <summary>The folder of a film, or null for something that is not the id of one, such as a link typed by hand.</summary>
    public static string? FolderOf(string? id) => id != null && IdPattern.IsMatch(id) ? $"made/{id.Replace('-', '/')}" : null;

    /// <summary>How many shots can still be filmed.</summary>
    [JsonIgnore]
    public int Unfilmed => Shots.Count(s => s.Clip == null && !s.IsStill);

    /// <summary>Its maker sees their own film at once. Anybody else only after everything in it passed the check.</summary>
    public bool MayBeOpenedBy(bool isMaker) => isMaker || IsChecked;

    /// <summary>Whether a film that was last opened at <paramref name="opened"/> is old enough to be deleted.</summary>
    public static bool IsOver(DateTimeOffset opened, DateTimeOffset now) => now - opened > Lifetime;

    /// <summary>
    /// Whether a film may still be saved. Its maker may have deleted their data while it was being made, and a save after that would bring it back.
    /// </summary>
    /// <param name="began">When the making began.</param>
    /// <param name="erased">When its maker last deleted their data, or null.</param>
    public static bool MayBeKept(DateTimeOffset began, DateTimeOffset? erased) => erased == null || erased < began;

    /// <summary>Films saved by an earlier version hold the sentence their maker typed, which the app says it doesn't keep.</summary>
    /// <param name="saved">A <c>film.json</c>.</param>
    /// <returns>The file without the sentence and otherwise as it was, or null when it holds none.</returns>
    public static string? WithoutIdea(string saved) => JsonNode.Parse(saved) is JsonObject film && film.Remove("Idea") ? film.ToJsonString() : null;

    /// <summary>A film of the new script, with every picture, clip and voice of the old film that still fits it.</summary>
    public static Film From(string id, Script script, Film? old)
    {
        var sameLook = old != null && old.Script.Look == script.Look && old.Script.Cast == script.Cast;
        var sameVoice = old != null && old.Script.Narrator == script.Narrator && old.Script.Delivery == script.Delivery;

        // A new script has new words, so the film is checked again even when every picture is an old one
        return new Film(id, script, [.. script.Scenes.Select(scene =>
        {
            var drawn = sameLook ? old!.Shots.FirstOrDefault(s => s.Scene.Picture == scene.Picture) : null;
            var spoken = sameVoice ? old!.Shots.FirstOrDefault(s => s.Scene.Line == scene.Line) : null;
            var sameMotion = drawn?.Scene.Motion == scene.Motion;
            return new Shot(scene, drawn?.Picture, sameMotion ? drawn!.Clip : null, spoken?.Voice, spoken?.VoiceSeconds ?? 0, sameMotion && drawn!.IsStill);
        })]);
    }
}

public sealed class ScriptException(string message) : Exception(message);

public static class Scripts
{
    public const int FewestScenes = 5;
    public const int MostScenes = 7;

    /// <summary>Tidies what the writer wrote, and refuses what cannot be cut into a trailer.</summary>
    /// <exception cref="ScriptException">Says to the writer what is wrong.</exception>
    public static Script Check(Script script)
    {
        if (script.Scenes is not { Count: >= FewestScenes and <= MostScenes })
        {
            throw new ScriptException($"A trailer has {FewestScenes} to {MostScenes} shots");
        }

        if (string.IsNullOrWhiteSpace(script.Title))
        {
            throw new ScriptException("The film needs a title");
        }

        if (script.Scenes.FirstOrDefault(s => Words(s.Line) > 12) is { } long_)
        {
            throw new ScriptException($"This line is too long for one shot: {long_.Line}");
        }

        return script with { Scenes = [.. script.Scenes.Select(s => s with { Line = s.Line?.Trim() ?? "", Card = s.Card?.Trim() ?? "" })] };
    }

    /// <summary>Everything in a script that somebody reads, hears or sees drawn, for the check.</summary>
    public static string Told(Script script) => string.Join("\n", new[] { script.Title, script.Tagline, script.Release, script.Cast, script.Look, script.Delivery }
        .Concat(script.Scenes.SelectMany(s => new[] { s.Card, s.Line, s.Picture, s.Motion })).Where(text => !string.IsNullOrWhiteSpace(text)));

    private static int Words(string? line) => line?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length ?? 0;
}
