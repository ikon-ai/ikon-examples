/// <summary>Plays the drums of a style, with a fill at the end of each round.</summary>
public static class Drummer
{
    /// <param name="level">0 to 2. Below 0 only the lightest row of the style is played.</param>
    public static IEnumerable<ScoreNote> Bar(Style style, int level, int bar, bool isFill, bool isFirst)
    {
        var steps = style.Meter * Tune.StepsPerBeat;
        var fillFrom = isFill ? steps - style.Fill[0].Hits.Length : steps;
        var rows = level < 0 ? style.Drums[0][..1] : style.Drums[..(level + 1)].SelectMany(r => r);
        var played = new Dictionary<(Drum, int), double>();

        foreach (var row in rows)
        {
            for (var step = 0; step < fillFrom; step++)
            {
                Hit(row.Drum, step, row.Hits[(bar * steps + step) % row.Hits.Length]);
            }
        }

        if (isFill)
        {
            foreach (var row in style.Fill)
            {
                for (var step = 0; step < row.Hits.Length; step++)
                {
                    Hit(row.Drum, fillFrom + step, row.Hits[step]);
                }
            }
        }

        if (isFirst && level > 0)
        {
            played[(Drum.Crash, 0)] = 0.55 + level * 0.12;
        }

        return played.Select(p => new ScoreNote(Player.Drums, (int)p.Key.Item1, p.Key.Item2, 1, p.Value));

        void Hit(Drum drum, int step, char how)
        {
            if (how != '.')
            {
                var loud = how switch { 'X' => 0.95, 'x' => 0.72, _ => 0.4 };
                played[(drum, step)] = Math.Max(loud, played.GetValueOrDefault((drum, step)));
            }
        }
    }
}
