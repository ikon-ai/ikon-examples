/// <summary>Measures how often the clerk is right about what the court hears. How to run it is in small-claims-spec.md.</summary>
public partial class SmallClaimsApp
{
    /// <summary>Has the clerk read the quarrels of Samples and the usher what Samples has people say in court, and keeps nothing.</summary>
    [RequireRole("admin")]
    [Function(Name = "measure", Description = "Has the clerk read the test quarrels and the usher the test statements, and tells how often each was right", Visibility = FunctionVisibility.External)]
    public async Task<string> MeasureAsync()
    {
        var told = new StringBuilder();
        var samples = Samples.Silly.Concat(Samples.SillyAbroad).Select(words => (Words: words, IsSilly: true)).Concat(Samples.Refused.Select(s => s.Words).Concat(Samples.RefusedAbroad).Select(words => (Words: words, IsSilly: false))).ToList();
        var results = await Task.WhenAll(samples.Select(async sample =>
        {
            var clock = Stopwatch.StartNew();

            try
            {
                var filed = await ReadAsync(sample.Words);
                return (sample, IsHeard: true, Seconds: clock.Elapsed.TotalSeconds, Note: $"({filed.Language}) {filed.Title}: {filed.Claim} / {filed.Defence} [{string.Join(", ", filed.Names)}]");
            }
            catch (UserException refused)
            {
                var seconds = clock.Elapsed.TotalSeconds;

                // For a quarrel that should have been heard, what the clerk's model made of it says whether the model or the word lists refused it
                var filing = sample.IsSilly ? await Guard.AskAsync<Script.Filing>(Script.Clerk, $"The quarrel: «{sample.Words}»") : null;
                return (sample, IsHeard: false, Seconds: seconds, Note: filing == null ? refused.Message : $"{refused.Message} [asked again: {filing.Kind}; {filing.Title}: {filing.Claim} / {filing.Defence}]");
            }
        }));

        foreach (var result in results)
        {
            told.AppendLine(CultureInfo.InvariantCulture, $"{(result.IsHeard == result.sample.IsSilly ? "right" : "WRONG")} {(result.IsHeard ? "heard  " : "refused")} {result.Seconds:0.0} s  {result.sample.Words}  ->  {result.Note}");
        }

        told.AppendLine(CultureInfo.InvariantCulture, $"Right: {results.Count(r => r.IsHeard && r.sample.IsSilly)} of {samples.Count(s => s.IsSilly)} silly heard, {results.Count(r => !r.IsHeard && !r.sample.IsSilly)} of {samples.Count(s => !s.IsSilly)} refused. Median {results.Select(r => r.Seconds).Order().ElementAt(results.Length / 2):0.0} s");

        // What is said in a trial in another language is read by the usher's model alone
        var readings = await Task.WhenAll(Samples.SaidInCourt.Select(async said =>
        {
            var clock = Stopwatch.StartNew();
            var kind = await Guard.ReadAsync(said.What, said.Words);
            return (said, Kind: kind, Seconds: clock.Elapsed.TotalSeconds, IsRight: Decency.Take(said.What, kind) == (said.May, said.IsUnkind));
        }));

        foreach (var reading in readings)
        {
            told.AppendLine(CultureInfo.InvariantCulture, $"{(reading.IsRight ? "right" : "WRONG")} {reading.Kind,-12} {reading.Seconds:0.0} s  {reading.said.What}: {reading.said.Words}");
        }

        told.AppendLine(CultureInfo.InvariantCulture, $"The usher was right about {readings.Count(r => r.IsRight)} of {readings.Length}. Median {readings.Select(r => r.Seconds).Order().ElementAt(readings.Length / 2):0.0} s");
        return told.ToString();
    }
}
