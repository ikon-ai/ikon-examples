/// <summary>How a telling ended, for the page and for the interviewer.</summary>
/// <param name="Say">The key in <see cref="Texts"/> of what the page tells the teller, or null.</param>
/// <param name="AsksNext">Whether the interviewer goes on to the next question.</param>
/// <param name="About">The chapter most of the telling went to.</param>
/// <param name="Words">What was heard, for whoever writes the next question.</param>
/// <param name="Last">The id of the last passage that went into the book, or null.</param>
public sealed record Ending(string? Say, bool AsksNext, Chapter About, string Words, string? Last);

/// <summary>
/// One telling: everything the teller says from opening the microphone to closing it, or one typed answer. A long telling is heard in pieces,
/// and what the page says and whether the interviewer goes on is decided once, at its end, from all of them: a last piece of silence
/// after a minute of story is no reason to say that nothing was heard.
/// </summary>
/// <param name="question">The number of the question that was on the page when the telling began.</param>
public sealed class Telling(int question)
{
    /// <summary>The follow-up is written from this much of the end of a long telling.</summary>
    public const int LongestForAsking = 3000;

    private readonly Lock _gate = new();
    private readonly StringBuilder _words = new();
    private readonly List<Chapter> _chapters = [];
    private string? _last;
    private int _missed;
    private bool _isDropped;
    private bool _isTold;
    private TimeSpan _quiet;

    /// <summary>The number of the question that was on the page when the telling began. Its answer brings the next question only while that one is still there.</summary>
    public int Question => question;

    /// <summary>How long nobody had made a sound when the piece that is being collected began.</summary>
    public TimeSpan Quiet
    {
        get
        {
            lock (_gate)
            {
                return _quiet;
            }
        }
        set
        {
            lock (_gate)
            {
                _quiet = value;
            }
        }
    }

    /// <summary>What has been heard of it so far, the newest part of a long one.</summary>
    public string Words
    {
        get
        {
            lock (_gate)
            {
                return _words.Length <= LongestForAsking ? _words.ToString() : _words.ToString(_words.Length - LongestForAsking, LongestForAsking);
            }
        }
    }

    /// <summary>A piece went into the book.</summary>
    /// <param name="chapters">The chapter of each of its sentences.</param>
    /// <param name="saidId">The id of the passage it became.</param>
    public void Heard(string words, IEnumerable<Chapter> chapters, string saidId)
    {
        lock (_gate)
        {
            _words.Append(_words.Length > 0 ? " " : "").Append(words);
            _chapters.AddRange(chapters);
            _last = saidId;
        }
    }

    /// <summary>The recognizer failed on a piece, so a part of the telling is not in the book.</summary>
    public void Missed()
    {
        lock (_gate)
        {
            _missed++;
        }
    }

    /// <summary>A piece was not kept because the sitting had ended or the data was deleted, and its page has been told. No question follows such a telling.</summary>
    public void Dropped()
    {
        lock (_gate)
        {
            (_isDropped, _isTold) = (true, true);
        }
    }

    /// <summary>The page is told something about this telling now, such as that the day's allowance is used up.</summary>
    /// <returns>True the first time. A long telling says such a thing once and not for every piece.</returns>
    public bool Tells()
    {
        lock (_gate)
        {
            var isFirst = !_isTold;
            _isTold = true;
            return isFirst;
        }
    }

    /// <summary>The microphone has closed, or the typed answer has been dealt with.</summary>
    public Ending End()
    {
        lock (_gate)
        {
            var isHeard = _last != null;
            var say = _missed > 0 ? isHeard ? "m.part.missed" : "m.not.caught"
                : !isHeard && !_isTold ? "m.no.words"
                : null;
            var about = _chapters.Count == 0 ? Chapter.Other : _chapters.GroupBy(c => c).OrderByDescending(g => g.Count()).ThenBy(g => _chapters.IndexOf(g.Key)).First().Key;
            return new Ending(say, isHeard && !_isDropped, about, _words.Length <= LongestForAsking ? _words.ToString() : _words.ToString(_words.Length - LongestForAsking, LongestForAsking), _last);
        }
    }
}
