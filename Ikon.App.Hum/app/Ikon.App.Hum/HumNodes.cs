/// <summary>The stage with the band, drawn and played in the browser by frontend-node/src/lib/hum.</summary>
public static class HumNodes
{
    private sealed record PlayerData(string Sound, string SoundName, bool IsOut, bool IsLead, int TakenBy);

    private sealed record PersonData(int Client, int Color, string Humming);

    private sealed record PartData(int Player, IEnumerable<int[]> Notes);

    private sealed record StageData(int Number, string Name, string Style, string Key, double Tempo, int Meter, int Bars, bool IsMinor, int Tonic, bool IsTapped, IEnumerable<int[]> Notes, IEnumerable<PartData> Parts, IReadOnlyList<string> Chords,
        IEnumerable<PlayerData> Players, IEnumerable<PersonData> People, bool IsGuestTune, bool IsWaiting, bool IsThinking, bool CanUndo, bool IsKept, string Reply);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="me">The client that looks at the stage.</param>
    /// <param name="isMenuOpen">A dialog is open, so the keys belong to it.</param>
    /// <param name="sendVoiceFor">The id of a kept song that waits for the singer's voice, or empty.</param>
    /// <param name="onTell">Gets what somebody did: a word, and after a colon what it is about.</param>
    public static void Stage(this UIView view, BandView band, int me, bool isMenuOpen, string sendVoiceFor, Func<string, Task> onTell, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var (tune, plan) = (band.Song.Tune, band.Song.Plan);
        var players = Enum.GetValues<Player>().Select(p => new PlayerData(plan.SoundOf(p).Id, plan.SoundOf(p).Name, plan.Out.Contains(p), band.Lead == p, band.Taken.GetValueOrDefault(p)));
        var data = new StageData(band.Number, band.Song.Name, Styles.Find(plan.Style).Name, Scale.KeyName(tune), tune.Tempo, tune.Meter, tune.Bars, tune.IsMinor, tune.Tonic, tune.IsTapped,
            Flat(tune.Notes), band.Song.Parts.Select(p => new PartData((int)p.Player, Flat(p.Notes))), band.Chords, players, band.People.Select(p => new PersonData(p.Client, p.Color, p.Humming)),
            band.IsGuestTune, band.IsWaiting, band.IsThinking, band.CanUndo, band.KeptId != null, band.Reply);

        view.AddNode(
            "hum-stage",
            new Dictionary<string, object?>
            {
                ["band"] = JsonSerializer.Serialize(data, Json),
                ["me"] = me,
                ["isMenuOpen"] = isMenuOpen,
                ["sendVoiceFor"] = sendVoiceFor,
                ["tellId"] = view.CreateAction<string>(args => onTell(args.Value ?? ""), unattended: true),
                ["content"] = $"The band plays {(band.Song.Name.Length > 0 ? band.Song.Name : "your tune")}: {data.Style}, {data.Key}, {tune.Tempo:0} beats a minute, chords {string.Join(" ", band.Chords)}. {(band.IsThinking ? "The band is thinking." : band.Reply)}",
            },
            file: file,
            line: line);
    }

    private static IEnumerable<int[]> Flat(IEnumerable<Note> notes) => notes.Select(n => new[] { n.At, n.Long, n.Pitch });
}
