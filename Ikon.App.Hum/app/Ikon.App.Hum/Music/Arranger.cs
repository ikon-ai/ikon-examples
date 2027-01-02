/// <summary>
/// Turns a song into everything the band plays. The tune goes round four times and grows: first the tune with a light band, then
/// a second voice, then somebody else takes the tune, then everybody.
/// </summary>
public static class Arranger
{
    private static readonly double[] RoundLoudness = [0.88, 0.95, 0.9, 1];
    private static readonly int[] RoundLevels = [0, 1, 1, 2];

    public static Score Arrange(Song song)
    {
        var (tune, plan) = (song.Tune, song.Plan);
        var style = Styles.Find(plan.Style);
        var chords = Harmony.For(tune.IsTapped ? tune with { Notes = [] } : tune, plan.Chords.Count > 0 ? plan.Chords : tune.IsTapped ? Usual(tune) : null, style.IsRich);
        var sung = tune.IsTapped ? tune with { Notes = Voices.Sing(tune, chords) } : tune;
        // A long tune goes round twice, or the song would take minutes
        var rounds = tune.Bars >= 16 ? 2 : 4;
        var desk = new Desk(tune, style, rounds);
        var leads = Enumerable.Range(0, rounds).Select(r => LeadOf(plan, song.Parts, r, rounds)).ToList();
        var strummed = Voices.Lead(chords, plan.SoundOf(Player.Chords).Middle - 4);

        for (var round = 0; round < rounds; round++)
        {
            var stage = rounds == 4 ? round : round * 3;
            var loud = RoundLoudness[stage] * (0.8 + plan.Energy * 0.08);
            var level = Math.Min(2, RoundLevels[stage] + plan.Energy - 1);
            var lead = leads[round];
            var isLeadStrumming = lead == Player.Chords;

            bool Plays(Player player) => !plan.Out.Contains(player) && (player == lead || plan.Enters[(int)player] <= round);

            // The tune, in the bars where it was hummed. What leads into it is at the end of the round before.
            var melody = Voices.Fit(sung.Notes, plan.SoundOf(lead));
            desk.Add(lead, round, melody, loud, isTune: true);
            var around = melody.Select(n => n with { At = Scale.Mod(n.At, tune.Steps) }).OrderBy(n => n.At).ToList();

            if (Plays(Player.Drums))
            {
                for (var bar = 0; bar < tune.Bars; bar++)
                {
                    var isFill = bar == tune.Bars - 1 && level >= 0 && tune.Bars > 2 || bar == tune.Bars - 1 && round == rounds - 1;
                    desk.AddSteps(round, bar, Drummer.Bar(style, level, bar, isFill, isFirst: bar == 0 && round > 0), loud);
                }

                if (tune.IsTapped)
                {
                    desk.Add(Player.Drums, round, [.. tune.Notes.Select(n => new Note(n.At, 1, (int)Drum.Conga, n.Loud * 0.8))], loud);
                }
            }

            if (Plays(Player.Bass) && lead != Player.Bass)
            {
                desk.Add(Player.Bass, round, BassOf(chords, style, tune), loud);
            }

            if (Plays(Player.Chords) && !isLeadStrumming)
            {
                desk.Add(Player.Chords, round, StrumsOf(chords, strummed, style, tune, plan.SoundOf(Player.Chords)), loud);
            }

            foreach (var part in song.Parts.Where(p => p.Player != lead && !plan.Out.Contains(p.Player)))
            {
                desk.Add(part.Player, round, Voices.Fit(part.Notes, plan.SoundOf(part.Player)), loud * 0.92);
            }

            foreach (var player in new[] { Player.Horn, Player.Reed })
            {
                if (player == lead || !Plays(player) || song.Parts.Any(p => p.Player == player))
                {
                    continue;
                }

                var sound = plan.SoundOf(player);
                // The one who does not have the tune sings along below it in some rounds, and answers it in others
                var line = stage switch
                {
                    0 => Voices.Held(chords, sound, 0.34),
                    1 => plan.Energy == 0 ? Voices.Held(chords, sound, 0.4) : Voices.Second(around, chords, sung, sound),
                    2 => Voices.Answers(around, chords, sung, sound),
                    _ => Voices.Second(around, chords, sung, sound),
                };
                desk.Add(player, round, line, loud * (player == Player.Reed ? 0.9 : 0.8));
            }
        }

        desk.End(chords[0].Root == tune.Tonic ? chords[0] : Harmony.For(tune with { Notes = [] }, null, style.IsRich)[0], leads[^1], sung, plan);
        var pads = Enumerable.Range(0, rounds * tune.Bars).SelectMany(bar => Pads.For(Harmony.At(chords, bar * tune.StepsPerBar, tune), tune, plan)).ToArray();
        return new Score(tune.Tempo, tune.Meter, rounds * tune.Bars, rounds, chords, leads, desk.Done(), pads);
    }

    /// <summary>Who has the tune in a round. In the third one somebody else gets it, unless a person chose the lead.</summary>
    private static Player LeadOf(Plan plan, IReadOnlyList<Part> parts, int round, int rounds)
    {
        var can = new[] { plan.Lead, Player.Reed, Player.Horn, Player.Chords }.Where(p => p != Player.Drums && !plan.Out.Contains(p)).ToList();

        if (can.Count == 0)
        {
            return plan.Lead == Player.Drums ? Player.Horn : plan.Lead;
        }

        if (round != 2 || rounds < 4 || plan.IsLeadFixed)
        {
            return can[0];
        }

        return can.FirstOrDefault(p => p != can[0] && p != Player.Chords && parts.All(x => x.Player != p), can[0]);
    }

    private static string[] Usual(Tune tune) => tune.IsMinor ? ["i", "VI", "III", "VII"] : ["I", "vi", "IV", "V"];

    private static List<Note> BassOf(IReadOnlyList<Chord> chords, Style style, Tune tune)
    {
        var notes = new List<Note>();
        var last = 38;

        for (var i = 0; i < chords.Count; i++)
        {
            notes.AddRange(Bassist.Under(chords[i], chords[(i + 1) % chords.Count], style, Scale.Of(tune.Tonic, tune.IsMinor), last));
            last = notes[^1].Pitch;
        }

        return notes;
    }

    private static List<Note> StrumsOf(IReadOnlyList<Chord> chords, IReadOnlyList<int[]> voices, Style style, Tune tune, Sound sound)
    {
        var notes = new List<Note>();

        for (var bar = 0; bar < tune.Bars; bar++)
        {
            foreach (var strum in style.Strums[bar % style.Strums.Length])
            {
                var at = bar * tune.StepsPerBar + strum.At;
                var isPushed = style.IsEarly && strum.At >= tune.StepsPerBar - 2;
                var index = chords.ToList().IndexOf(Harmony.At(chords, isPushed ? at + 2 : at, tune));
                var chord = chords[index];
                var until = isPushed ? at + strum.Long : Math.Min(at + strum.Long, chord.At + chord.Long);
                var pitches = strum.Which < 0 ? voices[index] : [voices[index][strum.Which]];
                notes.AddRange(pitches.Select(p => new Note(at, until - at, Scale.Into(p, sound.Lowest, sound.Highest), strum.Loud)));
            }
        }

        return notes;
    }
}
