using System.Text.RegularExpressions;
using System.ComponentModel;
using System.Xml;
using System.Xml.Linq;
using Ikon.Agentic.Live;
using SkiaSharp;
using Svg.Skia;

// Work the voice starts in the background. It is either a document written section by section, or
// something made in versions: a page, a playable 2D game, a 3D scene, or a painting the AI paints
// itself and looks at between passes. The person who asked sees a first version while it is written; the others see
// each version once it passed the check. Before each step the work reads what people said since it began, so a
// correction made while the work runs changes its next step.

public enum DocumentState
{
    Writing,
    Done,
    Stopped,
}

public enum MockupKind
{
    Page,
    Game2D,
    Game3D,
    Painting,
}

/// <param name="SteeredBy">The ids of the messages that steered it while it was being made, in the order they reached the work. Not saved.</param>
/// <param name="WorkId">The live agent's work that makes it.</param>
/// <param name="Kind">Null for a document; the medium of a mockup.</param>
/// <param name="Markdown">A document's text while it is written or revised. It is not checked yet, so only Maker sees it, and it is not saved.</param>
/// <param name="Versions">Every finished version that passed the check, oldest first: Markdown for a document; an HTML page or an SVG painting for a mockup.</param>
/// <param name="Pictures">A painting's versions as PNG, in step with Versions.</param>
/// <param name="Brief">What it was first asked to be, which a revision keeps to.</param>
/// <param name="Notes">Why each version was made and when, in step with Versions.</param>
/// <param name="UserId">Who first asked for it. When they delete their data, the thing is deleted too.</param>
/// <param name="Maker">Who asked for the work that runs on it now: the only person who sees it before it is checked.</param>
public sealed record Document(
    string Id,
    string Title,
    string Markdown,
    DocumentState State,
    IReadOnlyList<string> SteeredBy,
    string? WorkId = null,
    MockupKind? Kind = null,
    IReadOnlyList<string>? Versions = null,
    IReadOnlyList<byte[]>? Pictures = null,
    string Brief = "",
    IReadOnlyList<VersionNote>? Notes = null,
    DateTimeOffset Created = default,
    string? UserId = null,
    string? Maker = null)
{
    // When it last got a version, or when it was started if it has none. Made lists items in this order.
    public DateTimeOffset Changed => Notes is { Count: > 0 } notes ? notes[^1].At : Created;
}

public sealed record VersionNote(string Note, DateTimeOffset At);

public static class MadeLinks
{
    // Longest titles are matched first, so "Launch plan" is not also read as "Plan". When a title was
    // used twice, the newest (last in made) is meant.
    public static IReadOnlyList<string>? NamedIn(string text, IEnumerable<(string Id, string Title)> made)
    {
        var newest = made.Reverse().DistinctBy(m => m.Title.ToLowerInvariant());
        var taken = new List<(int Start, int End)>();
        var found = new List<string>();

        foreach (var (id, title) in newest.Where(m => m.Title.Length >= 3).OrderByDescending(m => m.Title.Length))
        {
            var match = Regex.Match(text, $@"(?<!\w){Regex.Escape(title)}(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            if (match.Success && !taken.Any(t => match.Index < t.End && t.Start < match.Index + match.Length))
            {
                taken.Add((match.Index, match.Index + match.Length));
                found.Add(id);
            }
        }

        return found.Count == 0 ? null : found;
    }
}

public sealed record Outline(
    [property: Description("2 to 5 section headings, in order")] IReadOnlyList<string> Sections);


public partial class AgoraApp
{
    private static readonly LLMModel WorkModel = LLMModel.Claude55Sonnet;

    // How many versions a mockup may go through, and how long a version waits for people to react.
    private const int MaxVersions = 4;
    private static readonly TimeSpan ReactionWindow = TimeSpan.FromSeconds(20);

    // A new painting gets this many passes before it waits for people: the first one, and one more in which the
    // painter looks at its own picture and improves it.
    private const int PainterPasses = 2;
    private const float TallestPainting = 1400;

    [ServerOnly]
    private readonly ReactiveList<Document> _documents = new();

    // The title of everything started, by document id. It is filled when work starts, before the work
    // adds its document, so what the AI says in the same turn can already link to it.
    private readonly List<(string Id, string Title)> _made = [];
    private readonly object _revising = new();

    // What a first version looks like so far, by document id. Not checked, so only the person who asked gets it.
    [ServerOnly]
    private readonly ReactiveDictionary<string, string> _drafts = new();
    private static readonly TimeSpan DraftInterval = TimeSpan.FromSeconds(1);

    // The person the AI is answering: whoever wrote the newest message. What it starts is theirs.
    private string? Asker() => Said.Lines.LastOrDefault(l => l.Kind == LineKind.Person)?.UserId;

    // The stop of each running work, by the work's id
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _workStops = new();

    // Starts work that stops by a token of the room's own. The agent's token also fires when the AI's memory is
    // cleared after somebody deleted their data, and that must not end what other people are having made.
    private LiveWork StartOwnWork(Agent voice, string title, Func<LiveWorkContext, CancellationToken, Task<string>> body) =>
        voice.StartWork(title, async ctx =>
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            _workStops[ctx.Id] = stop;

            using var heard = ctx.Stop.Register(() =>
            {
                if (Volatile.Read(ref _clearingMemory) == 0)
                {
                    stop.Cancel();
                }
            });

            try
            {
                return await body(ctx, stop.Token);
            }
            finally
            {
                _workStops.TryRemove(ctx.Id, out _);
            }
        });

    // Stops one work. After the AI's memory was cleared the agent's own token is spent, so the room's is cancelled too.
    private void StopWork(string workId)
    {
        _voice?.StopWork(workId);

        if (_workStops.TryGetValue(workId, out var stop))
        {
            try
            {
                stop.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The work ended at this moment, so there is nothing left to stop
            }
        }
    }

    private void StopAllWork()
    {
        foreach (var workId in _workStops.Keys.ToList())
        {
            StopWork(workId);
        }
    }

    private static int Running(Agent voice) => voice.Work.Value.Count(w => w.State == LiveWorkState.Running);

    private async Task<string> StartWorkAsync(string title, string brief, string kind)
    {
        if (_voice is not { } voice)
        {
            return "Not started: the room is not ready";
        }

        var turn = TurnNow();

        if (Asker() is not { } user)
        {
            return "Not started: nobody here asked for it";
        }

        // The thing counts as asked for when the person wrote, so a deletion that comes while its title is checked takes it
        var asked = user == turn.For ? turn.Began : Said.Now;

        if (Typed.Line(title, Typed.LongestTitle) is not { } name)
        {
            return "Not started: it needs a title";
        }

        if (await WhyNoVersionAsync(user) is { } enough)
        {
            return $"Not started: {enough}";
        }

        // Everyone sees the title at once, in the list and in the line that says the work started
        if (await Guard.CheckAsync(name) != Fit.Fine)
        {
            return "Not started: that title can't be shown here. Use another one.";
        }

        var from = Said.Head;
        MockupKind? mockup = kind.Trim().ToLowerInvariant() switch
        {
            "page" or "ui" => MockupKind.Page,
            "game2d" => MockupKind.Game2D,
            "game3d" => MockupKind.Game3D,
            "painting" => MockupKind.Painting,
            _ => null,
        };
        // The id is chosen here so the line saying the work started can link to what it makes.
        var id = $"d{Guid.NewGuid():N}"[..17];
        LiveWork work;

        // Counting and starting happen together, so two calls in one turn cannot both take the last place.
        lock (_revising)
        {
            if (Allowance.WhyNotStart(Running(voice)) is { } wait)
            {
                return wait;
            }

            if (IsGoneHere(user, asked))
            {
                return "Not started: the person who asked deleted their data";
            }

            work = StartOwnWork(voice, name, (ctx, stop) => mockup is { } k ? MakeMockupAsync(ctx, stop, id, name, brief, from, k, user, user, asked) : WriteAsync(ctx, stop, id, name, brief, from, user, user, asked));
        }

        lock (_made)
        {
            _made.Add((id, name));
        }

        Said.Add(LineKind.Work, "AI", $"Started {name}", links: [id], about: user, began: asked);
        return $"Started {work.Id}. You will be told when it ends.";
    }

    private string TitleOf(string documentId)
    {
        lock (_made)
        {
            return _made.FirstOrDefault(m => m.Id == documentId).Title ?? "";
        }
    }

    private IReadOnlyList<string>? MadeNamedIn(string text)
    {
        lock (_made)
        {
            return MadeLinks.NamedIn(text, _made);
        }
    }

    // Makes new versions of something already made, on the same item instead of a copy, so people can
    // compare the versions and keep working on one thing.
    // A thing that stopped before any version was finished has nothing to revise, so it is made again
    // from its brief and the change, under the same id.
    private async Task<string> ReviseAsync(string title, string change)
    {
        if (_voice is not { } voice)
        {
            return "Not revised: the room is not ready";
        }

        if (Asker() is not { } user)
        {
            return "Not revised: nobody here asked for it";
        }

        if (await WhyNoVersionAsync(user) is { } enough)
        {
            return $"Not revised: {enough}";
        }

        var from = Said.Head;

        // Checking, claiming and starting happen together, so two revise calls in one turn cannot both start.
        lock (_revising)
        {
            if (FindMade(title) is not { } doc)
            {
                return $"Nothing made is called {title}";
            }

            if (doc.State == DocumentState.Writing)
            {
                return $"{doc.Title} is still being made, and what people say reaches it";
            }

            if (Allowance.WhyNotStart(Running(voice)) is { } wait)
            {
                return wait.Replace("Not started", "Not revised");
            }

            var finished = doc.Versions is { Count: > 0 };
            var brief = $"{doc.Brief}\nThen asked: {change}";
            _documents.ReplaceWhere(d => d.Id == doc.Id, d => d with { State = DocumentState.Writing, Maker = user });

            try
            {
                if (!finished)
                {
                    _documents.RemoveAll(d => d.Id == doc.Id);
                }

                // A thing that is made again stays with the person who first asked for it, with its brief, and goes with their data
                var owner = doc.UserId ?? user;
                StartOwnWork(voice, $"Revise {doc.Title}", (ctx, stop) => (finished, doc.Kind) switch
                {
                    (true, { } kind) => MakeMockupAsync(ctx, stop, doc.Id, doc.Title, doc.Brief, from, kind, user, owner, doc.Created, doc, change),
                    (true, null) => ReviseDocumentAsync(ctx, stop, doc, change, from, user),
                    (false, { } kind) => MakeMockupAsync(ctx, stop, doc.Id, doc.Title, brief, from, kind, user, owner, doc.Created),
                    (false, null) => WriteAsync(ctx, stop, doc.Id, doc.Title, brief, from, user, owner, doc.Created),
                });
            }
            catch
            {
                // The work never started, so the item is put back as it was rather than left Writing.
                if (finished)
                {
                    _documents.ReplaceWhere(d => d.Id == doc.Id, _ => doc);
                }
                else
                {
                    _documents.Add(doc);
                }

                throw;
            }

            Said.Add(LineKind.Work, "AI", $"Revising {doc.Title}", links: [doc.Id], about: doc.UserId);
            return $"Revising {doc.Title}. You will be told when the new version is ready.";
        }
    }

    // The made thing a title or an id names: that id, else the newest with that exact title, else the
    // newest whose title contains it. The id tells apart two things with one title.
    private Document? FindMade(string title) =>
        _documents.FirstOrDefault(d => d.Id == title.Trim())
        ?? _documents.LastOrDefault(d => string.Equals(d.Title, title, StringComparison.OrdinalIgnoreCase))
        ?? _documents.LastOrDefault(d => d.Title.Contains(title, StringComparison.OrdinalIgnoreCase));

    // What Made and the cards show: everything except a thing that stopped before anything was made.
    private List<Document> Shown() =>
        [.. _documents.Where(d => d.State != DocumentState.Stopped || d.Versions is { Count: > 0 })];

    // Puts an earlier version back as the newest one. It adds a version instead of removing the later
    // ones, so a restore can itself be undone by restoring again.
    private (bool Done, string Message) Restore(string title, int number)
    {
        lock (_revising)
        {
            if (FindMade(title) is not { } doc)
            {
                return (false, $"Nothing made is called {title}");
            }

            if (doc.State == DocumentState.Writing)
            {
                return (false, $"{doc.Title} is being made right now. Restore it when that is done");
            }

            if (doc.Versions is not { Count: > 0 } versions || number < 1 || number > versions.Count)
            {
                return (false, $"{doc.Title} has no version {number}");
            }

            var pictures = doc.Kind == MockupKind.Painting ? PicturesFor(doc) : null;
            var note = new VersionNote($"Restored v{number}", Said.Now);
            _documents.ReplaceWhere(d => d.Id == doc.Id, d => d with
            {
                State = DocumentState.Done,
                Markdown = d.Kind is null ? versions[number - 1] : d.Markdown,
                Versions = [.. versions, versions[number - 1]],
                Pictures = pictures is null ? null : [.. pictures, pictures[number - 1]],
                Notes = [.. NotesOf(d), note],
            });
            Said.Add(LineKind.Work, "AI", $"Restored v{number} of {doc.Title} as v{versions.Count + 1}", links: [doc.Id], about: doc.UserId);
            return (true, $"{doc.Title} is back to v{number}, kept as v{versions.Count + 1}.");
        }
    }

    // One note per version. Versions without a note get the item's start time.
    private static List<VersionNote> NotesOf(Document doc)
    {
        var count = doc.Versions?.Count ?? 0;
        var notes = doc.Notes?.Take(count).ToList() ?? [];

        while (notes.Count < count)
        {
            notes.Add(new VersionNote("", doc.Created));
        }

        return notes;
    }

    // A painting's pictures, one per version. Pictures already drawn are reused, and the rest are drawn from their SVG.
    private static List<byte[]> PicturesFor(Document doc)
    {
        var versions = doc.Versions ?? [];
        var pictures = doc.Pictures ?? [];
        return [.. versions.Select((svg, i) => i < pictures.Count ? pictures[i] : Rasterize(svg))];
    }

    // The messages people wrote since the work last looked, marked as steering.
    private List<RoomLine> TakeSteering(ref long heard)
    {
        var said = new List<RoomLine>();
        var lines = Said.Since(heard);

        foreach (var line in lines.Where(l => l.Kind == LineKind.Person && l.ForWork != false))
        {
            said.Add(line);
            Said.Mark(line.Id, ReplyState.Steered);
        }

        heard = lines.Count == 0 ? heard : lines[^1].Seq;
        return said;
    }

    // What the room is told when a version is not shown. The words are the app's own, around a checked title.
    private static string Held(string title, Fit fit) => fit == Fit.Refused
        ? $"A version of {title} didn't pass the check, so it isn't shown."
        : $"A version of {title} couldn't be checked, so it isn't shown. Ask for it again in a moment.";

    // A mockup is made once from the brief, then made again whenever people steer it while it is on
    // screen. The painter also improves a painting between versions, from what it sees in the picture.
    // Every version that passed the check is kept, so people can compare before and after. A revision
    // continues an existing mockup from its newest version.
    /// <param name="payer">Whose day the versions count against: the person who asked for this work.</param>
    /// <param name="owner">Whose thing it is: the person who first asked for it. It goes with their data.</param>
    /// <param name="asked">When the owner asked for it.</param>
    private async Task<string> MakeMockupAsync(LiveWorkContext ctx, CancellationToken stop, string id, string title, string brief, long from, MockupKind kind, string payer, string owner, DateTimeOffset asked, Document? existing = null, string? change = null)
    {
        // The made thing keeps the ids of the messages that steered it, and their words are read from the room each
        // time, so the words of a person who deleted their data meanwhile are not used again.
        List<string> steeredBefore = existing is null ? [] : [.. existing.SteeredBy];
        List<string> steeredNow = [];
        var heard = from;
        List<string> versions = existing?.Versions is { } had ? [.. had] : [];
        List<byte[]> pictures = existing is { Kind: MockupKind.Painting } ? [.. PicturesFor(existing)] : [];
        List<VersionNote> notes = existing is null ? [] : NotesOf(existing);
        var start = versions.Count;
        string? ended = null;
        var endedAbout = owner;

        List<string> Steered() =>
        [
            .. Notes.Words(steeredBefore, Said.Lines),
            .. change is null ? (string[])[] : [$"Revision asked: {change}"],
            .. Notes.Words(steeredNow, Said.Lines),
        ];

        if (existing is null)
        {
            _documents.Add(new Document(id, title, "", DocumentState.Writing, [], ctx.Id, kind, [], kind == MockupKind.Painting ? [] : null, brief, [], asked, owner, payer));

            // The owner deleted their data between asking and now
            if (IsGoneHere(owner, asked))
            {
                _documents.RemoveAll(d => d.Id == id);
                return $"\"{title}\" was not made: the person who asked for it deleted their data.";
            }
        }
        else
        {
            _documents.ReplaceWhere(d => d.Id == id, d => d with { State = DocumentState.Writing, WorkId = ctx.Id, Maker = payer });
        }

        try
        {
            for (var round = 0; round <= MaxVersions && ended is null; round++)
            {
                var fresh = TakeSteering(ref heard);
                var selfPass = kind == MockupKind.Painting && existing is null && round < PainterPasses;

                // After the last version only something people said makes one more
                if (round == MaxVersions && fresh.Count == 0)
                {
                    break;
                }

                if (round > 0 && round < MaxVersions && fresh.Count == 0 && !selfPass)
                {
                    // Give people a moment to react to the version on screen before finishing.
                    ctx.Report($"v{versions.Count} ready");
                    await Task.Delay(ReactionWindow, Said.Time, stop);
                    fresh = TakeSteering(ref heard);

                    if (fresh.Count == 0)
                    {
                        break;
                    }
                }

                if (await TakeAsync(payer, Use.Version) is { } enough)
                {
                    // The line names the person whose day is used up, so it goes with that person's data
                    (ended, endedAbout) = ($"{NameOf(payer)} {enough}", payer);
                    break;
                }

                steeredNow.AddRange(fresh.Select(l => l.Id));
                var steered = Steered();
                ctx.Report(kind == MockupKind.Painting && versions.Count > 0 ? $"Looking at v{versions.Count}, painting v{versions.Count + 1}" : $"Making v{versions.Count + 1}");
                var steering = steered.Count == 0 ? "" : $"What the people said about it, in order; the latest wins:\n{string.Join("\n", steered)}\n";
                var fit = await AddVersionAsync(id, kind, title, brief, steering, versions, pictures, stop);

                if (fit != Fit.Fine)
                {
                    ended = Held(title, fit);
                    break;
                }

                notes.Add(new VersionNote(round == 0 && change is not null ? Notes.Revised
                    : fresh.Count > 0 ? Notes.Followed(fresh.Count)
                    : round > 0 ? Notes.Painter
                    : Notes.Made, Said.Now));

                _documents.ReplaceWhere(d => d.Id == id, d => d with
                {
                    Versions = [.. versions],
                    Pictures = kind == MockupKind.Painting ? [.. pictures] : null,
                    Notes = [.. notes],
                    SteeredBy = [.. steeredBefore, .. steeredNow],
                });
            }

            if (ended is not null)
            {
                Said.Add(LineKind.Work, "AI", ended, links: versions.Count > 0 ? [id] : null, about: endedAbout, began: endedAbout == owner ? asked : null);
            }

            _documents.ReplaceWhere(d => d.Id == id, d => d with { State = versions.Count > 0 ? DocumentState.Done : DocumentState.Stopped, Maker = null });
            return $"\"{title}\" now has {versions.Count} version(s), {versions.Count - start} new.{(ended is null ? "" : $" It ended early: {ended}")}{(Steered() is { Count: > 0 } followed ? $" It followed: {string.Join(" | ", followed)}." : "")} It is under Made, where people can switch between versions.";
        }
        catch
        {
            // The live agent tells the voice that the work stopped or failed. A new mockup is marked
            // Stopped. A revision keeps every version it finished, so the mockup stays Done.
            _documents.ReplaceWhere(d => d.Id == id, d => d with
            {
                State = existing is null ? DocumentState.Stopped : DocumentState.Done,
                Versions = [.. versions],
                Pictures = kind == MockupKind.Painting ? [.. pictures] : null,
                Notes = [.. notes],
                Maker = null,
            });
            throw;
        }
    }

    // Makes the next version and adds it only when it passed the check. Until then nobody but the person who asked saw it.
    private async Task<Fit> AddVersionAsync(string id, MockupKind kind, string title, string brief, string steering, List<string> versions, List<byte[]> pictures, CancellationToken ct)
    {
        var previous = versions.LastOrDefault();

        if (kind == MockupKind.Painting)
        {
            var (svg, png) = await PaintAsync(id, title, brief, steering, previous, pictures.LastOrDefault(), ct);
            // People only ever get the picture the server drew, so that picture is checked, by the moderation model and
            // by a language model that looks at it, with the words written in the painting. One that could not be drawn shows nothing.
            var seen = await Guard.CheckAsync(Guard.Painted(svg), png.Length > 0 ? [new Picture(png, "image/png")] : null);

            if (seen == Fit.Fine)
            {
                versions.Add(svg);
                pictures.Add(png);
            }

            return seen;
        }

        // The page is kept as the frame gets it: without what could contact another computer. The pictures it carries
        // are checked as pictures, and the ones that could not be checked are not in it any more.
        var page = MadePage.Clean(await MakePageAsync(id, kind, title, brief, steering, previous, ct), Rasterize);
        var fit = await Guard.CheckAsync(Guard.Page(page.Html), page.Pictures);

        if (fit == Fit.Fine)
        {
            versions.Add(page.Html);
        }

        return fit;
    }

    private async Task<string> MakePageAsync(string id, MockupKind kind, string title, string brief, string steering, string? previous, CancellationToken ct)
    {
        var medium = kind switch
        {
            MockupKind.Page => """
              A finished page or screen: realistic content, one clear visual direction, good type and spacing, and controls that work (typing, sending, selecting, filtering). Put the styles in the head, then the visible content in reading order, and the script last. Everything must be visible without the script. Draw pictures with inline SVG or CSS. It must work on a phone and on a wide screen.
              """,
            MockupKind.Game3D => """
              A playable 3D game or scene with three.js. In one <script type="module">, write `import * as THREE from 'three';` and, if you want it, `import { OrbitControls } from 'three/addons/controls/OrbitControls.js';`. Those two are already there: write no import map and no address for them, and import nothing else. Build every model from three.js geometry and materials (no model or texture files): lights, soft shadows, a sky or fog, a camera that follows or orbits. Controls with keyboard, mouse and touch; a start screen, a goal, a score or a state, and a restart.
              """,
            _ => """
              A playable 2D game in a <canvas> (2D context or WebGL), drawn with code: no image files. Controls with keyboard and touch; a start screen, a goal, a score, and a restart. Smooth motion with requestAnimationFrame, juicy feedback (particles, easing, screen shake) where it helps.
              """,
        };

        var page = await WriteInViewAsync(previous is null ? id : null, ["<!doctype", "<html"], new LLMContext(), pass =>
        {
            pass.MaxOutputTokens = Allowance.VersionTokens;
            // With more effort, the model thinks about a game for minutes before the first line people can watch
            pass.ReasoningEffort = ReasoningEffort.Low;
            pass.Command = $"""
                Make "{title}" as one self-contained HTML page that runs in a sandboxed frame that is between 360 and 1100 pixels wide, and fits it.
                {medium}
                The frame has no network at all: no files, fonts, pictures or scripts from an address, no requests, no links to other sites, no forms that are sent, no new windows. Anything like that fails. Keep the code compact, under 600 lines.
                Brief: {brief}
                {steering}
                {(previous is null ? "" : $"The current version, to revise rather than start over:\n{previous}\n")}
                The discussion it comes from:
                {Said.Transcript(12)}

                Answer with the HTML page only, starting with <!doctype html>.
                """;
        }, ct);

        return Whole(ExtractBetween(page, ["<!doctype", "<html"], "</html>"), "</html>");
    }


    // Runs one long answer and shows it as it is written. A revision passes no id, because its last
    // finished version stays on screen until the next one is done.
    private async Task<string> WriteInViewAsync(string? id, string[] starts, LLMContext context, Action<EmergePass<string>> configure, CancellationToken ct)
    {
        var written = new StringBuilder();
        var shownAt = DateTimeOffset.MinValue;

        try
        {
            await foreach (var step in Emerge.Run<string>(WorkModel, context, configure, ct).WithCancellation(ct))
            {
                switch (step)
                {
                    case ModelText<string> text:
                        written.Append(text.Text);

                        if (id is not null && Said.Now - shownAt >= DraftInterval)
                        {
                            shownAt = Said.Now;
                            var soFar = written.ToString();
                            var start = starts.Select(s => soFar.IndexOf(s, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();

                            // The head of a page and the definitions of a painting are long and show nothing
                            if (start >= 0 && (soFar.Contains("</defs>", StringComparison.OrdinalIgnoreCase) || soFar.Contains("<body", StringComparison.OrdinalIgnoreCase)))
                            {
                                // A draft runs nothing, but a browser would still follow a hint in it to another computer
                                _drafts[id] = MadePage.Clean(soFar[start..], keepPictures: false).Html;
                            }
                        }

                        break;

                    // What was streamed before a retry belongs to an abandoned answer
                    case Retry<string>:
                        written.Clear();
                        break;

                    case Stopped<string> stopped:
                        throw new InvalidOperationException(stopped.Reason ?? "The AI stopped before it was done");

                    case Completed<string> done:
                        return done.Result ?? throw new InvalidOperationException("The AI gave no answer");
                }
            }
        }
        finally
        {
            if (id is not null)
            {
                _drafts.Remove(id);
            }
        }

        throw new InvalidOperationException("The AI gave no answer");
    }

    // The painter paints in SVG, then looks at the rendered picture and paints the next pass. It does
    // not use an image diffusion model.
    private async Task<(string Svg, byte[] Png)> PaintAsync(string id, string title, string brief, string steering, string? previous, byte[]? seen, CancellationToken ct)
    {
        var context = new LLMContext();

        if (seen is { Length: > 0 })
        {
            context = context.Add(new MessageBlock(MessageBlockRole.User, [
                new TextPart("This is your previous pass, as it renders. Step back and look at it critically: composition, values, colour harmony, edges, depth, what draws the eye, what is muddy or flat."),
                new ImagePart(seen, "image/png"),
            ]));
        }

        var svg = await WriteInViewAsync(previous is null ? id : null, ["<svg"], context, pass =>
        {
            pass.MaxOutputTokens = Allowance.VersionTokens;
            pass.SystemPrompt = """
                You are a painter who paints by hand in SVG. The canvas is viewBox="0 0 1000 700".
                Paint, don't illustrate: build the picture in layers, from a toned ground and big masses of value to forms and edges and a few accents. Use many paths with varied, organic shapes; linear and radial gradients; opacity; filters such as feGaussianBlur for soft edges and atmosphere and feTurbulence with feDisplacementMap for texture and brushwork. No text, no external images.
                """;
            pass.Command = $"""
                Paint "{title}".
                Brief: {brief}
                {steering}
                {(previous is null ? "Start the painting." : $"Your previous pass as SVG, to keep and improve rather than start over:\n{previous}\n\nFix what is weakest first, then refine.")}

                Answer with the SVG only, starting with <svg.
                """;
        }, ct);

        var painted = Whole(ExtractBetween(svg, ["<svg"], "</svg>"), "</svg>");
        return (painted, Rasterize(painted));
    }

    // url(...) to anything but a part of the same painting
    [GeneratedRegex("""url\(\s*["']?\s*(?!["'#\s])""", RegexOptions.IgnoreCase)]
    private static partial Regex LinkOut();

    /// <summary>Draws a painting 1000 pixels wide, or lower and narrower when it is very tall. Empty when there is nothing to draw.</summary>
    internal static byte[] Rasterize(string svg)
    {
        using var image = new SKSvg();
        using var stream = new MemoryStream();

        try
        {
            // People in the room steer what is painted, and this server must not fetch what a painting links to
            var painting = XDocument.Parse(svg);
            painting.DocumentType?.Remove();
            painting.Descendants().Attributes().Where(a => a.Name.LocalName == "href" && !a.Value.TrimStart().StartsWith('#') || LinkOut().IsMatch(a.Value)).ToList().ForEach(a => a.Remove());
            painting.Descendants().Where(e => e.Name.LocalName == "style" && LinkOut().IsMatch(e.Value)).ToList().ForEach(e => e.Remove());
            painting.Save(stream);
        }
        catch (XmlException e)
        {
            Log.Instance.Warning($"A painting is not valid SVG, so it has no picture: {e.GetType().Name}");
            return [];
        }

        stream.Position = 0;

        if (image.Load(stream) is not { } picture || !(picture.CullRect.Width > 0) || !(picture.CullRect.Height > 0))
        {
            return [];
        }

        var scale = Math.Min(1000f / picture.CullRect.Width, TallestPainting / picture.CullRect.Height);
        using var surface = SKSurface.Create(new SKImageInfo((int)MathF.Ceiling(picture.CullRect.Width * scale), (int)MathF.Ceiling(picture.CullRect.Height * scale)));

        if (surface is null)
        {
            return [];
        }

        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Scale(scale);
        surface.Canvas.DrawPicture(picture);
        using var snapshot = surface.Snapshot();
        using var data = snapshot.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    /// <summary>An answer that was cut off before its end is half a page with half a script, so it is not kept as a version.</summary>
    /// <exception cref="InvalidOperationException">The answer does not reach its end.</exception>
    internal static string Whole(string made, string end) =>
        made.EndsWith(end, StringComparison.OrdinalIgnoreCase) ? made : throw new InvalidOperationException("The AI ran out of room before it was finished. Ask for something smaller");

    private static string ExtractBetween(string text, string[] starts, string end)
    {
        var start = starts.Select(s => text.IndexOf(s, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
        var stop = text.LastIndexOf(end, StringComparison.OrdinalIgnoreCase);
        return start >= 0 && stop > start ? text[start..(stop + end.Length)] : text.Trim();
    }

    /// <param name="payer">Whose day the text counts against: the person who asked for it.</param>
    /// <param name="owner">Whose text it is: the person who first asked for it. It goes with their data.</param>
    /// <param name="asked">When the owner asked for it.</param>
    private async Task<string> WriteAsync(LiveWorkContext ctx, CancellationToken stop, string id, string title, string brief, long from, string payer, string owner, DateTimeOffset asked)
    {
        // Their words are read from the room each time, so a deleted message is not used again
        var steeredBy = new List<string>();
        var heard = from;
        _documents.Add(new Document(id, title, "", DocumentState.Writing, [], ctx.Id, Brief: brief, Notes: [], Created: asked, UserId: owner, Maker: payer));

        if (IsGoneHere(owner, asked))
        {
            _documents.RemoveAll(d => d.Id == id);
            return $"\"{title}\" was not written: the person who asked for it deleted their data.";
        }

        try
        {
            if (await TakeAsync(payer, Use.Version) is { } enough)
            {
                return EndUnwritten(id, title, $"{NameOf(payer)} {enough}", payer, null);
            }

            ctx.Report("Planning");
            var outline = await Emerge.Run<Outline>(WorkModel, pass =>
            {
                pass.Command = $"""
                    Plan a short document titled "{title}".
                    Brief: {brief}
                    The discussion it comes from:
                    {Said.Transcript(20)}
                    """;
            }, stop);

            var sections = outline.Sections?.Where(s => !string.IsNullOrWhiteSpace(s)).Take(5).ToList() is { Count: > 0 } found ? found : [title];
            var written = "";

            for (var i = 0; i < sections.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                Steer(TakeSteering(ref heard));
                var steered = Steered();
                // The headings are the AI's own words and not checked yet, so the progress line names no heading
                ctx.Report($"Writing part {i + 1} of {sections.Count}");
                var section = sections[i];
                var text = await Emerge.Run<string>(WorkModel, pass =>
                {
                    pass.Command = $"""
                        You are writing the document "{title}", section {i + 1} of {sections.Count}: "{section}".
                        Brief: {brief}
                        {(steered.Count == 0 ? "" : $"The people steered the work while you wrote. Follow it; it overrides the brief:\n{string.Join("\n", steered)}\n")}
                        Written so far:
                        {(written.Length == 0 ? "(nothing yet)" : written)}

                        Write only this section's body in Markdown: plain, specific, at most 160 words. No heading.
                        """;
                }, stop);

                written += $"## {section}\n\n{text.Trim()}\n\n";
                _documents.ReplaceWhere(d => d.Id == id, d => d with { Markdown = written, SteeredBy = [.. steeredBy] });
            }

            if (TakeSteering(ref heard) is { Count: > 0 } late)
            {
                Steer(late);
                var steered = Steered();
                ctx.Report("Adding the latest comments");
                var revised = await Emerge.Run<string>(WorkModel, pass =>
                {
                    pass.Command = $"""
                        Revise the document "{title}" so it follows what the people said while it was written; the latest wins:
                        {string.Join("\n", steered)}

                        The document:
                        {written}

                        Answer with the whole revised document in Markdown, same sections, same length.
                        """;
                }, stop);
                written = revised.Trim();
                _documents.ReplaceWhere(d => d.Id == id, d => d with { Markdown = written, SteeredBy = [.. steeredBy] });
            }

            ctx.Report("Checking");

            if (await Guard.CheckAsync(Guard.Pieces(written)) is var fit && fit != Fit.Fine)
            {
                return EndUnwritten(id, title, Held(title, fit), owner, asked);
            }

            _documents.ReplaceWhere(d => d.Id == id, d => d with { State = DocumentState.Done, Markdown = written, Versions = [written], Notes = [new VersionNote(steeredBy.Count > 0 ? Notes.Followed(steeredBy.Count) : Notes.Written, Said.Now)], Maker = null });
            return $"Wrote \"{title}\" in {sections.Count} sections.{(Steered() is { Count: > 0 } followed ? $" It followed what people said while it was written: {string.Join(" | ", followed)}." : "")} It opens under Made.";
        }
        catch
        {
            // The live agent tells the voice that the work stopped or failed. What was written so far was never
            // checked, so it is dropped and the document is only marked Stopped.
            _documents.ReplaceWhere(d => d.Id == id, d => d with { State = DocumentState.Stopped, Markdown = "", Maker = null });
            throw;
        }

        void Steer(List<RoomLine> lines) => steeredBy.AddRange(lines.Select(l => l.Id));

        IReadOnlyList<string> Steered() => Notes.Words(steeredBy, Said.Lines);
    }

    // A text that never got a version: nothing of it stays, and the room is told why in the app's own words.
    /// <param name="about">The person the line names or whose text it was. The line goes with their data.</param>
    private string EndUnwritten(string id, string title, string why, string about, DateTimeOffset? began)
    {
        _documents.ReplaceWhere(d => d.Id == id, d => d with { State = DocumentState.Stopped, Markdown = "", Maker = null });
        Said.Add(LineKind.Work, "AI", why, about: about, began: began);
        return $"\"{title}\" was not written: {why}";
    }

    // A document's next version: the whole text rewritten for the change, then once more if people
    // steered it meanwhile. The earlier versions stay, so people can compare.
    private async Task<string> ReviseDocumentAsync(LiveWorkContext ctx, CancellationToken stop, Document doc, string change, long from, string payer)
    {
        var heard = from;
        List<string> drafts = doc.Versions is { Count: > 0 } had ? [.. had] : [doc.Markdown];
        // Their words are read from the room each time, so a deleted message is not used again
        var askedBy = new List<string>();
        var about = doc.UserId;

        List<string> Asked() => [$"Revision asked: {change}", .. Notes.Words(askedBy, Said.Lines)];
        var written = drafts[^1];
        _documents.ReplaceWhere(d => d.Id == doc.Id, d => d with { WorkId = ctx.Id, Markdown = written, Maker = payer });

        try
        {
            string? ended = null;

            if (await TakeAsync(payer, Use.Version) is { } enough)
            {
                // The line names the person whose day is used up, so it goes with that person's data
                (ended, about) = ($"{NameOf(payer)} {enough}", payer);
            }

            for (var pass = 0; pass < 3 && ended is null; pass++)
            {
                var fresh = TakeSteering(ref heard);

                if (pass > 0 && fresh.Count == 0)
                {
                    break;
                }

                askedBy.AddRange(fresh.Select(l => l.Id));
                var asked = Asked();
                ctx.Report(pass == 0 ? $"Writing v{drafts.Count + 1}" : "Adding the latest comments");
                var current = written;
                var revised = await Emerge.Run<string>(WorkModel, run =>
                {
                    run.Command = $"""
                        Revise the document "{doc.Title}".
                        It was first written for: {doc.Brief}
                        What to change, in order; the latest wins:
                        {string.Join("\n", asked)}

                        The current version:
                        {current}

                        Answer with the whole revised document in Markdown. Change what was asked and keep the rest as it is.
                        """;
                }, stop);
                written = revised.Trim();
                _documents.ReplaceWhere(d => d.Id == doc.Id, d => d with { Markdown = written });
            }

            if (ended is null && await Guard.CheckAsync(Guard.Pieces(written)) is var fit && fit != Fit.Fine)
            {
                ended = Held(doc.Title, fit);
            }

            if (ended is not null)
            {
                _documents.ReplaceWhere(d => d.Id == doc.Id, d => d with { State = DocumentState.Done, Markdown = drafts[^1], Maker = null });
                Said.Add(LineKind.Work, "AI", ended, links: [doc.Id], about: about);
                return $"\"{doc.Title}\" was not revised: {ended}";
            }

            _documents.ReplaceWhere(d => d.Id == doc.Id, d => d with
            {
                State = DocumentState.Done,
                Versions = [.. drafts, written],
                Notes = [.. NotesOf(doc), new VersionNote(Notes.Revised, Said.Now)],
                SteeredBy = [.. d.SteeredBy, .. askedBy],
                Maker = null,
            });
            return $"\"{doc.Title}\" now has {drafts.Count + 1} versions. The new one followed: {string.Join(" | ", Asked())}. It is under Made, where people can switch between versions.";
        }
        catch
        {
            // The live agent tells the voice that the revision stopped or failed. The finished versions
            // are untouched, so the document is shown as it was.
            _documents.ReplaceWhere(d => d.Id == doc.Id, d => d with { State = DocumentState.Done, Markdown = drafts[^1], Maker = null });
            throw;
        }
    }
}
