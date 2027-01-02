/// <summary>The commentator's desk of one track: what is being said, what may be said next, and the fresh lines that are being written.</summary>
public sealed class Booth
{
    public Caller Caller { get; private set; } = new();

    /// <summary>The ready phrases in the language of this track.</summary>
    public Phrases? Phrases { get; set; }

    public string Language { get; set; } = Languages.Fallback;

    /// <summary>A line that is ready for the next quiet moment.</summary>
    public FreshLine? Fresh { get; set; }

    public bool IsWriting { get; set; }

    /// <summary>How many fresh lines were asked for in this race.</summary>
    public int Written { get; set; }

    /// <summary>When a fact was talked about last in this race.</summary>
    public Dictionary<string, double> Used { get; } = [];

    /// <summary>What was said lately.</summary>
    public Queue<string> Said { get; } = new();

    /// <summary>Counts the lines, so that the end of an old one doesn't end the new one.</summary>
    public int Line { get; set; }

    /// <summary>Whether this race is spoken. Null until the first line.</summary>
    public Task<bool>? HasVoice { get; set; }

    public AudioPlayback? Voice { get; set; }

    public void Reset()
    {
        Caller = new Caller();
        Fresh = null;
        HasVoice = null;
        Written = 0;
        Used.Clear();
        Said.Clear();
    }
}
