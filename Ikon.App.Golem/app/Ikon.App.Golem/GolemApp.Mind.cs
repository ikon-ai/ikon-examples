/// <summary>The two AIs: one models the clay, the other plays the figure.</summary>
public partial class GolemApp
{
    private const int LongestWish = 600;

    [Description("A clay figure")]
    public sealed class Modelled
    {
        // The clay comes first, because it is seen while the rest is still being written
        [Description("The figure's own name, one to three words, in the person's language")]
        public string Name { get; set; } = "";

        [Description("Colour of the paper behind the figure, #rrggbb: muted, and different from the figure's own colours, so that it stands out")]
        public string Paper { get; set; } = "";

        [Description("The face line")]
        public string Face { get; set; } = "";

        [Description("The lumps, one line each")]
        public List<string> Parts { get; set; } = [];

        [Description("Who the figure is, for the actor who plays it: temper, way of talking, what it wants, what it fears, a secret. At most 60 words")]
        public string Nature { get; set; } = "";

        [Description("The voice that fits best")]
        public Voice Voice { get; set; }

        [Description("Directions for the voice: age, sound, accent, pace, mood. At most 20 words, such as \"Tiny and squeaky, talks far too fast, always out of breath\"")]
        public string VoiceHow { get; set; } = "";

        [Description("The figure's first words when it wakes up, in character and in the person's language. At most 20 words")]
        public string Greeting { get; set; } = "";
    }

    public sealed class Remodelled
    {
        [Description("Names of lumps to take out")]
        public List<string> Remove { get; set; } = [];

        [Description("Lines of new and different lumps")]
        public List<string> Parts { get; set; } = [];

        [Description("The new face line, or empty when the face stays")]
        public string Face { get; set; } = "";

        [Description("The new colour of the paper, or empty")]
        public string Paper { get; set; } = "";
    }

    public sealed class Reply
    {
        [Description("What it feels now")]
        public Mood Mood { get; set; }

        [Description("What it does while it talks")]
        public Gesture Gesture { get; set; }

        [Description("What it says: one or two short sentences, only words that are spoken, never sounds or actions between stars")]
        public string Say { get; set; } = "";

        [Description("Empty, unless the person asks for a change in how the figure looks, wears or holds: then that change, in plain words for the sculptor, such as \"give him a red bow tie\"")]
        public string Change { get; set; } = "";
    }

    /// <summary>What the person types or says. Raw clay becomes a figure, and a figure answers.</summary>
    private async Task HearAsync(string words)
    {
        words = words.Trim();

        if (words.Length == 0 || _making.Value || _thinking.Value)
        {
            return;
        }

        words = words.Length > LongestWish ? words[..LongestWish] : words;

        if (_figure.Value.Id.Length == 0)
        {
            await MakeAsync(words, null);
            return;
        }

        var (client, figure) = (ReactiveScope.ClientId, _figure.Value);

        if (_visiting.Value is { } key && !await _keeper.IsLinkedAsync(key))
        {
            Open(Figure.Raw);
            throw new UserException(Keeper.Gone);
        }

        await UseAsync(Use.Talk);
        Hush();
        _problem.Value = null;
        _note.Value = null;
        _thinking.Value = true;

        // AnswerAsync catches what goes wrong itself
        _ = Task.Run(() => AnswerAsync(client, figure, words));
    }

    private string? WhyNotMake() => _figures.Value.Count >= Keeper.Most ? $"The shelf holds {Keeper.Most} figures. Remove one first." : null;

    /// <param name="picture">A photo or a drawing to work from, as JPEG.</param>
    private async Task MakeAsync(string words, byte[]? picture)
    {
        if (WhyNotMake() is { } reason)
        {
            throw new UserException(reason);
        }

        if (_making.Value)
        {
            return;
        }

        await UseAsync(Use.Make);
        var (client, begun) = (ReactiveScope.ClientId, _keeper.Now);
        Hush();
        _problem.Value = null;
        _note.Value = null;
        _said.Value = "";
        _making.Value = true;

        // ModelAsync catches what goes wrong itself
        _ = Task.Run(() => ModelAsync(client, words, picture, begun));
    }

    private async Task ModelAsync(int client, string words, byte[]? picture, DateTimeOffset begun)
    {
        var id = Guid.NewGuid().ToString("N")[..12];

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(2), "modelling a figure");

            if (!await Guard.MayBeAskedAsync(words, picture))
            {
                _note.SetFor(client, "Golem doesn't model that. Try somebody else.");
                return;
            }

            var clock = Stopwatch.StartNew();
            var (written, shown, first) = (new StringBuilder(), 0, 0.0);
            Modelled? made = null;

            await foreach (var happened in Emerge.Run<Modelled>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = Sculpting.Guide;
                pass.Command = words.Length > 0 ? $"Model this: {words}" : "Bring what is in the picture to life.";
                pass.ReasoningEffort = ReasoningEffort.Low;

                if (picture != null)
                {
                    pass.Attach(picture, "image/jpeg");
                }
            }))
            {
                if (happened is ModelText<Modelled> text)
                {
                    written.Append(text.Text);
                    var draft = Draft.Of(written.ToString());

                    if (draft.Lines.Count > shown)
                    {
                        first = shown == 0 ? clock.Elapsed.TotalSeconds : first;
                        shown = draft.Lines.Count;
                        // The face waits for the head it sits on
                        var face = draft.Lines.Any(l => l.Contains(" head ", StringComparison.Ordinal)) ? draft.Face : "";
                        _figure.SetFor(client, Figure.Raw with { Name = draft.Name, Paper = draft.Paper, Face = face, Parts = draft.Lines });
                    }
                }
                else if (happened is Completed<Modelled> { HasResult: true } done)
                {
                    made = done.Result;
                }
            }

            Log.Instance.Debug($"The AI wrote {written.Length} characters for figure {id}");

            if (made == null || Clay.ReadAll(made.Parts).Count < 3 || Clay.ReadFace(made.Face) == null)
            {
                Log.Instance.Error($"Figure {id} of user {UserId} could not be modelled: there was no whole figure in the {written.Length} characters of the answer");
                _problem.SetFor(client, "The clay fell over. Try again.");
                return;
            }

            var figure = new Figure(id, made.Name.Trim(), words, made.Nature, made.Voice, made.VoiceHow, made.Greeting.Trim(), made.Paper, made.Face,
                [.. made.Parts.Where(p => Clay.Read(p) != null).Take(Clay.Most)], "", [new Line(Speaker.Figure, made.Greeting.Trim())]);
            Log.Instance.Info($"Modelled figure {id} for user {UserId} in {clock.Elapsed.TotalSeconds:0.0} s, the first lump after {first:0.0} s: {figure.Parts.Count} lumps, {made.Parts.Count - figure.Parts.Count} unreadable");

            if (!await AddAsync(client, figure, begun))
            {
                // The shelf filled up from another window, or the person deleted their data while the figure was modelled
                _figure.SetFor(client, Figure.Raw);
                return;
            }

            _making.SetFor(client, false);
            Play(client, Mood.Surprised, Gesture.Wave);
            Speak(client, figure, figure.Greeting);
        }
        catch (Exception e)
        {
            // Only the kind of failure: the text of one from an AI service could hold what the person typed
            Log.Instance.Error($"Figure {id} of user {UserId} could not be modelled: {e.GetType().Name}");
            _problem.SetFor(client, "The clay fell over. Try again.");
        }
        finally
        {
            if (_figure.ValueFor(client).Id.Length == 0)
            {
                // What was on the table was a draft
                _figure.SetFor(client, Figure.Raw);
            }

            _making.SetFor(client, false);
        }
    }

    private async Task AnswerAsync(int client, Figure figure, string words)
    {
        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(2), "answering for a figure");
            var clock = Stopwatch.StartNew();
            var isOwn = IsMine(figure);
            var talk = string.Join("\n", figure.Talk.Select(l => $"{(l.By == Speaker.Figure ? figure.Name : "Person")}: {l.Words}"));

            var reply = await Emerge.Run<Reply>(LLMModel.Grok420NonReasoning, pass =>
            {
                pass.SystemPrompt = Acting.Role(figure, isOwn);
                pass.Command = $"The talk so far:\n{talk}\n\nPerson: {words}";
            }).AsTask();

            Log.Instance.Info($"Figure {figure.Id} of user {UserId} answered in {clock.Elapsed.TotalSeconds:0.0} s");

            if (Acting.Secrets(figure).Any(secret => Sharing.Repeats(reply.Say, secret)))
            {
                (reply.Say, reply.Mood, reply.Gesture, reply.Change) = (Acting.Sealed, Mood.Sly, Gesture.Shake, "");
            }

            if (await KeepAsync(client, figure.Id, newest => newest.Heard(Speaker.Person, words).Heard(Speaker.Figure, reply.Say)) is not { } heard || _figure.ValueFor(client).Id != heard.Id)
            {
                return;
            }

            figure = heard;

            Play(client, reply.Mood, reply.Gesture);
            Speak(client, figure, reply.Say);

            if (reply.Change.Trim().Length > 0)
            {
                await RemodelAsync(client, figure, reply.Change);
            }
        }
        catch (Exception e) when (e is LLMRefusedException || (e is NonRetryableLLMException && e.Message.Contains("403 (Forbidden)", StringComparison.Ordinal)))
        {
            // The model's own filter turned the message down, which xAI answers with 403 and no status on the exception. The figure turns it down too, and the talk goes on
            Log.Instance.Warning($"The model refused to answer for figure {figure.Id} of user {UserId}: {e.GetType().Name}");

            if (_figure.ValueFor(client).Id == figure.Id)
            {
                Play(client, Mood.Sly, Gesture.Shake);
                Speak(client, figure, Acting.Sealed);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Figure {figure.Id} of user {UserId} could not answer: {e.GetType().Name}");
            _problem.SetFor(client, "That didn't work. Try again.");
        }
        finally
        {
            _thinking.SetFor(client, false);
        }
    }

    private async Task RemodelAsync(int client, Figure figure, string change)
    {
        var clock = Stopwatch.StartNew();

        var made = await Emerge.Run<Remodelled>(LLMModel.Gemini38Flash, pass =>
        {
            pass.SystemPrompt = $"{Sculpting.Guide}\n\n{Sculpting.Change}";
            pass.Command = $"The figure: {figure.Name}. {figure.Asked}\n\nLumps:\n{string.Join("\n", figure.Parts)}\n\nFace: {figure.Face}\n\nThe change: {change}";
            pass.ReasoningEffort = ReasoningEffort.Low;
        }).AsTask();

        // The sculptor took a while, so the change goes onto the figure as it is by now
        await KeepAsync(client, figure.Id, newest => newest with
        {
            Parts = Clay.Change(newest.Parts, made.Parts, made.Remove),
            Face = Clay.ReadFace(made.Face) != null ? made.Face : newest.Face,
            Paper = Clay.Paper(made.Paper) ?? newest.Paper,
            IsPictureOld = true,
        });
        Log.Instance.Info($"Changed figure {figure.Id} of user {UserId} in {clock.Elapsed.TotalSeconds:0.0} s");
    }
}
