/// <summary>What people do with the band: hum, press, and play along.</summary>
public partial class HumApp
{
    private const int MostTapsPerSecond = 25;

    /// <summary>The others hear a press at the same place of the next bar, so it can not be further away than this.</summary>
    private const double LongestAheadMs = 9000;

    /// <summary>Nobody hums faster than this.</summary>
    private const double ShortestHumMs = 700;

    private readonly ConcurrentDictionary<int, (long Second, int Count)> _taps = new();
    private readonly ConcurrentDictionary<int, double> _hummedAt = new();

    private async Task HearAsync(HumTune heard, int client)
    {
        if (!_bands.TryGetValue(client, out var band) || Now - _hummedAt.GetValueOrDefault(client, double.NegativeInfinity) < ShortestHumMs)
        {
            return;
        }

        _hummedAt[client] = Now;
        band.SetHumming(client, "");
        var notes = heard.Notes.Chunk(4).Where(n => n.Length == 4).Take(TuneRules.MostNotes + 1).Select(n => new Note(n[0], n[1], n[2], n[3] / 100.0)).ToList();

        if (heard.IsPart)
        {
            AddPart(band, notes);
            await ShowAsync(band, isChanged: true);
            return;
        }

        var tune = TuneRules.Check(new Tune(heard.Tempo, heard.Meter, heard.Tonic, heard.IsMinor, heard.Bars, heard.IsSwung, heard.IsTapped, notes));

        if (tune == null)
        {
            Log.Instance.Debug($"A tune of client {client} was refused: {notes.Count} notes, {heard.Bars} bars");
            _problem.SetFor(client, "The band could not follow your humming. Hum a short tune.");
            await ShowAsync(band, isChanged: false);
            return;
        }

        var version = band.Begin(Song.From(tune), Now, take: new Take(client, heard.Take));
        await ShowAsync(band, isChanged: true);
        // The rules' own arrangement plays already. The AI's ideas come in at a bar line when they are ready.
        Imagine(band, client, version);
    }

    private void AddPart(Band band, List<Note> notes)
    {
        var said = "";
        band.Change(song =>
        {
            var chords = band.Cue.Score.Chords;
            var fitted = TuneRules.FitPart(notes, song.Tune, chords);
            var player = new[] { Player.Reed, Player.Horn, Player.Chords }.FirstOrDefault(p => p != song.Plan.Lead && song.Parts.All(x => x.Player != p), Player.Reed);
            var part = new Part(player, fitted);
            said = $"The {song.Plan.SoundOf(player).Name} plays your second voice now";
            return Directing.Apply(song with { Parts = [.. song.Parts.Where(p => p.Player != player), part] }, new Direction(In: [player]));
        }, Now);
        band.Say(said);
    }

    /// <summary>Does what the stage tells: a word, and after a colon what it is about.</summary>
    private async Task TellAsync(string what)
    {
        var client = ReactiveScope.ClientId;
        var band = BandOf(client);
        var (word, about) = what.Split(':', 2) is [var first, var rest] ? (first, rest) : (what, "");
        _problem.Value = null;

        switch (word)
        {
            case "open":
                await app.SendMessageAsync(CueOf(band), client);
                await SendVoiceAsync(band, client);
                return;

            case "humming":
                band.SetHumming(client, about is "tune" or "part" ? about : "");
                break;

            case "play":
                band.Restart(Now, await VoiceMsAsync(band));
                await ShowAsync(band, isChanged: true);
                return;

            case "voice" when int.TryParse(about, CultureInfo.InvariantCulture, out var take):
                _take.Value = take;
                return;

            case "undo":
                band.Undo(Now);
                await ShowAsync(band, isChanged: true);
                return;

            case "keep":
                OpenKeep(band);
                return;

            case "lead" when PlayerOf(about) is { } lead:
                await DirectAsync(band, new Direction(Lead: lead));
                return;

            case "out" when PlayerOf(about) is { } leaves:
                await DirectAsync(band, new Direction(Out: [leaves]));
                return;

            case "in" when PlayerOf(about) is { } comes:
                await DirectAsync(band, new Direction(In: [comes]));
                return;

            case "sound" when Sounds.All.Any(s => s.Id == about):
                await DirectAsync(band, new Direction(Sounds: [about]));
                return;

            case "take" when PlayerOf(about) is { } player:
                if (band.WhyNotTake(player, client) is { } reason)
                {
                    throw new UserException(reason);
                }

                band.Take(player, client, Now);
                await ShowAsync(band, isChanged: true);
                return;

            case "give":
                await ShowAsync(band, band.Release(client, Now));
                return;

            case "move" when about.Split(',') is [var index, var pitch] && int.TryParse(index, CultureInfo.InvariantCulture, out var i) && int.TryParse(pitch, CultureInfo.InvariantCulture, out var p):
                band.Change(song => song with { Tune = TuneRules.Move(song.Tune, i, p) }, Now);
                await ShowAsync(band, isChanged: true);
                return;

            case "drop" when int.TryParse(about, CultureInfo.InvariantCulture, out var gone):
                band.Change(song => song with { Tune = TuneRules.Drop(song.Tune, gone) }, Now);
                await ShowAsync(band, isChanged: true);
                return;
        }

        await ShowAsync(band, isChanged: false);
    }

    private static Player? PlayerOf(string number) => int.TryParse(number, CultureInfo.InvariantCulture, out var n) && Enum.IsDefined((Player)n) ? (Player)n : null;

    private async Task DirectAsync(Band band, Direction direction)
    {
        band.Say("");
        band.Change(song => Directing.Apply(song, direction), Now);
        await ShowAsync(band, isChanged: true);
    }

    /// <summary>Tells the others about a press on a pad, early enough for them to play it in time.</summary>
    private async Task PassOnAsync(HumTap tap, int client)
    {
        var second = (long)(Now / 1000);
        var count = _taps.AddOrUpdate(client, (second, 1), (_, last) => last.Second == second ? (second, last.Count + 1) : (second, 1)).Count;

        if (count > MostTapsPerSecond || !_bands.TryGetValue(client, out var band) || tap.Pad is < 0 or >= Pads.Count || !band.IsTakenBy((Player)tap.Player, client) || !(tap.At > Now && tap.At < Now + LongestAheadMs))
        {
            return;
        }

        var others = band.Clients.Where(c => c != client).ToList();

        if (others.Count > 0)
        {
            await app.SendMessageAsync(new HumTap { Player = tap.Player, Pad = tap.Pad, At = tap.At, Loud = Math.Clamp(tap.Loud, 0.1, 1), Who = client }, others);
        }
    }
}
