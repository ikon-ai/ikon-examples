using System.Globalization;

namespace Ikon.App.Demake;

/// <summary>
/// The VOX tracker: chip music as plain text, written by hand or by a model.
///
///     tempo = 112
///     order = "AB"
///     p1 = lead            # instrument by preset name or [inst x] section
///     saw = bass
///
///     [inst wobble]        # custom instrument for `p2 = wobble`
///     adsr = 0 4 9 5
///     pw = 96
///     vib = 25 6
///
///     [A]
///     p1  = "E5 . G5 . A5 - - . | G5 . A5 - B5 - - ."
///     tri = "A2 - - - A2 - - - | F2 - - - G2 - - -"
///     saw = "A1 . . A1 . . A1 . | F1 . . F1 . . G1 ."
///     noi = "x . h . x . h h | x . h . s . o ."
///
/// Channels: p1/p2 (pulse), tri, saw, noi. Note tokens are pitch+octave
/// (C0–B7, # for sharp); '-' sustains, '.' rests, '|' is cosmetic. The noise
/// channel speaks drum: x = kick, h = hat, o = open hat, s = snare. Four rows
/// per beat. Without instruments every channel keeps its classic built-in
/// sound — the cart just calls Play every frame, immediate-mode like
/// everything else on this console.
///
/// An instrument that swells rather than strikes is triggered a few frames
/// EARLY, worked out from its own attack, so what you hear lands on the row it
/// is written on instead of after it. `anticipate = off` (or a frame count)
/// overrides the derivation.
/// </summary>
public sealed class VoxTracker
{
    /// <summary>Per-channel levels of the last Play call, 0-255 — for meters.</summary>
    public int[] Levels { get; } = new int[5];

    /// <summary>The row the playhead is on — what a tracker display scrolls past.</summary>
    public int PlayRow { get; private set; }

    /// <summary>Rows in the whole ordered song, so a display can show position.</summary>
    public int TotalRows => _totalRows;

    private const int RowsPerBeat = 4;

    // The ordered patterns flattened into one row list per channel. A note is
    // held with sustains that carry over bar lines, so resolving one means
    // walking back through the SONG; a pattern is a writing convenience and
    // has no meaning to the playhead.
    private readonly int[][] _songRows = new int[5][];
    private readonly VoxInstrument[] _instruments;
    private readonly int[] _anticipation = new int[5];
    private readonly int _tempo;
    private readonly int _totalRows;

    /// <summary>Rows per second, times 3600, so row timing stays in integers.</summary>
    private int RowRate => _tempo * RowsPerBeat;

    private VoxTracker(List<int[][]> orderedPatterns, VoxInstrument[] instruments, int tempo)
    {
        _instruments = instruments;
        _tempo = Math.Max(30, tempo);
        _totalRows = orderedPatterns.Sum(p => p[0].Length);

        for (var channel = 0; channel < 5; channel++)
        {
            _songRows[channel] = new int[_totalRows];
            var at = 0;

            foreach (var pattern in orderedPatterns)
            {
                Array.Copy(pattern[channel], 0, _songRows[channel], at, pattern[channel].Length);
                at += pattern[channel].Length;
            }

            _anticipation[channel] = instruments[channel].AnticipationFrames(FramesInRow);
        }
    }

    /// <summary>The first frame of a row, rounded up — the row starts when the clock reaches it.</summary>
    private int FrameOfRow(long row) => (int)((row * 3600 + RowRate - 1) / RowRate);

    /// <summary>
    /// Where a playhead sits after a number of frames: the row it has reached
    /// across the whole song, and how far into that row it is.
    /// </summary>
    private (int GlobalRow, int FrameInRow) Locate(int elapsed)
    {
        // Rows advance on the exact tempo: one division at the end rather than
        // a per-row one, so the error cannot accumulate and a row lands on the
        // frame the beat actually falls on.
        var rowsElapsed = (long)elapsed * RowRate / 3600;
        return ((int)(rowsElapsed % _totalRows), elapsed - FrameOfRow(rowsElapsed));
    }

    /// <summary>
    /// Parse tracker text. Throws with a line-precise message on bad input —
    /// a music typo should fail like a sprite typo does.
    /// </summary>
    public static VoxTracker Parse(string text)
    {
        var tempo = 120;
        var order = "";
        var assignments = new Dictionary<int, string>();
        var patterns = new Dictionary<string, Dictionary<string, string>>();
        var instrumentSections = new Dictionary<string, Dictionary<string, string>>();
        Dictionary<string, string>? current = null;
        var currentIsInstrument = false;
        string[] channelKeys = ["p1", "p2", "tri", "saw", "noi"];

        foreach (var rawLine in text.Split('\n'))
        {
            var line = StripComment(rawLine).Trim();

            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var name = line[1..^1].Trim();

                if (name.StartsWith("inst ", StringComparison.Ordinal))
                {
                    current = [];
                    currentIsInstrument = true;
                    instrumentSections[name[5..].Trim()] = current;
                }
                else
                {
                    current = [];
                    currentIsInstrument = false;
                    patterns[name] = current;
                }

                continue;
            }

            var eq = line.IndexOf('=');

            if (eq < 0)
            {
                throw new ArgumentException($"Tracker line is neither [pattern] nor key = value: \"{line}\"");
            }

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim().Trim('"');

            if (current == null)
            {
                var channelIndex = Array.IndexOf(channelKeys, key);

                if (channelIndex >= 0)
                {
                    assignments[channelIndex] = value;
                    continue;
                }

                switch (key)
                {
                    case "tempo":
                        tempo = int.Parse(value, CultureInfo.InvariantCulture);
                        break;

                    case "order":
                        order = value;
                        break;

                    default:
                        throw new ArgumentException($"Unknown tracker setting \"{key}\"");
                }
            }
            else
            {
                if (currentIsInstrument && Array.IndexOf(channelKeys, key) >= 0)
                {
                    throw new ArgumentException(
                        $"Channel assignment \"{key} = {value}\" is inside an [inst] section — channel assignments are header keys and must come before any [section]");
                }

                current[key] = value;
            }
        }

        if (order.Length == 0)
        {
            order = string.Concat(patterns.Keys);
        }

        var orderedPatterns = new List<int[][]>();

        foreach (var patternName in order.Select(c => c.ToString()))
        {
            if (!patterns.TryGetValue(patternName, out var channels))
            {
                throw new ArgumentException($"Order references pattern \"{patternName}\" which is not defined");
            }

            orderedPatterns.Add(ParsePattern(patternName, channels));
        }

        var instruments = new VoxInstrument[5];

        for (var channel = 0; channel < 5; channel++)
        {
            if (!assignments.TryGetValue(channel, out var instrumentName))
            {
                instruments[channel] = VoxInstrument.ChannelDefault(channel);
            }
            else if (instrumentSections.TryGetValue(instrumentName, out var definition))
            {
                instruments[channel] = ParseInstrument(instrumentName, definition, channel);
            }
            else
            {
                instruments[channel] = VoxInstrument.Preset(instrumentName, channel);
            }
        }

        // Row timing is derived from the tempo per frame rather than baked into
        // a frames-per-row constant. At 120 BPM a row is 7.5 frames, and an
        // integer frames-per-row could only truncate that to 7 — a song asking
        // for 120 played at 128.6, and every tempo that did not divide 3600
        // landed on the wrong side of its own beat.
        return new VoxTracker(orderedPatterns, instruments, tempo);
    }

    /// <summary>
    /// The note text on one channel at an absolute song row — what a tracker
    /// display prints. Empty string for a rest, "---" for a held note.
    /// </summary>
    public string NoteAt(int channel, int songRow)
    {
        if (_totalRows == 0 || channel is < 0 or > 4)
        {
            return "";
        }

        var row = ((songRow % _totalRows) + _totalRows) % _totalRows;
        var cell = _songRows[channel][row];

        if (cell == Sustain)
        {
            return "---";
        }

        if (cell <= 0)
        {
            return "";
        }

        // Stored as MIDI, so the octave is the same arithmetic reversed.
        string[] names = ["C-", "C#", "D-", "D#", "E-", "F-", "F#", "G-", "G#", "A-", "A#", "B-"];
        return names[cell % 12] + (cell / 12 - 1);
    }

    /// <summary>
    /// Drive the chip for this frame. Call every tick from cart Update. Pass
    /// the frame the song was (re)started on so it plays from bar one — with
    /// no offset the position rides the global clock, radio-style.
    /// </summary>
    public void Play(Chip chip, int startFrame = 0)
    {
        Array.Clear(Levels);

        if (_totalRows == 0)
        {
            return;
        }

        var elapsed = Math.Max(0, chip.Frame - startFrame);
        var here = Locate(elapsed);
        PlayRow = here.GlobalRow;

        for (var channel = 0; channel < 5; channel++)
        {
            // Placement is part of the instrument, so a song arranges itself:
            // the cart never has to know which voice carries the lead.
            var placement = _instruments[channel];
            chip.Mix(
                channel,
                pan: placement.Pan,
                filter: placement.Filter,
                reverb: placement.Reverb,
                chorus: placement.Chorus);

            // An instrument that names a cutoff takes its voice's filter off
            // the console-wide setting for as long as it plays.
            if (placement.Cutoff is { } cutoff)
            {
                chip.VoiceFilter(channel, cutoff, placement.Resonance, placement.FilterMode);
            }

            // A channel whose instrument swells rather than strikes runs its
            // own playhead a few frames ahead of the song's, so its notes are
            // heard on the beat instead of after it. Everything else holds
            // still: the display, the rest of the band, and every note length.
            var at = _anticipation[channel] == 0 ? here : Locate(elapsed + _anticipation[channel]);
            var (note, framesHeld) = ResolveNote(channel, at.GlobalRow, at.FrameInRow);

            if (note == 0)
            {
                continue;
            }

            if (channel == 4)
            {
                PlayDrum(chip, note, framesHeld);
                continue;
            }

            var inst = _instruments[channel];
            var seconds = chip.Frame / (double)Demake64.TicksPerSecond;
            var midi = note;

            if (inst.Arp.Length > 0)
            {
                midi += inst.Arp[framesHeld % inst.Arp.Length];
            }

            var freq = NoteFreq(midi);

            if (inst.VibCents > 0)
            {
                freq *= Math.Pow(2, inst.VibCents * Math.Sin(2 * Math.PI * inst.VibRate * seconds) / 1200.0);
            }

            var width = inst.Pw;

            if (inst.PwmDepth > 0)
            {
                width = Math.Clamp(width + (int)(inst.PwmDepth * Math.Sin(2 * Math.PI * inst.PwmRate * seconds)), 1, 254);
            }

            Levels[channel] = (int)(inst.Env.LevelAt(framesHeld) * inst.Vol);

            var wave = inst.Wave ?? channel switch
            {
                0 or 1 => VoxWave.Pulse,
                2 => VoxWave.Tri,
                _ => VoxWave.Saw
            };

            chip.Vox(channel, wave, freq, inst.Vol,
                shape: wave == VoxWave.Pulse ? width : 0,
                env: inst.Env,
                retrig: framesHeld == 0,
                detuneCents: inst.Detune);
        }
    }

    private void PlayDrum(Chip chip, int drum, int framesHeld)
    {
        // Drums: 1 = kick, 2 = hat, 3 = open hat, 4 = snare.
        var (peak, pitch, decay) = drum switch
        {
            1 => (170, 4, 22),
            2 => (70, 12, 18),
            3 => (90, 11, 6),
            _ => (140, 9, 14)
        };

        var volume = Math.Max(0, peak - framesHeld * decay);
        Levels[4] = volume;

        if (volume > 0)
        {
            chip.Noise(volume, pitch);
        }
    }

    /// <summary>A row's nominal length in frames — for how long a sustain has run.</summary>
    private int FramesInRow => Math.Max(1, 3600 / RowRate);

    private (int Note, int FramesHeld) ResolveNote(int channel, int globalRow, int frameInRow)
    {
        // Walk back through sustains to the note-on row so the envelope knows
        // how long the note has been sounding. The walk runs over the song and
        // not the pattern: a note held over a bar line is written as sustains
        // at the head of the NEXT pattern, and a walk that wraps inside one
        // pattern cannot see the note-on those sustains continue. It would
        // find whatever note came last in the same bar, or — for a bar that is
        // nothing but sustain — no note at all, and drop the voice.
        var rows = _songRows[channel];
        var at = globalRow;
        var held = frameInRow;

        for (var steps = 0; rows[at] == Sustain; steps++)
        {
            if (steps >= _totalRows)
            {
                return (0, 0);
            }

            at = (at - 1 + _totalRows) % _totalRows;
            held += FramesInRow;
        }

        return rows[at] <= 0 ? (0, 0) : (rows[at], held);
    }

    private const int Sustain = -1;

    private static VoxInstrument ParseInstrument(string name, Dictionary<string, string> definition, int channel)
    {
        var inst = VoxInstrument.ChannelDefault(channel);

        foreach (var (key, value) in definition)
        {
            var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            try
            {
                inst = key switch
                {
                    "adsr" => inst with
                    {
                        Env = new Adsr(
                            int.Parse(parts[0], CultureInfo.InvariantCulture),
                            int.Parse(parts[1], CultureInfo.InvariantCulture),
                            int.Parse(parts[2], CultureInfo.InvariantCulture),
                            int.Parse(parts[3], CultureInfo.InvariantCulture))
                    },
                    "wave" => inst with
                    {
                        Wave = parts[0] switch
                        {
                            "pulse" => VoxWave.Pulse,
                            "tri" => VoxWave.Tri,
                            "saw" => VoxWave.Saw,
                            "noise" => VoxWave.Noise,
                            _ => throw new ArgumentException($"wave must be pulse/tri/saw/noise, not \"{parts[0]}\"")
                        }
                    },
                    "pw" => inst with { Pw = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 1, 254) },
                    "pwm" => inst with
                    {
                        PwmDepth = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 0, 127),
                        PwmRate = double.Parse(parts[1], CultureInfo.InvariantCulture)
                    },
                    "vib" => inst with
                    {
                        VibCents = int.Parse(parts[0], CultureInfo.InvariantCulture),
                        VibRate = double.Parse(parts[1], CultureInfo.InvariantCulture)
                    },
                    "arp" => inst with { Arp = parts.Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray() },
                    "vol" => inst with { Vol = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 0, 255) },
                    "pan" => inst with { Pan = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), -100, 100) },
                    "reverb" => inst with { Reverb = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 0, 255) },
                    "chorus" => inst with { Chorus = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 0, 255) },
                    "filter" => inst with { Filter = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 0, 255) },
                    "detune" => inst with { Detune = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), -127, 127) },
                    "cutoff" => inst with { Cutoff = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 1, 16000) },
                    "res" => inst with { Resonance = Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 0, 255) },
                    "fmode" => inst with
                    {
                        FilterMode = parts[0] switch
                        {
                            "low" => VoxFilter.Low,
                            "band" => VoxFilter.Band,
                            "high" => VoxFilter.High,
                            "notch" => VoxFilter.Notch,
                            _ => throw new ArgumentException($"unknown filter mode \"{parts[0]}\" (low/band/high/notch)")
                        }
                    },
                    "anticipate" => inst with
                    {
                        Anticipate = parts[0] switch
                        {
                            "auto" => (int?)null,
                            "off" => 0,
                            _ => Math.Clamp(int.Parse(parts[0], CultureInfo.InvariantCulture), 0, 60)
                        }
                    },
                    _ => throw new ArgumentException($"unknown key \"{key}\" (adsr/wave/pw/pwm/vib/arp/vol/pan/reverb/chorus/filter/detune/cutoff/res/fmode/anticipate)")
                };
            }
            catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException)
            {
                throw new ArgumentException($"Instrument [inst {name}] {key} = \"{value}\" does not parse", ex);
            }
        }

        return inst;
    }

    private static int[][] ParsePattern(string name, Dictionary<string, string> channels)
    {
        string[] channelKeys = ["p1", "p2", "tri", "saw", "noi"];
        var rows = new int[5][];
        var length = -1;

        for (var channel = 0; channel < 5; channel++)
        {
            if (!channels.TryGetValue(channelKeys[channel], out var line))
            {
                rows[channel] = [];
                continue;
            }

            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t != "|")
                .ToArray();

            rows[channel] = tokens.Select(t => ParseToken(name, channelKeys[channel], t)).ToArray();

            if (length == -1)
            {
                length = rows[channel].Length;
            }
            else if (rows[channel].Length != length)
            {
                throw new ArgumentException(
                    $"Pattern [{name}] channel {channelKeys[channel]} has {rows[channel].Length} rows; others have {length}");
            }
        }

        if (length <= 0)
        {
            throw new ArgumentException($"Pattern [{name}] has no channels");
        }

        for (var channel = 0; channel < 5; channel++)
        {
            if (rows[channel].Length == 0)
            {
                rows[channel] = new int[length];
            }
        }

        return rows;
    }

    private static int ParseToken(string pattern, string channel, string token)
    {
        switch (token)
        {
            case ".":
                return 0;

            case "-":
                return Sustain;

            case "x":
                return 1;

            case "h":
                return 2;

            case "o":
                return 3;

            case "s":
                return 4;
        }

        // Note name: letter, optional #, octave digit — stored as MIDI number.
        var letter = char.ToUpperInvariant(token[0]);
        var semitone = letter switch
        {
            'C' => 0, 'D' => 2, 'E' => 4, 'F' => 5, 'G' => 7, 'A' => 9, 'B' => 11,
            _ => throw new ArgumentException($"Pattern [{pattern}] channel {channel}: bad token \"{token}\"")
        };

        var at = 1;

        if (at < token.Length && token[at] == '#')
        {
            semitone++;
            at++;
        }

        if (at >= token.Length || !char.IsDigit(token[at]))
        {
            throw new ArgumentException($"Pattern [{pattern}] channel {channel}: token \"{token}\" needs an octave digit");
        }

        var octave = token[at] - '0';
        return 12 * (octave + 1) + semitone;
    }

    private static double NoteFreq(int midiNote) =>
        440.0 * Math.Pow(2.0, (midiNote - 69) / 12.0);

    /// <summary>
    /// A '#' starts a comment only outside double quotes AND at the start of
    /// the line or after whitespace — glued to a note letter it is always a
    /// sharp (C#5), quoted or not. A naive Split('#') silently truncated every
    /// sharp note to its natural.
    /// </summary>
    private static string StripComment(string line)
    {
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (line[i] == '#' && !inQuotes && (i == 0 || char.IsWhiteSpace(line[i - 1])))
            {
                return line[..i];
            }
        }

        return line;
    }
}
