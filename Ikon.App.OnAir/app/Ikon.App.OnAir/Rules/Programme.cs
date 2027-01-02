public enum CueKind
{
    /// <summary>The programme's first line, which names the document. It needs no model.</summary>
    Welcome,

    /// <summary>A host's turn in a segment.</summary>
    Talk,

    /// <summary>A host answers somebody who broke in.</summary>
    Answer,

    /// <summary>The programme's last line. It needs no model.</summary>
    Goodbye,
}

/// <summary>What is due on the air: who speaks, in which segment, and how long they may take.</summary>
/// <param name="Number">Counts the cues of a programme. A turn that was cut short comes back with the number it had.</param>
/// <param name="Turn">How many turns the segment has had before this one.</param>
/// <param name="Words">How many words the turn should have.</param>
/// <param name="Closes">The segment's time is nearly used, so this turn should bring it to an end.</param>
/// <param name="Script">The words, when the programme was written beforehand.</param>
/// <param name="Question">The number of the question that an answer is for.</param>
/// <param name="Focus">Which of the segment's passages the turn should be about, from 0: the hosts go through the passages as the segment's time goes by, so none is left out.</param>
public sealed record Cue(int Number, CueKind Kind, Host Who, int Segment, int Turn, int Words, bool Closes, string? Script = null, int Question = 0, int Focus = 0);

/// <summary>One line of a programme that was written beforehand.</summary>
public sealed record Scripted(Host Who, string Words);

/// <summary>
/// A programme on the air. It decides what is due, keeps every segment to its time budget and puts a turn back on the air after somebody broke in.
/// It has no clock, writes nothing and speaks nothing: whoever runs it tells it how long each turn took. Whoever uses it from several threads holds a lock.
/// </summary>
public sealed class Programme
{
    /// <summary>A turn takes about this many seconds.</summary>
    public const double TypicalTurn = 15;

    public const int TurnWords = 38;
    public const int ShortTurnWords = 24;
    public const int AnswerWords = 40;

    /// <summary>A segment has the explainer, the doubter and the explainer again at least.</summary>
    public const int FewestTurns = 3;

    /// <summary>However short its turns, a segment has no more of them than one for every this many seconds of its time, and three at least.</summary>
    public const double ShortestTurn = 5;

    /// <summary>How many people may wait for an answer at once. Whoever asks beyond that is told to wait.</summary>
    public const int MostWaiting = 3;

    private readonly IReadOnlyList<Segment> _order;
    private readonly IReadOnlyList<IReadOnlyList<Scripted>>? _script;
    private readonly Queue<Cue> _answers = new();
    private readonly double[] _spentIn;
    private int _number;
    private double _elapsed;
    private bool _isOver;

    // What is due, the cue that will follow it, and a cue that was cut short and comes back
    private Cue _due;
    private Cue? _ahead;
    private Cue? _cut;

    /// <param name="script">The lines of each segment, when the programme was written beforehand. Then a segment ends with its last line, whatever the time.</param>
    public Programme(IReadOnlyList<Segment> order, IReadOnlyList<IReadOnlyList<Scripted>>? script = null)
    {
        if (order.Count == 0 || script != null && (script.Count != order.Count || script.Any(s => s.Count == 0)))
        {
            throw new ArgumentException("A programme needs segments, and a script needs lines for each of them");
        }

        _order = order;
        _script = script;
        _spentIn = new double[order.Count];
        Total = order.Sum(s => s.Seconds);
        _due = new Cue(++_number, CueKind.Welcome, Host.Explainer, 0, 0, 0, false);
    }

    public IReadOnlyList<Segment> Order => _order;

    /// <summary>The planned length in seconds.</summary>
    public int Total { get; }

    /// <summary>The segment on the air, from 0.</summary>
    public int Segment => _due.Segment;

    /// <summary>The seconds that the segments have taken so far. Answers to people who broke in are not counted: they come on top.</summary>
    public double Elapsed => _elapsed;

    public bool IsOver => _isOver;

    public int Waiting => _answers.Count;

    /// <summary>The seconds that a segment has taken.</summary>
    public double SpentIn(int segment) => _spentIn[segment];

    /// <summary>
    /// What a segment may take in all. A programme that runs late takes the time from the segments that are left, and one that runs early gives it to them,
    /// each by its share, so that the whole ends on time.
    /// </summary>
    /// <param name="before">The seconds that the segments before it took.</param>
    private double Allowance(int segment, double before)
    {
        var planned = 0;

        for (var i = segment; i < _order.Count; i++)
        {
            planned += _order[i].Seconds;
        }

        return Math.Max(TypicalTurn * 2, _order[segment].Seconds * (Total - before) / Math.Max(1, planned));
    }

    /// <summary>
    /// The most turns a segment may have, from its time. Turns that are far shorter than a voice makes them, such as lines nobody hears and nobody needs long to read,
    /// would otherwise fill a segment's time with many times the turns it was planned for, each of them paid for.
    /// </summary>
    public static int MostTurns(double allowance) => Math.Max(FewestTurns, (int)Math.Ceiling(allowance / ShortestTurn));

    /// <summary>What is due now, or null when the programme is over. Asking twice gives the same cue until it is said.</summary>
    public Cue? Next() => _isOver ? null : _answers.Count > 0 ? _answers.Peek() : _due;

    /// <summary>
    /// The cue that follows the one that is due, so that it can be written while the first is said. Once foreseen it is settled:
    /// it is what comes next, however long the cue before it really takes.
    /// </summary>
    /// <param name="estimate">How long the cue that is due will probably take.</param>
    /// <returns>Null when the programme ends after the cue that is due.</returns>
    public Cue? Foresee(double estimate) => _isOver ? null : _ahead ??= Follow(_due, Math.Max(0, estimate));

    /// <summary>The cue after <paramref name="cue"/>, when that one takes <paramref name="seconds"/>.</summary>
    private Cue? Follow(Cue cue, double seconds)
    {
        switch (cue.Kind)
        {
            case CueKind.Welcome:
                return Talk(0, 0, Host.Explainer, 0, _elapsed);
            case CueKind.Goodbye:
                return null;
        }

        // The explainer's last turn before the most turns closes the segment, so this limit is reached only by a turn that closes
        var isDone = _script != null ? cue.Turn + 1 >= _script[cue.Segment].Count : cue.Closes || cue.Turn + 1 >= MostTurns(Allowance(cue.Segment, _elapsed - _spentIn[cue.Segment]));

        if (!isDone)
        {
            return Talk(cue.Segment, cue.Turn + 1, Hosts.Other(cue.Who), _spentIn[cue.Segment] + seconds, _elapsed - _spentIn[cue.Segment]);
        }

        return cue.Segment + 1 < _order.Count
            ? Talk(cue.Segment + 1, 0, Host.Explainer, 0, _elapsed + seconds)
            : new Cue(++_number, CueKind.Goodbye, Host.Explainer, cue.Segment, 0, 0, false);
    }

    /// <param name="spent">The seconds the segment has taken before this turn.</param>
    /// <param name="before">The seconds that the segments before it took.</param>
    private Cue Talk(int segment, int turn, Host who, double spent, double before)
    {
        if (_script != null)
        {
            var line = _script[segment][turn];
            return new Cue(++_number, CueKind.Talk, line.Who, segment, turn, Lines.WordCount(line.Words), turn == _script[segment].Count - 1, line.Words);
        }

        // A segment ends on the explainer, so no question is left hanging, and with the turn after which another would not fit in what is left of its time.
        // That is settled before the turn is written, so the host can bring the segment to an end
        var allowance = Allowance(segment, before);
        var left = allowance - spent;
        var closes = who == Host.Explainer && turn + 1 >= FewestTurns && (left <= TypicalTurn * 1.5 || turn + 3 > MostTurns(allowance));
        var passages = _order[segment].Passages.Count;
        var focus = closes ? passages - 1 : Math.Clamp((int)(passages * spent / allowance), 0, passages - 1);
        return new Cue(++_number, CueKind.Talk, who, segment, turn, left < TypicalTurn * 0.8 ? ShortTurnWords : TurnWords, closes, Focus: focus);
    }

    /// <summary>A cue has been said to its end.</summary>
    /// <param name="seconds">How long it took.</param>
    public void Said(Cue cue, double seconds)
    {
        if (_answers.Count > 0 && _answers.Peek().Number == cue.Number)
        {
            _answers.Dequeue();
            return;
        }

        // A cue of an earlier moment changes nothing
        if (_isOver || _due.Number != cue.Number)
        {
            return;
        }

        var spent = Math.Max(0, seconds);
        var next = _ahead ?? Follow(cue, spent);

        if (cue.Kind == CueKind.Talk)
        {
            _spentIn[cue.Segment] += spent;
            _elapsed += spent;
        }

        _cut = null;
        _ahead = null;

        if (next == null)
        {
            _isOver = true;
            return;
        }

        _due = next;
    }

    /// <summary>Somebody broke in while a cue was on the air. It is said again from its start once they have been answered.</summary>
    /// <param name="onAir">The cue that was being said, or null when nobody was speaking.</param>
    public void Cut(Cue? onAir)
    {
        if (onAir != null && !_isOver && _due.Number == onAir.Number)
        {
            _cut = onAir;
        }
    }

    /// <summary>Whether the cue that is due was cut short before, so that it is being picked up again.</summary>
    public bool IsPickedUp(Cue cue) => _cut?.Number == cue.Number;

    /// <summary>Puts an answer on the air before anything else.</summary>
    /// <param name="question">The number that the app gave the question.</param>
    /// <returns>The cue, or null when the programme is over or too many already wait.</returns>
    public Cue? Answer(int question)
    {
        if (_isOver || _answers.Count >= MostWaiting)
        {
            return null;
        }

        var cue = new Cue(++_number, CueKind.Answer, WouldAnswer(), _due.Segment, _due.Turn, AnswerWords, false, Question: question);
        _answers.Enqueue(cue);
        return cue;
    }

    /// <summary>Who answers somebody who breaks in: whoever was cut short picks up again afterwards, so the other one answers.</summary>
    public Host WouldAnswer() => _cut != null ? Hosts.Other(_cut.Who) : Host.Explainer;

    /// <summary>An answer that will not be said: whoever asked has deleted their data. The app calls it for each of their questions.</summary>
    public void Drop(int question)
    {
        var kept = _answers.Where(a => a.Question != question).ToList();
        _answers.Clear();

        foreach (var answer in kept)
        {
            _answers.Enqueue(answer);
        }
    }
}
