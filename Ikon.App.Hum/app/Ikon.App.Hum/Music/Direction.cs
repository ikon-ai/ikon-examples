public enum Mood
{
    AsItIs,
    Happy,
    Sad,
}

/// <summary>What somebody asks of the band. Whatever is null or empty stays as it is.</summary>
/// <param name="Speed">Times the tempo now: 1.15 for faster.</param>
/// <param name="Energy">Steps up or down.</param>
/// <param name="Lead">Who plays the tune from now on.</param>
/// <param name="Sounds">Instruments by their ids. Their players come in with them.</param>
/// <param name="Shift">Semitones up or down.</param>
/// <param name="Chords">Chord names bar by bar.</param>
/// <param name="Enters">Rounds in which the players come in, in the order of <see cref="Player"/>.</param>
public sealed record Direction(string? Style = null, Mood Mood = Mood.AsItIs, double Speed = 1, int Energy = 0, Player? Lead = null, IReadOnlyList<Player>? In = null, IReadOnlyList<Player>? Out = null,
    IReadOnlyList<string>? Sounds = null, int Shift = 0, IReadOnlyList<string>? Chords = null, IReadOnlyList<int>? Enters = null);

/// <summary>Applies directions to a song. Every number is kept within what can be played.</summary>
public static class Directing
{
    /// <summary>A new style may move the tempo by this much. A tune that gets faster than that is not the same tune.</summary>
    private const double MostPull = 1.3;

    public static Song Apply(Song song, Direction direction)
    {
        var (tune, plan) = (song.Tune, song.Plan);
        var parts = song.Parts;

        if (direction.Style is { } id && Styles.All.Any(s => s.Id == id) && id != plan.Style)
        {
            var style = Styles.Find(id);
            var rebarred = TuneRules.Rebar(tune, style.Meter);
            // A second tune was sung to the old bars
            parts = rebarred.Meter == tune.Meter ? parts : [];
            tune = rebarred with { Tempo = Math.Clamp(Math.Clamp(rebarred.Tempo, style.Slowest, style.Fastest), rebarred.Tempo / MostPull, rebarred.Tempo * MostPull) };
            plan = plan with { Style = id, Sounds = [], Chords = [] };
        }

        if (direction.Mood != Mood.AsItIs)
        {
            var isSad = direction.Mood == Mood.Sad;

            if (tune.IsMinor != isSad)
            {
                var before = tune;
                tune = TuneRules.Recolour(tune, isSad);
                parts = [.. parts.Select(p => p with { Notes = TuneRules.Recolour(before with { Notes = p.Notes }, isSad).Notes })];
                plan = plan with { Chords = [] };
            }

            // Asking for the same mood again makes the tune still sadder or happier
            tune = tune with { Tempo = Math.Clamp(tune.Tempo * (isSad ? 0.88 : 1.08), TuneRules.Slowest, TuneRules.Fastest) };
            plan = plan with { Energy = Math.Clamp(plan.Energy + (isSad ? -1 : 1), 0, 3) };
        }

        if (double.IsFinite(direction.Speed) && Math.Abs(direction.Speed - 1) > 0.005)
        {
            tune = tune with { Tempo = Math.Clamp(tune.Tempo * Math.Clamp(direction.Speed, 0.5, 2), TuneRules.Slowest, TuneRules.Fastest) };
        }

        if (direction.Shift != 0)
        {
            var shift = Math.Clamp(direction.Shift, -7, 7);
            var before = tune;
            tune = TuneRules.Transpose(tune, shift);
            parts = [.. parts.Select(p => p with { Notes = TuneRules.Transpose(before with { Notes = p.Notes }, shift).Notes })];
        }

        var sounds = (direction.Sounds ?? []).Select(Sounds.Find).Where(s => direction.Sounds!.Contains(s.Id)).ToList();
        var ins = (direction.In ?? []).Concat(sounds.Select(s => s.Player)).ToHashSet();
        var outs = plan.Out.Concat(direction.Out ?? []).Distinct().Where(p => !ins.Contains(p)).ToList();
        plan = plan with
        {
            Energy = Math.Clamp(plan.Energy + direction.Energy, 0, 3),
            Sounds = [.. plan.Sounds.Where(id => sounds.All(s => s.Player != Sounds.Find(id).Player)), .. sounds.Select(s => s.Id)],
            Chords = direction.Chords is { Count: > 0 } chords ? [.. chords.Take(tune.Bars)] : plan.Chords,
            // A player who is asked for comes in now and not some rounds later
            Enters = [.. (direction.Enters is { Count: 5 } enters ? enters : plan.Enters).Select((round, i) => ins.Contains((Player)i) ? 0 : Math.Clamp(round, 0, 3))],
        };

        // The drums can not play a tune
        if (direction.Lead is { } lead && lead != Player.Drums)
        {
            plan = plan with { Lead = lead, IsLeadFixed = true };
            outs.Remove(lead);
        }

        if (outs.Contains(plan.Lead) || outs.Count == 5)
        {
            var next = new[] { Player.Horn, Player.Reed, Player.Chords, Player.Bass }.FirstOrDefault(p => !outs.Contains(p), plan.Lead);
            outs.Remove(next);
            plan = plan with { Lead = next };
        }

        return song with { Tune = tune, Plan = plan with { Out = outs }, Parts = parts };
    }
}
