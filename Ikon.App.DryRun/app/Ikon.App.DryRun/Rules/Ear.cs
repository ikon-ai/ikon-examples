/// <summary>What the ear noticed in the sound it was just given.</summary>
public enum Noticed
{
    Nothing,

    /// <summary>Somebody began to speak.</summary>
    Began,

    /// <summary>They have fallen silent for a moment. They may be done, or may go on.</summary>
    Paused,

    /// <summary>They stopped, or have spoken for the longest stretch the ear takes.</summary>
    Ended,
}

/// <summary>
/// Listens to an open microphone and finds each stretch of speech in it: where somebody starts to speak and where they stop. It keeps the sound of the stretch it is in and nothing else,
/// and never more than the longest stretch. It knows nothing of words: a recognizer gets the stretch at a pause or when it has ended.
/// </summary>
/// <param name="longest">The longest stretch, in seconds. Speech that goes on is cut there.</param>
public sealed class Ear(int rate, int channels, double longest)
{
    /// <summary>Sound at least this loud is a voice, as the root mean square of a block of samples between -1 and 1.</summary>
    public const float Quiet = 0.012f;

    /// <summary>While the other side's voice plays, only sound this loud starts a stretch, so that its echo from a loudspeaker does not.</summary>
    public const float Loud = 0.035f;

    /// <summary>This much silence ends a stretch.</summary>
    public const double Pause = 0.6;

    /// <summary>After this much silence the speaker may be done. A recognizer can begin on what was said so far, and loses nothing when they go on.</summary>
    public const double Breath = 0.25;

    /// <summary>A stretch begins when this much of the last quarter of a second was voice.</summary>
    public const double Onset = 0.14;

    /// <summary>A stretch with less voice than this is a cough or a knock, and no recognizer gets it.</summary>
    public const double Least = 0.3;

    private const double Block = 0.02;
    private const double Window = 0.25;
    private const double LeadIn = 0.3;

    private readonly int _width = Math.Max(1, channels);
    private readonly List<float> _sound = [];
    private readonly List<float> _rest = [];
    private readonly Queue<bool> _recent = new();
    private float[] _ended = [];
    private double _silence;

    public int Rate => rate;

    public int Channels => _width;

    /// <summary>Somebody is speaking now.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The stretch reached the longest that the ear takes, so its end is missing.</summary>
    public bool IsCutOff { get; private set; }

    /// <summary>How much of the stretch was voice, in seconds.</summary>
    public double Voiced { get; private set; }

    /// <summary>How long the stretch has been going, in seconds, from the first voice in it.</summary>
    public double Seconds { get; private set; }

    /// <summary>How long ago the last voice in the stretch was, in seconds.</summary>
    public double SinceVoice => _silence;

    /// <summary>Where in the stretch its last voice was, in seconds from its start.</summary>
    public double VoiceUntil => Seconds - _silence;

    public bool IsWorthHearing => Voiced >= Least;

    /// <summary>More than half of the stretch was voice. A fan or a hum that keeps the ear open is not somebody who talks for too long.</summary>
    public bool IsMostlyVoice => Seconds > 0 && Voiced >= Seconds * 0.6;

    private int BlockSize => Math.Max(1, (int)(rate * Block)) * _width;

    /// <summary>Takes what the microphone sent. At most one thing is noticed in one call: what follows it in the same sound is taken up by the next call.</summary>
    /// <param name="isOverVoice">The other side's voice is playing, so only loud sound starts a stretch.</param>
    public Noticed Add(ReadOnlySpan<float> samples, bool isOverVoice = false)
    {
        _rest.AddRange(samples);
        var size = BlockSize;
        var noticed = Noticed.Nothing;
        var used = 0;

        while (_rest.Count - used >= size && noticed == Noticed.Nothing)
        {
            noticed = Hear(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_rest).Slice(used, size), isOverVoice);
            used += size;
        }

        _rest.RemoveRange(0, used);
        return noticed;
    }

    private Noticed Hear(ReadOnlySpan<float> block, bool isOverVoice)
    {
        double sum = 0;

        foreach (var sample in block)
        {
            sum += sample * sample;
        }

        var level = Math.Sqrt(sum / block.Length);

        if (!IsOpen)
        {
            // What was said just before the ear noticed belongs to the stretch
            _sound.AddRange(block);
            var lead = (int)(rate * LeadIn) * _width;

            if (_sound.Count > lead)
            {
                _sound.RemoveRange(0, _sound.Count - lead);
            }

            _recent.Enqueue(level >= (isOverVoice ? Loud : Quiet));

            while (_recent.Count > Window / Block)
            {
                _recent.Dequeue();
            }

            if (_recent.Count(v => v) * Block < Onset)
            {
                return Noticed.Nothing;
            }

            IsOpen = true;
            IsCutOff = false;
            Voiced = _recent.Count(v => v) * Block;
            Seconds = Voiced;
            _silence = 0;
            _recent.Clear();
            return Noticed.Began;
        }

        _sound.AddRange(block);
        Seconds += Block;

        if (level >= Quiet)
        {
            Voiced += Block;
            _silence = 0;
        }
        else
        {
            var before = _silence;
            _silence += Block;

            if (before < Breath && _silence >= Breath && _silence < Pause && Voiced >= Least && Seconds < longest)
            {
                return Noticed.Paused;
            }
        }

        if (Seconds >= longest)
        {
            IsCutOff = true;
            Close();
            return Noticed.Ended;
        }

        if (_silence >= Pause)
        {
            Close();
            return Noticed.Ended;
        }

        return Noticed.Nothing;
    }

    /// <summary>Ends the stretch that is open, as when the other side breaks in or the microphone is turned off. Does nothing when nobody is speaking.</summary>
    /// <returns>Whether a stretch was open.</returns>
    public bool End()
    {
        var wasOpen = IsOpen;

        if (wasOpen)
        {
            Close();
        }

        return wasOpen;
    }

    // The stretch's sound is set aside, so that what the microphone sends next does not push it out
    private void Close()
    {
        IsOpen = false;
        _ended = [.. _sound];
        _sound.Clear();
        _recent.Clear();
    }

    /// <summary>A copy of the sound of the stretch that is open, as far as it has come.</summary>
    public float[] Peek() => [.. _sound];

    /// <summary>The sound of the stretch that ended last. It is given once.</summary>
    public float[] Take()
    {
        var sound = _ended;
        _ended = [];
        return sound;
    }

    /// <summary>Forgets everything, as when the microphone is turned off.</summary>
    public void Reset()
    {
        IsOpen = false;
        IsCutOff = false;
        Voiced = 0;
        Seconds = 0;
        _sound.Clear();
        _rest.Clear();
        _recent.Clear();
        _ended = [];
        _silence = 0;
    }
}

/// <summary>
/// Which early answer of the recognizer may stand for a whole stretch. At a pause the stretch so far is sent ahead, so that the answer does not wait if the speaker is done.
/// Such an answer is used only when no voice followed it: otherwise the whole stretch is sent again, and nothing that was said after the pause is lost, however many pauses there were.
/// </summary>
public sealed class Guessing<T> where T : class
{
    /// <summary>A stretch is sent ahead at most this often, so a speech full of pauses costs no more than this many recognitions and one for the whole.</summary>
    public const int Most = 3;

    private T? _guess;
    private double _coveredUntil;

    public int Asked { get; private set; }

    /// <summary>Whether the stretch may be sent ahead once more.</summary>
    public bool MayAsk => Asked < Most;

    /// <param name="voiceUntil">Where in the stretch its last voice was, in seconds, when the answer was asked for.</param>
    public void Keep(T guess, double voiceUntil)
    {
        Asked++;
        _guess = guess;
        _coveredUntil = voiceUntil;
    }

    /// <summary>The early answer, when it covers everything that was said in the stretch, and else nothing.</summary>
    /// <param name="voiceUntil">Where in the stretch its last voice was, in seconds, now that it has ended.</param>
    public T? Use(double voiceUntil) => _guess != null && voiceUntil <= _coveredUntil + 0.005 ? _guess : null;

    public void Reset()
    {
        _guess = null;
        _coveredUntil = 0;
        Asked = 0;
    }
}

/// <summary>Sound as a recognizer needs it: one channel at 16,000 samples a second. A stretch from a microphone has up to six times as many samples, which only take longer to send.</summary>
public static class Speech
{
    public const int Rate = 16000;

    /// <summary>Mixes the channels into one and brings the sound down to <see cref="Rate"/> by averaging the samples that fall on each new one. Sound that is already slower is only mixed.</summary>
    public static (float[] Samples, int Rate) ForRecognizer(ReadOnlySpan<float> samples, int rate, int channels)
    {
        var width = Math.Max(1, channels);
        var frames = samples.Length / width;

        if (rate <= Rate)
        {
            var mixed = new float[frames];

            for (var i = 0; i < frames; i++)
            {
                mixed[i] = Mix(samples, i, width);
            }

            return (mixed, rate);
        }

        var length = (int)((long)frames * Rate / rate);
        var sound = new float[length];

        for (var i = 0; i < length; i++)
        {
            var from = (int)((long)i * rate / Rate);
            var to = Math.Min(frames, Math.Max(from + 1, (int)((long)(i + 1) * rate / Rate)));
            float sum = 0;

            for (var f = from; f < to; f++)
            {
                sum += Mix(samples, f, width);
            }

            sound[i] = sum / (to - from);
        }

        return (sound, Rate);
    }

    private static float Mix(ReadOnlySpan<float> samples, int frame, int width)
    {
        float sum = 0;

        for (var c = 0; c < width; c++)
        {
            sum += samples[frame * width + c];
        }

        return sum / width;
    }
}
