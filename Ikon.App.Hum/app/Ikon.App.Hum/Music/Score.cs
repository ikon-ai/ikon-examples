/// <summary>One sound of the band.</summary>
/// <param name="Pitch">For the drummer the number of the <see cref="Drum"/>.</param>
/// <param name="Start">Ticks from the beginning of the score.</param>
/// <param name="IsPickup">Leads into the first bar, so it is also played before the band begins.</param>
public sealed record ScoreNote(Player Player, int Pitch, int Start, int Long, double Loud, bool IsPickup = false);

/// <summary>Everything the band plays, note by note. It goes round after <see cref="Bars"/> bars. One more bar holds the end.</summary>
/// <param name="Rounds">How many times the tune is played before it goes round.</param>
/// <param name="Leads">Who plays the tune in each round.</param>
public sealed record Score(double Tempo, int Meter, int Bars, int Rounds, IReadOnlyList<Chord> Chords, IReadOnlyList<Player> Leads, IReadOnlyList<ScoreNote> Notes, byte[] Pads)
{
    public const int TicksPerBeat = 96;
    public const int TicksPerStep = TicksPerBeat / Tune.StepsPerBeat;

    public int TicksPerBar => Meter * TicksPerBeat;

    /// <summary>Eight bytes for a note, little-endian: player, pitch, start (4 as unsigned), length (2), loudness and pickup.</summary>
    public byte[] ToBytes()
    {
        var bytes = new byte[Notes.Count * 8];

        for (var i = 0; i < Notes.Count; i++)
        {
            var note = Notes[i];
            var to = bytes.AsSpan(i * 8);
            to[0] = (byte)((int)note.Player | (note.IsPickup ? 0x80 : 0));
            to[1] = (byte)note.Pitch;
            BinaryPrimitives.WriteUInt16LittleEndian(to[2..], (ushort)Math.Min(ushort.MaxValue, note.Long));
            BinaryPrimitives.WriteUInt32LittleEndian(to[4..], (uint)note.Start | (uint)Math.Clamp((int)Math.Round(note.Loud * 127), 1, 127) << 24);
        }

        return bytes;
    }
}
