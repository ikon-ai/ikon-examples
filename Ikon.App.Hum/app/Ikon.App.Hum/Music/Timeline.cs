/// <summary>A score, and the moment at which one of its bars begins.</summary>
/// <param name="Number">Tells this cue from the ones before it.</param>
/// <param name="StartsAt">Milliseconds on the band's clock.</param>
/// <param name="FromBar">The bar of the score that begins then.</param>
/// <param name="CountIn">Beats that the drummer counts before it.</param>
public sealed record Cue(int Number, Score Score, double StartsAt, int FromBar, int CountIn)
{
    public double BeatMs => 60000 / Score.Tempo;

    public double BarMs => BeatMs * Score.Meter;
}

/// <summary>Everybody's music runs on one clock. A change is told ahead of time and lands on a bar line, so all devices change together.</summary>
public static class Timeline
{
    /// <summary>A change has to reach every phone before its bar begins.</summary>
    public const double AheadMs = 450;

    /// <summary>A new tune begins after a short count.</summary>
    public static Cue Begin(int number, Score score, double now)
    {
        var beat = 60000 / score.Tempo;
        var count = beat * 2 <= 1150 ? 2 : 1;
        return new Cue(number, score, now + AheadMs * 0.6 + count * beat, 0, count);
    }

    /// <summary>The next bar line that everybody can still be told about.</summary>
    public static (double At, int Bar) NextBar(Cue cue, double now)
    {
        var bars = (int)Math.Max(0, Math.Ceiling((now + AheadMs - cue.StartsAt) / cue.BarMs));
        return (cue.StartsAt + bars * cue.BarMs, (cue.FromBar + bars) % cue.Score.Bars);
    }

    /// <summary>Goes on with a changed score at the next bar. The tune goes on where it is, also when its bars were counted anew.</summary>
    public static Cue Change(Cue cue, int number, Score score, double now)
    {
        var (at, bar) = NextBar(cue, now);
        var share = bar / (double)cue.Score.Bars * score.Bars;
        return new Cue(number, score, at, (int)Math.Round(share) % score.Bars, 0);
    }
}
