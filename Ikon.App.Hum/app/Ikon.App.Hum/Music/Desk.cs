/// <summary>Where the parts are put together: places become ticks, eighths get their swing, and nobody plays like a machine.</summary>
public sealed class Desk(Tune tune, Style style, int rounds)
{
    private readonly List<ScoreNote> _notes = [];
    private readonly int _loop = rounds * tune.Steps * Score.TicksPerStep;

    /// <summary>A place in ticks, with the second half of each beat coming later the more the style swings.</summary>
    public static int Ticks(int step, double swing)
    {
        var beat = (int)Math.Floor(step / (double)Tune.StepsPerBeat);
        var part = (step - beat * Tune.StepsPerBeat) / (double)Tune.StepsPerBeat;
        var half = 0.5 + swing / 6;
        var swung = part <= 0.5 ? part * 2 * half : half + (part - 0.5) * 2 * (1 - half);
        return beat * Score.TicksPerBeat + (int)Math.Round(swung * Score.TicksPerBeat);
    }

    /// <summary>Adds notes whose places count from the start of the tune.</summary>
    public void Add(Player player, int round, IReadOnlyList<Note> notes, double loud, bool isTune = false)
    {
        foreach (var note in notes)
        {
            var at = round * tune.Steps + note.At;
            var start = Ticks(at, style.Swing);
            var end = Ticks(at + note.Long, style.Swing);
            // On a strong beat a player leans in a little
            var accent = Scale.Mod(note.At, tune.StepsPerBar) == 0 ? 1.06 : Scale.Mod(note.At, 4) == 0 ? 1 : 0.94;
            var length = player == Player.Drums ? Score.TicksPerStep : (int)((end - start) * (isTune ? 0.95 : 0.92));
            // Notes of one strum differ by their pitch, so a chord is rolled and not struck
            var human = Human(at, player, player == Player.Chords ? note.Pitch : 0);
            var late = player switch
            {
                _ when isTune => human / 2,
                Player.Chords => Math.Max(0, human + 1),
                _ => human / 2,
            };
            Put(new ScoreNote(player, note.Pitch, start + late, Math.Max(6, length), Math.Clamp(note.Loud * loud * accent * (1 + human * 0.02), 0.05, 1), isTune && at < 0));
        }
    }

    /// <summary>Adds one bar of drums whose places are sixteenths from the bar line.</summary>
    public void AddSteps(int round, int bar, IEnumerable<ScoreNote> hits, double loud)
    {
        foreach (var hit in hits)
        {
            var step = round * tune.Steps + bar * tune.StepsPerBar + hit.Start;
            Put(hit with { Start = Ticks(step, style.Swing), Long = Score.TicksPerStep, Loud = Math.Clamp(hit.Loud * loud * (1 + Human(step, Player.Drums, hit.Pitch) * 0.03), 0.05, 1) });
        }
    }

    /// <summary>One more bar after the last round: everybody lands on the home chord. It is heard only when the music ends.</summary>
    public void End(Chord home, Player lead, Tune sung, Plan plan)
    {
        var bar = tune.StepsPerBar * Score.TicksPerStep;

        void Land(Player player, int pitch, double loud)
        {
            if (player == lead || !plan.Out.Contains(player))
            {
                _notes.Add(new ScoreNote(player, pitch, _loop, bar, loud));
            }
        }

        var last = Voices.Fit(sung.Notes, plan.SoundOf(lead))[^1].Pitch;
        Land(lead, Scale.Nearest(last, home.Tones.Take(3).ToList()), 0.75);
        Land(Player.Drums, (int)Drum.Crash, 0.6);
        Land(Player.Drums, (int)Drum.Kick, 0.7);

        if (lead != Player.Bass)
        {
            Land(Player.Bass, Scale.Into(home.Root + 24, 28, 45), 0.85);
        }

        if (lead != Player.Chords)
        {
            foreach (var pitch in Voices.Lead([home], plan.SoundOf(Player.Chords).Middle - 4)[0])
            {
                Land(Player.Chords, pitch, 0.6);
            }
        }
    }

    public IReadOnlyList<ScoreNote> Done() => [.. _notes.OrderBy(n => n.Start).ThenBy(n => n.Player).ThenBy(n => n.Pitch)];

    // What leads into the first bar is played at the end of the last one
    private void Put(ScoreNote note) => _notes.Add(note with { Start = note.IsPickup ? Scale.Mod(note.Start, _loop) : Math.Clamp(note.Start, 0, _loop - 1) });

    /// <summary>-2 to 2, always the same for the same place, so everybody's copy of the music is alike.</summary>
    private static int Human(int step, Player player, int pitch)
    {
        var mixed = (uint)(step * 73856093 ^ (int)player * 19349663 ^ pitch * 83492791);
        mixed ^= mixed >> 13;
        mixed *= 0x5bd1e995;
        mixed ^= mixed >> 15;
        return (int)(mixed % 5) - 2;
    }
}
