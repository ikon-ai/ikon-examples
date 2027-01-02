/// <summary>A set from its first frame to its review.</summary>
public partial class GoodFormApp
{
    /// <summary>A page sends about 15 frames a second. More than this many in one second are dropped.</summary>
    private const int MostFramesASecond = 45;

    /// <summary>The frames of a sample travel at this rate, and the page fills in between them.</summary>
    private const int SampleFps = 15;

    /// <summary>A replay holds at most this many frames. A longer rep is shown without its beginning.</summary>
    private const int MostClipFrames = 240;

    private static readonly ConcurrentDictionary<string, string> SampleTracks = new();

    /// <summary>Plays a sample: over and over on the first screen, or once to its review.</summary>
    /// <param name="no">The state the page was in when this was asked for.</param>
    private void StartSample(Session session, Sample sample, bool isLoop, int no)
    {
        lock (session.Gate)
        {
            if (session.No != no)
            {
                return;
            }

            Begin(session, sample.Movement, isLoop ? Stage.Home : Stage.Set);
            session.Sample = sample;
        }

        _track.SetFor(session.Client, SampleTracks.GetOrAdd(sample.Id, _ =>
        {
            var frames = Samples.Frames(sample);
            return Convert.ToBase64String(Track.Encode([.. frames.Where((_, i) => i % (int)(Figure.Fps / SampleFps) == 0)]));
        }));
        Audio.Stop(MediaTargets.To(session.Client), VoiceSlot);
        Show(session);
    }

    /// <summary>The first screen plays its sample once more. The page stays in the state it is in, so that a press made a moment before still counts.</summary>
    private void Replay(Session session, int no)
    {
        lock (session.Gate)
        {
            if (session.No != no || session.Stage != Stage.Home)
            {
                return;
            }

            session.Engine = new Engine(session.Movement);
            session.Coach = new Coach(session.Movement);
            session.Reps.Clear();
            session.Cue = null;
        }

        Show(session);
    }

    /// <summary>Starts a set that the page's camera watches.</summary>
    private void StartLive(Session session, Movement movement, int no)
    {
        lock (session.Gate)
        {
            if (session.No != no)
            {
                return;
            }

            if (!session.HasAgreed)
            {
                throw new UserException($"{Lines.NotMedical} Read the notice first.");
            }

            Begin(session, movement, Stage.Set);
            session.IsCamera = true;
            session.BegunAt = DateTimeOffset.UtcNow;
            no = session.No;
        }

        _track.SetFor(session.Client, "");

        // "Again" may be pressed while the coach still talks about the last set
        Audio.Stop(MediaTargets.To(session.Client), VoiceSlot);
        Show(session);
        WriteSheetAsync(session, movement, no).ObserveInBackground();
    }

    /// <summary>A new state for the page, with nothing left of the one before.</summary>
    private static void Begin(Session session, Movement movement, Stage stage)
    {
        session.No++;
        session.Stage = stage;
        session.Movement = movement;
        session.Sample = null;
        session.IsCamera = false;
        session.Engine = stage is Stage.Home or Stage.Set ? new Engine(movement) : null;
        session.Coach = new Coach(movement);
        session.Sheet = null;
        session.MayWord = false;
        session.NoWords = "";
        session.Reps.Clear();
        session.Cue = null;
        session.Note = "";
        session.Problem = "";
        session.Shown = null;
        session.Heard = 0;
    }

    private async Task HearFrameAsync(int client, JointFrame input)
    {
        if (!_sessions.TryGetValue(client, out var session))
        {
            return;
        }

        FormState state;
        var cues = new List<Cue>();
        var isOver = false;
        Ended? ended = null;
        int no;

        lock (session.Gate)
        {
            // A frame of a set that is over, or of the sample that played before this one
            if (session.Engine is not { } engine || input.Set != session.No || input.No <= session.Heard)
            {
                return;
            }

            var second = Environment.TickCount64 / 1000;
            (session.FrameSecond, session.FramesInSecond) = second == session.FrameSecond ? (second, session.FramesInSecond + 1) : (second, 1);

            if (session.FramesInSecond > MostFramesASecond || input.AtMs < 0 || Track.ReadPoints(input.AtMs / 1000.0, input.Points) is not { } frame)
            {
                return;
            }

            no = session.No;
            session.Heard = input.No;
            var (live, events) = engine.Step(frame);

            foreach (var happened in events)
            {
                if (happened is RepDone done)
                {
                    var clip = done.Clip.Count > MostClipFrames ? done.Clip.Skip(done.Clip.Count - MostClipFrames).ToList() : done.Clip;
                    session.Reps.Add(new KeptRep(done.Rep, Track.Encode(clip)));
                }

                if (session.Coach?.On(happened) is { } cue)
                {
                    cues.Add(cue);
                }

                // A hold is one set: getting up ends it. One too short to judge is told, and the next try goes on counting
                if (happened is HoldEnded)
                {
                    isOver = session.Reps.Count > 0;
                    session.Note = isOver ? "" : "That was too short to judge. Hold for five seconds or more.";
                }
            }

            if (session.Stage == Stage.Set)
            {
                // Somebody who stands still after their reps is done. So is somebody who walked away, who has nothing counted for long, or who goes on for very long
                ended = Ending.Of(session.IsCamera, session.Reps.Count, frame.T, engine.RestingSince, engine.HiddenSince);
                isOver |= ended != null;
            }

            var angles = new byte[live.Angles.Length * 2];

            for (var i = 0; i < live.Angles.Length; i++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(angles.AsSpan(i * 2), live.Angles[i] is { } angle ? (short)Math.Round(angle * 10) : (short)-1);
            }

            state = new FormState
            {
                Set = no,
                Heard = input.No,
                Reps = engine.Reps,
                Travel = live.Travel is { } travel ? (int)Math.Round(travel * 10) : -1,
                Flags = (live.IsMoving ? 1 : 0) | (live.IsReady ? 2 : 0),
                Faults = live.Now.Aggregate(0, (bits, fault) => bits | 1 << (int)fault),
                Angles = angles,
                HeldMs = (int)Math.Round(live.Held * 1000),
            };
        }

        await app.SendMessageAsync(state, client);

        foreach (var cue in cues)
        {
            Say(session, cue, no);
        }

        if (isOver)
        {
            await FinishAsync(session, no, ended);
        }
    }

    /// <summary>Ends the set and shows what it came to.</summary>
    /// <param name="no">The set that is meant. When the page has moved on, nothing happens.</param>
    /// <param name="ended">Why it ended by itself. Null when the person ended it, or a hold ended by getting up.</param>
    private async Task FinishAsync(Session session, int no, Ended? ended = null)
    {
        ShownSet? shown = null;
        var why = "";
        bool isCamera;
        bool mayWord;

        lock (session.Gate)
        {
            if (session.No != no || session.Stage != Stage.Set || session.Engine is not { } engine)
            {
                return;
            }

            // A hold that is ended here has a last piece that is judged now
            foreach (var done in engine.Finish().OfType<RepDone>())
            {
                session.Reps.Add(new KeptRep(done.Rep, Track.Encode(done.Clip)));
            }

            var review = Reviewing.Review(session.Movement, [.. session.Reps.Select(r => r.Rep)], engine.NotCounted, engine.Lost, engine.Held);
            (isCamera, mayWord) = (session.IsCamera, session.MayWord);
            var noWords = session.NoWords == "spent" ? "spent" : "failed";

            if (review.Reps.Count == 0)
            {
                why = ended is { } byItself ? Ending.Say(byItself)
                    : review.NotCounted > 0 ? "No rep went far enough to count, so there is nothing to review." : "Nothing was counted, so there is nothing to review.";
            }
            else
            {
                var best = session.Reps.First(r => r.Rep.No == review.Best).Clip;
                var worst = review.Worst > 0 ? session.Reps.First(r => r.Rep.No == review.Worst).Clip : [];
                var (begunAt, sample) = (session.BegunAt, session.Sample);
                Begin(session, session.Movement, Stage.Review);

                // The review of a sample still says which sample it was
                session.Sample = sample;
                shown = session.Shown = new ShownSet(
                    NewId(), isCamera ? session.UserId : "", review, best, worst, IsMine: isCamera, IsShared: false, IsSample: !isCamera, Saved: isCamera ? "saving" : "no",
                    WordsState: !isCamera ? "none" : mayWord ? "writing" : noWords, Words: null, DateTimeOffset.UtcNow, begunAt);
                no = session.No;
            }
        }

        if (shown == null)
        {
            // Nothing to review. The page goes back to the first screen and says why
            StartSample(session, Samples.First(session.Movement), isLoop: true, no);

            lock (session.Gate)
            {
                session.Problem = session.No == no + 1 ? why : session.Problem;
            }

            Show(session);
            return;
        }

        ShowClips(session, shown);
        Show(session);

        // The drill is one of the ready lines, so it is spoken at once. A model's own words follow when they are written
        SayLine(session, Lines.Drill(shown.Review.Movement, shown.Review.Main), "info", no, isReady: true);

        if (isCamera)
        {
            await SaveAsync(session, shown.Id);

            if (mayWord)
            {
                WriteDebriefAsync(session, shown).ObserveInBackground();
            }
        }
    }

    private void ShowClips(Session session, ShownSet shown)
    {
        var spec = MoveRules.Of(shown.Review.Movement);
        _clips.SetFor(session.Client, string.Join(',', new[] { shown.Best, shown.Worst, Replays.Angles(spec, shown.Best), Replays.Angles(spec, shown.Worst) }.Select(Convert.ToBase64String)));
    }

    /// <summary>Changes the review a page is looking at, if it is still that one.</summary>
    private void Change(Session session, string id, Func<ShownSet, ShownSet> change)
    {
        lock (session.Gate)
        {
            if (session.Shown?.Id != id)
            {
                return;
            }

            session.Shown = change(session.Shown);
        }

        Show(session);
    }

    /// <summary>What the page pressed: a verb, what it is about, and the number of the state it was pressed in.</summary>
    private async Task TellAsync(string what)
    {
        var session = SessionOf(ReactiveScope.ClientId);

        if (Press.Read(what) is not { } press)
        {
            return;
        }

        lock (session.Gate)
        {
            // Pressed on a screen that has since changed: the page shows the new one by now, and the press was not meant for it
            if (!press.IsFor(session.No))
            {
                return;
            }
        }

        var (verb, about, no) = (press.Verb, press.About, press.No);

        switch (verb)
        {
            case "pick" when Enum.TryParse<Movement>(about, out var picked) && Enum.IsDefined(picked):
                StartSample(session, Samples.First(picked), isLoop: true, no);
                break;

            case "loop":
                Replay(session, no);
                break;

            case "sample" when Samples.Find(about) is { } sample:
                StartSample(session, sample, isLoop: false, no);
                break;

            case "live" when Enum.TryParse<Movement>(about, out var movement) && Enum.IsDefined(movement):
                StartLive(session, movement, no);
                break;

            case "done":
                await FinishAsync(session, no);
                break;

            case "home":
                StartSample(session, Samples.First(session.Movement), isLoop: true, no);
                break;

            case "agree":
                await AgreeAsync(session);
                break;

            case "mute":
                await MuteAsync(session, about == "1");
                break;

            case "history":
                await OpenHistoryAsync(session, no);
                break;

            case "open":
                await OpenSetAsync(session, about, no);
                break;

            case "share":
                await ShareAsync(session, about, isShared: true);
                break;

            case "unshare":
                await ShareAsync(session, about, isShared: false);
                break;

            case "delete":
                _deleting.Value = about;
                break;

            case "save":
                await SaveAsync(session, about);
                break;

            case "about":
                _isAbout.Value = true;
                break;

            case "signin":
                await ClientFunctions.LoginShowAsync("Sign in to keep your sets with your account. Sets you did as a guest stay with this browser.");
                break;

            case "dismiss":
                session.Problem = "";
                Show(session);
                break;
        }
    }

    /// <summary>Tells a page what it shows now.</summary>
    private void Show(Session session)
    {
        GoodFormNodes.Studio studio;

        lock (session.Gate)
        {
            var spec = MoveRules.Of(session.Movement);
            var cue = session.Cue is { } said ? new GoodFormNodes.ShownCue(said.Text, said.No, said.Tone) : null;
            studio = new GoodFormNodes.Studio(
                session.Stage.ToString().ToLowerInvariant(), session.No, session.Movement.ToString(), session.Sample?.Id ?? "", session.IsCamera,
                session.Reps.Count, cue, session.Note, session.Problem, session.IsMuted, session.HasAgreed,
                session.Shown is { } shown ? Shown(shown) : null, [.. session.Past.Select(Shown)], false, session.IsGuest);
        }

        _studio.SetFor(session.Client, studio);
    }

    private static GoodFormNodes.ShownPast Shown(PastSet past) =>
        new(past.Id, MoveRules.Of(past.Movement).Name, past.At.ToString("o", CultureInfo.InvariantCulture), past.Reps, past.Score, past.Held, MoveRules.Of(past.Movement).IsHold);

    private GoodFormNodes.ShownReview Shown(ShownSet shown)
    {
        var review = shown.Review;
        var spec = MoveRules.Of(review.Movement);

        // A model's words are for the person whose set it is. Somebody who opens a shared set reads only what the rules found
        var words = shown.IsMine && shown.Words is { } debrief
            ? new GoodFormNodes.ShownWords("ready", debrief.Summary, debrief.Tiredness, debrief.Practise)
            : new GoodFormNodes.ShownWords(shown.IsMine ? shown.WordsState : "none", "", "", "");

        return new GoodFormNodes.ShownReview(
            shown.Id, review.Movement.ToString(), spec.Name, spec.IsHold, shown.IsMine, shown.IsShared, shown.IsSample, shown.Saved, Lines.Sum(review), review.Score, review.Held,
            review.Best, review.Worst, review.Main is { } main ? Lines.Name(review.Movement, main) : "",
            [.. review.Reps.Select(r => new GoodFormNodes.ShownRep(r.No, r.Score, r.Seconds, r.Peak, [.. r.Faults.Select(f => Lines.Name(review.Movement, f.Fault))], r.Faults.Aggregate(0, (bits, f) => bits | 1 << (int)f.Fault)))],
            [.. review.Changes.Select(c => Lines.Say(review.Movement, c, shown.IsMine))], Lines.Drill(review.Movement, review.Main, shown.IsMine || shown.IsSample),
            [.. review.Unjudged.Select(f => Lines.Name(review.Movement, f))], words, shown.At.ToString("o", CultureInfo.InvariantCulture), shown.Trimmed,
            shown.IsMine && shown.IsShared ? app.JoinUrl(new { set = shown.Id }) : "", review.NotCounted, review.Lost);
    }
}
