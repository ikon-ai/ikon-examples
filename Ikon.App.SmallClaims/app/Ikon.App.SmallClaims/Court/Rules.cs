/// <summary>The rules of a trial: its order, its clock, who may do what, how an objection is ruled on and how the verdict is counted. Each takes a trial and gives the next one, and none knows about screens, voices or AI.</summary>
public static class Rules
{
    public const int ObjectionsEach = 2;
    public const int MostObjections = 3;
    public const int RulingSeconds = 6;
    public const int MostJurors = 12;

    /// <summary>Somebody who types, sends a statement or starts a photo near the end of their turn is given this long from that moment, and never more than this long past the turn's time.</summary>
    public const int HearOutSeconds = 8;

    /// <summary>Somebody who holds the microphone when their turn ends may go on for this long. Then the microphone is closed.</summary>
    public const int CutSeconds = 2;

    /// <summary>After a microphone is let go or closed, the court waits this long for what was said to be written down and checked.</summary>
    public const int WordsSeconds = 8;

    /// <summary>No turn goes on longer than this past its time.</summary>
    public const int OvertimeSeconds = CutSeconds + WordsSeconds;

    /// <summary>The judge hurries a side along when this much of its turn is left and it has not begun.</summary>
    public const int HurrySeconds = 8;

    /// <summary>Two sentences of one side that are this much alike are a repetition.</summary>
    public const double Repeated = 0.6;

    /// <summary>The whole trial. The judge calls each part, the lawyers speak in turn and the two sides are heard.</summary>
    public static readonly IReadOnlyList<Step> Order =
    [
        new(StepKind.Call, Side.Claim, 7),
        new(StepKind.Opening, Side.Claim, 14),
        new(StepKind.Opening, Side.Defence, 14),
        new(StepKind.Call, Side.Claim, 6),
        new(StepKind.Evidence, Side.Claim, 28),
        new(StepKind.Present, Side.Claim, 13),
        new(StepKind.Evidence, Side.Defence, 28),
        new(StepKind.Present, Side.Defence, 13),
        new(StepKind.Call, Side.Claim, 6),
        new(StepKind.Question, Side.Claim, 13),
        new(StepKind.Answer, Side.Defence, 20),
        new(StepKind.Retort, Side.Claim, 12),
        new(StepKind.Question, Side.Defence, 13),
        new(StepKind.Answer, Side.Claim, 20),
        new(StepKind.Retort, Side.Defence, 12),
        new(StepKind.Call, Side.Claim, 7),
        new(StepKind.LastWord, Side.Claim, 16),
        new(StepKind.LastWord, Side.Defence, 16),
        new(StepKind.Closing, Side.Claim, 14),
        new(StepKind.Closing, Side.Defence, 14),
        new(StepKind.Summing, Side.Claim, 13),
        new(StepKind.Vote, Side.Claim, 18),
        new(StepKind.Verdict, Side.Claim, 23),
    ];

    /// <summary>No trial is longer than this, whatever anybody does.</summary>
    public static TimeSpan Longest { get; } = TimeSpan.FromSeconds(Order.Sum(s => s.Seconds) + MostObjections * RulingSeconds + Order.Count(s => s.IsForPerson) * OvertimeSeconds);

    public static Side Other(Side side) => side == Side.Claim ? Side.Defence : Side.Claim;

    /// <summary>A new case in the room. Whoever brings it is the claim, and one side of the last case stays as the defence. Everybody else keeps a seat in the jury box.</summary>
    public static Trial File(Trial trial, Case filed, Party by)
    {
        var sides = new[] { trial.Claimant, trial.Defendant }.OfType<Party>().Where(p => !p.IsHouse && p.UserId != by.UserId).ToList();
        var other = sides.FirstOrDefault();
        var jurors = trial.Jury.Where(j => !j.IsCharacter && j.Id != by.UserId).Select(j => j with { Vote = null }).Concat(sides.Skip(1).Select(p => new Juror(p.UserId, p.Name, false))).ToList();
        return new Trial(trial.Number + 1, Phase.Lobby, filed, by, other, jurors);
    }

    /// <returns>Why somebody can't sit down, or null.</returns>
    public static string? WhyNotSit(Trial trial, string userId, string name)
    {
        if (Docket.WhyNotName(name) is { } reason)
        {
            return reason;
        }

        if (trial.SeatedNames.Any(n => Words.IsSameName(n, name)) && !IsNameOf(trial, userId, name))
        {
            return "Somebody here has that name already. Add a letter.";
        }

        return trial.Phase == Phase.Done || trial.IsSeated(userId) || trial.Jury.Count(j => !j.IsCharacter) < MostJurors || (trial.Phase == Phase.Lobby && trial.Defendant == null) ? null : "The jury box is full. You can still watch.";
    }

    private static bool IsNameOf(Trial trial, string userId, string name) =>
        (trial.SideOf(userId) is { } side ? trial.PartyOf(side)!.Name : trial.JurorOf(userId)?.Name) is { } own && Words.IsSameName(own, name);

    /// <summary>Gives somebody a seat: the other side while it is free and the trial has not begun, and the jury box after that. Somebody who sits already only gets the new name.</summary>
    public static Trial Sit(Trial trial, string userId, string name)
    {
        name = Words.Clean(name, Words.LongestName);

        if (trial.SideOf(userId) is { } side)
        {
            return side == Side.Claim ? trial with { Claimant = new Party(userId, name) } : trial with { Defendant = new Party(userId, name) };
        }

        if (trial.JurorOf(userId) != null)
        {
            return trial with { Jurors = [.. trial.Jury.Select(j => !j.IsCharacter && j.Id == userId ? j with { Name = name } : j)] };
        }

        if (trial.Phase == Phase.Lobby && trial.Defendant == null)
        {
            return trial with { Defendant = new Party(userId, name) };
        }

        if (trial.Phase == Phase.Lobby && trial.Claimant == null)
        {
            return trial with { Claimant = new Party(userId, name) };
        }

        return trial with { Jurors = [.. trial.Jury, new Juror(userId, name, false)] };
    }

    /// <summary>Takes somebody's seat away, as when they delete their data. When they were one of the two sides, their case goes with them: the trial is over, and the others keep seats in the jury box.</summary>
    public static Trial Unseat(Trial trial, string userId)
    {
        if (trial.SideOf(userId) is not { } side)
        {
            return trial with { Jurors = [.. trial.Jury.Where(j => j.IsCharacter || j.Id != userId)] };
        }

        var others = trial.Jury.Where(j => !j.IsCharacter).Select(j => j with { Vote = null }).ToList();

        if (trial.PartyOf(Other(side)) is { IsHouse: false } other)
        {
            others.Add(new Juror(other.UserId, other.Name, false));
        }

        return new Trial(trial.Number + 1, Jurors: others);
    }

    /// <summary>A side whose person is not here goes to the jury box, so that the trial can start without them.</summary>
    public static Trial Bench(Trial trial, Side side) =>
        trial.Phase != Phase.Lobby || trial.PartyOf(side) is not { IsHouse: false } party ? trial :
        (side == Side.Claim ? trial with { Claimant = null } : trial with { Defendant = null }) with { Jurors = [.. trial.Jury, new Juror(party.UserId, party.Name, false)] };

    /// <returns>Why a juror can't take the empty side, or null.</returns>
    public static string? WhyNotDefend(Trial trial, string userId) =>
        trial.Phase != Phase.Lobby || trial.Defendant != null ? "The other side is taken." : trial.JurorOf(userId) == null ? "Sit down first." : null;

    /// <summary>A juror takes the side that nobody has.</summary>
    public static Trial Defend(Trial trial, string userId) =>
        trial.JurorOf(userId) is not { } juror ? trial : trial with { Defendant = new Party(userId, juror.Name), Jurors = [.. trial.Jury.Where(j => j != juror)] };

    public static string? WhyNotSwap(Trial trial, string userId) =>
        trial.Phase != Phase.Lobby ? "The trial has begun." : trial.SideOf(userId) == null ? "Only the two sides can swap." : null;

    /// <summary>The two people change places. The claim and the defence of the case stay as they were filed.</summary>
    public static Trial Swap(Trial trial) => trial with { Claimant = trial.Defendant, Defendant = trial.Claimant };

    /// <param name="isAlone">Start without waiting for anybody: a puppet takes each empty side.</param>
    /// <returns>Why the trial can't start, or null.</returns>
    public static string? WhyNotStart(Trial trial, string userId, bool isAlone)
    {
        if (trial.Phase != Phase.Lobby || trial.Case == null)
        {
            return "There is no case to try.";
        }

        if (trial.SideOf(userId) == null)
        {
            return "One of the two sides starts the trial.";
        }

        if (!isAlone && (trial.Claimant == null || trial.Defendant == null))
        {
            return "The other side has not sat down yet.";
        }

        if (new[] { trial.Claimant, trial.Defendant }.Any(p => p is { IsHouse: false, Name.Length: 0 }))
        {
            return "Both sides say their names first.";
        }

        // Nobody is tried behind their back
        return Missing(trial) is [var missing, ..] ? $"{missing} is not in the room, and the court tries nobody behind their back." : null;
    }

    /// <summary>The people named in the case who sit nowhere in the room under that name.</summary>
    public static IReadOnlyList<string> Missing(Trial trial) => [.. (trial.Case?.Names ?? []).Where(n => !trial.SeatedNames.Any(s => Words.IsSameName(s, n)))];

    /// <returns>Why a name in the case can't be put right, or null. A microphone hears "Kin" for "Kim", and the room would wait for somebody who doesn't exist.</returns>
    /// <param name="from">The name as the case has it.</param>
    /// <param name="to">The name of somebody who sits in the room.</param>
    public static string? WhyNotRename(Trial trial, string userId, string from, string to)
    {
        if (trial.Phase != Phase.Lobby || trial.Case == null)
        {
            return "There is no case to put right.";
        }

        if (trial.SideOf(userId) == null)
        {
            return "Only the two sides can put a name right.";
        }

        if (!Missing(trial).Any(n => Words.IsSameName(n, from)))
        {
            return "That name is in the room already.";
        }

        return !trial.SeatedNames.Any(s => Words.IsSameName(s, to)) || trial.Case.Names.Any(n => Words.IsSameName(n, to)) ? "Choose somebody who sits in the room." : null;
    }

    /// <summary>Puts a name in the case right: somebody in the room says that it means one of them.</summary>
    public static Trial Rename(Trial trial, string from, string to)
    {
        if (trial.Case is not { } tried || trial.SeatedNames.FirstOrDefault(s => Words.IsSameName(s, to)) is not { } seated)
        {
            return trial;
        }

        return trial with
        {
            Case = tried with
            {
                Title = Words.Rename(tried.Title, from, seated),
                Claim = Words.Rename(tried.Claim, from, seated),
                Defence = Words.Rename(tried.Defence, from, seated),
                Words = Words.Rename(tried.Words, from, seated),
                Names = [.. tried.Names.Select(n => Words.IsSameName(n, from) ? seated : n)],
            },
        };
    }

    /// <summary>How many puppets sit in the jury box: enough for three jurors, and one more when the friends could tie.</summary>
    public static int PuppetsFor(int friends) => friends < 3 ? 3 - friends : friends % 2 == 0 ? 1 : 0;

    public static Trial Start(Trial trial, DateTimeOffset now, int seed)
    {
        var friends = trial.Jury.Where(j => !j.IsCharacter).ToList();
        var puppets = Cast.Jurors.Take(PuppetsFor(friends.Count)).Select(n => new Juror(n, n, true));
        return trial with
        {
            Phase = Phase.Running,
            Claimant = trial.Claimant ?? new Party("", Cast.HouseOf(Side.Claim).Name),
            Defendant = trial.Defendant ?? new Party("", Cast.HouseOf(Side.Defence).Name),
            Jurors = [.. friends, .. puppets],
            At = -1,
            Began = now,
            Entries = [],
            Raised = [],
            Verdict = null,
            Seed = seed,
        };
    }

    public static string? WhyNotStop(Trial trial, string userId) =>
        trial.Phase != Phase.Running ? "No trial is running." : trial.SideOf(userId) == null ? "Only the two sides can end the trial." : null;

    /// <summary>The trial is broken off, and the case waits to be tried again. The puppets leave, and nothing that was said is kept.</summary>
    public static Trial Stop(Trial trial) => trial with
    {
        Phase = Phase.Lobby,
        Claimant = trial.Claimant is { IsHouse: true } ? null : trial.Claimant,
        Defendant = trial.Defendant is { IsHouse: true } ? null : trial.Defendant,
        Jurors = [.. trial.Jury.Where(j => !j.IsCharacter).Select(j => j with { Vote = null })],
        At = -1,
        IsDone = false,
        Entries = [],
        Raised = [],
        Verdict = null,
    };

    public static Trial Open(Trial trial, int at, DateTimeOffset now) => trial with { At = at, Ends = now.AddSeconds(Order[at].Seconds), IsDone = false, IsHeardOut = false, IsSpeaking = false, IsCut = false, Latest = now.AddSeconds(Order[at].Seconds + OvertimeSeconds) };

    /// <summary>Whoever the court waits for has typed a letter, sent a statement or started a photo. The turn goes on for a few seconds from that moment, so somebody who is still typing when the time is up can finish, and what was sent can be checked. The microphone has its own rules: Speak, LetGo and Cut.</summary>
    public static Trial HearOut(Trial trial, string userId, DateTimeOffset now)
    {
        if (!IsTurnOf(trial, userId) || now > trial.Ends)
        {
            return trial;
        }

        // The turn's own time, with its rulings, is the last moment less the overtime
        var most = trial.Latest.AddSeconds(HearOutSeconds - OvertimeSeconds);
        var wanted = now.AddSeconds(HearOutSeconds);
        var ends = Later(trial, wanted < most ? wanted : most);
        return trial.IsHeardOut && ends == trial.Ends ? trial : trial with { IsHeardOut = true, Ends = ends };
    }

    // A turn is made longer, never shorter, and never past its last moment
    private static DateTimeOffset Later(Trial trial, DateTimeOffset end) => end <= trial.Ends ? trial.Ends : end < trial.Latest ? end : trial.Latest > trial.Ends ? trial.Latest : trial.Ends;

    private static bool IsTurnOf(Trial trial, string userId) => trial.Step is { IsForPerson: true } step && !trial.IsDone && trial.SideOf(userId) == step.Side;

    /// <summary>Whoever the court waits for has picked up the microphone. The judge doesn't hurry them, and when their turn ends they get a moment more before the microphone is closed.</summary>
    public static Trial Speak(Trial trial, string userId, DateTimeOffset now) =>
        !IsTurnOf(trial, userId) || trial.IsCut || now > trial.Ends ? trial : trial with { IsHeardOut = true, IsSpeaking = true };

    /// <summary>They have let go of the microphone. The court waits for what they said to be written down and checked.</summary>
    public static Trial LetGo(Trial trial, string userId, DateTimeOffset now) =>
        !IsTurnOf(trial, userId) || !trial.IsSpeaking ? trial : trial with { IsSpeaking = false, Ends = Later(trial, now.AddSeconds(WordsSeconds)) };

    /// <returns>What the court does now about the turn that is open: it waits while there is time, and for somebody who is speaking a little longer. Then it closes their microphone, and moves on when it has what they said or the wait for it is over.</returns>
    public static Turn Due(Trial trial, DateTimeOffset now)
    {
        if (trial.Step == null || trial.IsDone)
        {
            return Turn.Over;
        }

        if (trial.IsSpeaking)
        {
            return now < trial.Latest.AddSeconds(-WordsSeconds) ? Turn.Wait : Turn.Cut;
        }

        return now < trial.Ends ? Turn.Wait : Turn.Over;
    }

    /// <summary>Closes the microphone of somebody who has held it past the end of their turn. What was heard so far still goes on the record when it arrives in time.</summary>
    public static Trial Cut(Trial trial, DateTimeOffset now) =>
        !trial.IsSpeaking ? trial : trial with { IsSpeaking = false, IsCut = true, Ends = Later(trial, now.AddSeconds(WordsSeconds)) };

    /// <returns>Whether the judge should hurry along the side that the court waits for: its turn is nearly over, and it has not begun.</returns>
    public static bool IsDawdling(Trial trial, DateTimeOffset now) =>
        trial.Step is { IsForPerson: true } step && !trial.IsDone && !trial.IsHeardOut && trial.PartyOf(step.Side) is { IsHouse: false } && step.Seconds >= 2 * HurrySeconds && trial.Ends - now <= TimeSpan.FromSeconds(HurrySeconds) && now < trial.Ends;

    /// <summary>The reporter types what the judge or a lawyer has said.</summary>
    public static Trial Say(Trial trial, Speaker by, Side? side, string words, bool isReady) =>
        trial.Step is not { } step ? trial : trial with { Entries = [.. trial.Record, new Entry(trial.Record.Count, by, side, step.Kind, words, isReady)] };

    /// <returns>Why somebody can't put in evidence or an answer now, or null.</returns>
    public static string? WhyNotSubmit(Trial trial, string userId, string words)
    {
        if (trial.Step is not { IsForPerson: true } step || trial.IsDone)
        {
            return "The court is not waiting for that now.";
        }

        if (trial.SideOf(userId) != step.Side)
        {
            return "It is the other side's turn.";
        }

        return Words.Content(words).Count == 0 ? "Say it in a sentence." : null;
    }

    /// <summary>A side's evidence or answer goes on the record, and the court stops waiting.</summary>
    /// <param name="exhibit">The number of the photo that comes with it, or 0.</param>
    /// <param name="isUnkind">Whoever checked it found that it calls somebody names.</param>
    public static Trial Submit(Trial trial, string words, int exhibit = 0, bool isReady = false, bool isUnkind = false) =>
        trial.Step is not { IsForPerson: true } step || trial.IsDone ? trial : trial with { IsDone = true, Entries = [.. trial.Record, new Entry(trial.Record.Count, Speaker.Party, step.Side, step.Kind, words, isReady, Exhibit: exhibit, IsUnkind: isUnkind)] };

    public static int ExhibitsOf(Trial trial) => trial.Record.Count(e => e.Exhibit > 0);

    /// <returns>What an objection would be about now: the last thing that a lawyer or a side has said.</returns>
    public static Entry? Objectable(Trial trial) => trial.Record.LastOrDefault(e => e.By != Speaker.Judge);

    public static int ObjectionsLeft(Trial trial, string userId) => Math.Min(ObjectionsEach - trial.Objections.Count(o => o.By == userId), MostObjections - trial.Objections.Count);

    /// <returns>Why somebody can't object now, or null.</returns>
    public static string? WhyNotObject(Trial trial, string userId)
    {
        if (trial.Step is not { } step || step.Kind is StepKind.Summing or StepKind.Vote or StepKind.Verdict)
        {
            return "Nobody is speaking.";
        }

        if (!trial.IsSeated(userId))
        {
            return "Sit down first.";
        }

        if (trial.Objections.Count >= MostObjections)
        {
            return "The judge takes no more objections today.";
        }

        if (ObjectionsLeft(trial, userId) <= 0)
        {
            return "You have used your objections.";
        }

        if (Objectable(trial) is not { } entry)
        {
            return "Nothing has been said yet.";
        }

        if (trial.Objections.Any(o => o.Entry == entry.Id))
        {
            return "The judge has ruled on that already.";
        }

        return entry.Side == trial.SideOf(userId) ? "That was your own side." : null;
    }

    /// <summary>Somebody objects to the last thing said. The judge rules at once, and what is struck no longer counts.</summary>
    public static (Trial Trial, Objection Ruling) Object(Trial trial, string userId)
    {
        var entry = Objectable(trial)!;
        var ruling = new Objection(entry.Id, userId, trial.SideOf(userId), GroundOf(trial, entry));
        var entries = ruling.IsSustained ? [.. trial.Record.Select(e => e.Id == entry.Id ? e with { IsStruck = true } : e)] : trial.Record;

        // The judge's ruling takes a moment, and whoever the court is waiting for gets it back: the clock and the last moment of the turn move together, or a microphone would close before the clock runs out
        return (trial with { Entries = entries, Raised = [.. trial.Objections, ruling], Ends = trial.Ends.AddSeconds(RulingSeconds), Latest = trial.Latest.AddSeconds(RulingSeconds) }, ruling);
    }

    /// <summary>How the judge rules: an insult is struck, then something the same side has said before, then something that has nothing to do with the case.</summary>
    public static Ground GroundOf(Trial trial, Entry entry)
    {
        // The word list knows English. In any other language, whoever checked the sentence has said so
        if (entry.IsUnkind || Docket.IsUnkind(entry.Words))
        {
            return Ground.Insult;
        }

        var before = trial.Record.Where(e => e.Id < entry.Id && !e.IsStruck).ToList();

        if (before.Any(e => e.Side == entry.Side && e.By != Speaker.Judge && Words.Alike(e.Words, entry.Words) >= Repeated))
        {
            return Ground.Repetition;
        }

        // The court's own lines say nothing about any case, and nobody loses a point for a lawyer who was lost for words
        if (entry.IsReady || trial.Case is not { } tried)
        {
            return Ground.None;
        }

        var matter = Words.Content($"{tried.Words} {tried.Title} {tried.Claim} {tried.Defence}").ToHashSet(StringComparer.Ordinal);

        // An answer is to the point when it shares a word with a question, and any line is when it shares a word with what a side has said
        foreach (var said in before.Where(e => e.By == Speaker.Party || e.Kind == StepKind.Question))
        {
            matter.UnionWith(Words.Content(said.Words));
        }

        return Words.Content(entry.Words).Any(matter.Contains) ? Ground.None : Ground.Relevance;
    }

    /// <summary>How well a side has done by the rules: what it put in and answered, the objections it won, less its lawyer's lines that were struck.</summary>
    public static int Score(Trial trial, Side side) =>
        trial.Record.Count(e => e.Side == side && e.By == Speaker.Party && !e.IsStruck && !e.IsReady)
        + trial.Objections.Count(o => o.Side == side && o.IsSustained)
        - trial.Record.Count(e => e.Side == side && e.By == Speaker.Lawyer && e.IsStruck);

    /// <returns>Why somebody can't vote now, or null.</returns>
    public static string? WhyNotVote(Trial trial, string userId)
    {
        if (trial.Step?.Kind != StepKind.Vote || trial.IsDone)
        {
            return "The jury is not voting now.";
        }

        return trial.JurorOf(userId) == null ? "Only the jury votes." : null;
    }

    public static Trial Vote(Trial trial, string userId, Side side) => trial with { Jurors = [.. trial.Jury.Select(j => !j.IsCharacter && j.Id == userId ? j with { Vote = side } : j)] };

    /// <param name="present">The user ids of the people who are here now. Nobody waits for a juror who has left.</param>
    public static bool IsVoteIn(Trial trial, IReadOnlySet<string> present) => trial.Jury.All(j => j.IsCharacter || j.Vote != null || !present.Contains(j.Id));

    /// <summary>How likely a puppet is to vote for the claim. The side that did better by the rules is ahead, and never certain.</summary>
    public static double Leaning(Trial trial) => Math.Clamp(0.5 + 0.12 * (Score(trial, Side.Claim) - Score(trial, Side.Defence)), 0.15, 0.85);

    /// <summary>Closes the vote: the puppets vote, the votes are counted, and the judge decides a tie by how the sides did.</summary>
    public static Trial CloseVote(Trial trial)
    {
        var random = new Random(trial.Seed);
        var leaning = Leaning(trial);
        var jurors = trial.Jury.Select(j => j.IsCharacter ? j with { Vote = random.NextDouble() < leaning ? Side.Claim : Side.Defence } : j).ToList();
        var (forClaim, forDefence) = (jurors.Count(j => j.Vote == Side.Claim), jurors.Count(j => j.Vote == Side.Defence));
        var (claim, defence) = (Score(trial, Side.Claim), Score(trial, Side.Defence));
        var winner = forClaim != forDefence ? (forClaim > forDefence ? Side.Claim : Side.Defence) : claim != defence ? (claim > defence ? Side.Claim : Side.Defence) : random.Next(2) == 0 ? Side.Claim : Side.Defence;
        return trial with { IsDone = true, Jurors = jurors, Verdict = new Verdict(winner, forClaim, forDefence, forClaim == forDefence, "", -1) };
    }

    /// <summary>Adds the sentence and the best line to the verdict. Both come from an AI or from the court's own list, and both are checked before they get here.</summary>
    /// <param name="bestLine">The line that the judge chose. Another is taken when it is no lawyer's line or was struck.</param>
    public static Trial Sentence(Trial trial, string chore, int bestLine) =>
        trial.Verdict is not { } verdict ? trial : trial with { Verdict = verdict with { Chore = chore, BestLine = BestLine(trial, bestLine, verdict.Winner) } };

    private static int BestLine(Trial trial, int chosen, Side winner)
    {
        bool IsGood(Entry e) => e.By == Speaker.Lawyer && !e.IsStruck;

        if (trial.Record.FirstOrDefault(e => e.Id == chosen) is { } entry && IsGood(entry))
        {
            return entry.Id;
        }

        var lines = trial.Record.Where(IsGood).ToList();
        return (lines.Where(e => !e.IsReady && e.Side == winner).MaxBy(e => e.Words.Length) ?? lines.Where(e => !e.IsReady).MaxBy(e => e.Words.Length) ?? lines.LastOrDefault())?.Id ?? -1;
    }

    public static Trial Close(Trial trial) => trial with { Phase = Phase.Done, At = -1, IsDone = true };
}
