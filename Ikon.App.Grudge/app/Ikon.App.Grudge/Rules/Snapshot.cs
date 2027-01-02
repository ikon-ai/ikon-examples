/// <summary>Writes the arena into a few hundred bytes for the browsers. frontend-node/src/lib/grudge/snapshot.ts reads it: change both together.</summary>
public static class Snapshot
{
    /// <param name="early">How many steps too early each seat's inputs arrive.</param>
    public static byte[] Write(Fight fight, Func<int, sbyte> early)
    {
        var bytes = new MemoryStream(1024);
        using var w = new BinaryWriter(bytes);
        w.Write((byte)fight.Mode);
        w.Write(fight.ModeAt);
        w.Write((byte)fight.Pillars);
        w.Write((byte)fight.Falls);
        w.Write((byte)fight.MostFalls);
        w.Write((ushort)Math.Ceiling(fight.Health));
        w.Write((ushort)fight.MaxHealth);
        Cm(w, fight.X);
        Cm(w, fight.Z);
        w.Write((short)Math.Round(Kit.Turn(0, fight.Facing) * 10000));

        w.Write((byte)fight.Fighters.Count);

        foreach (var f in fight.Fighters)
        {
            var b = f.Body;
            w.Write((byte)f.Seat);
            w.Write((byte)((int)b.Stance | (f.IsAway ? 16 : 0) | (f.Hands.Has(Buttons.Throw) ? 32 : 0) | (fight.Step < f.SafeUntil ? 64 : 0)));
            Cm(w, b.X);
            Cm(w, b.Y);
            Cm(w, b.Z);
            Cm(w, b.Vx);
            Cm(w, b.Vy);
            Cm(w, b.Vz);
            w.Write((sbyte)Math.Round(b.Dx * 100));
            w.Write((sbyte)Math.Round(b.Dz * 100));
            w.Write((byte)Math.Min(255, b.T));
            w.Write((byte)b.Cool);
            w.Write((byte)Math.Round(f.Charge * 100));
            w.Write((ushort)f.Damage);
            w.Write(early(f.Seat));
        }

        w.Write((byte)fight.Attacks.Count);

        foreach (var a in fight.Attacks)
        {
            w.Write((short)a.Id);
            w.Write((byte)a.Kind);
            w.Write((byte)a.Side);
            w.Write(a.Start);
            w.Write((byte)a.Warn);
            w.Write((byte)(a.IsLocked ? 1 : 0));
            w.Write((sbyte)a.Target);
            Cm(w, a.X);
            Cm(w, a.Z);
            Cm(w, a.X2);
            Cm(w, a.Z2);
            Cm(w, a.FromX);
            Cm(w, a.FromZ);
            w.Write((short)Math.Round(Kit.Turn(0, a.Angle) * 10000));
        }

        w.Write((byte)fight.InTheAir.Count);

        foreach (var t in fight.InTheAir)
        {
            w.Write((short)t.Id);
            w.Write((byte)t.Seat);
            w.Write((sbyte)t.Pillar);
            w.Write(t.Start);
            w.Write((byte)Math.Min(255, t.Land - t.Start));
            Cm(w, t.X);
            Cm(w, t.Y);
            Cm(w, t.Z);
        }

        // A crowd makes dozens in a second, and splats matter least
        var happenings = fight.Happenings.Where(h => h.Kind != HappeningKind.Splat || fight.Step - h.Step < 24).ToList();
        w.Write((byte)happenings.Count);

        foreach (var h in happenings)
        {
            w.Write((short)h.Id);
            w.Write((byte)h.Kind);
            w.Write((sbyte)h.Seat);
            w.Write((sbyte)h.Other);
            w.Write((byte)Math.Min(255, h.Power));
            w.Write((byte)Math.Min(255, fight.Step - h.Step));
        }

        return bytes.ToArray();
    }

    private static void Cm(BinaryWriter w, double metres) => w.Write((short)Math.Clamp(Math.Round(metres * 100), short.MinValue, short.MaxValue));
}
