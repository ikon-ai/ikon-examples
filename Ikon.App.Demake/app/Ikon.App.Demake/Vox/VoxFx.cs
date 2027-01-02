namespace Ikon.App.Demake;

/// <summary>
/// The stock sound effects: eight pure functions of (chip, frames-since-event)
/// that write VOX2 registers — no state, no scheduler, just the register math
/// a cart would write by hand. On the event store the frame, then call every
/// Update:
///
///     _fx = chip.Frame;                       // when the coin is grabbed
///     VoxFx.Coin(chip, chip.Frame - _fx);     // every Update, forever
///
/// Out-of-range t is silent and returns false, so an unconditional call costs
/// nothing. Effects use voices 0-1 and 4 by default (voiceA/voiceB params
/// move them) — hand them different voices if they fight your music.
/// </summary>
public static class VoxFx
{
    /// <summary>Two-tone pickup blip, the arcade coin.</summary>
    public static bool Coin(Chip chip, int t, int voice = 1)
    {
        if (t is < 0 or > 18)
        {
            return false;
        }

        chip.Vox(voice, VoxWave.Pulse, t < 6 ? 988 : 1319, 190, shape: 96, env: Adsr.Perc, retrig: t == 0 || t == 6);
        return true;
    }

    /// <summary>Descending zap with tightening pulse width.</summary>
    public static bool Laser(Chip chip, int t, int voice = 1)
    {
        if (t is < 0 or > 14)
        {
            return false;
        }

        chip.Vox(voice, VoxWave.Pulse, 1800 - t * 110, 200, shape: Math.Max(16, 120 - t * 8), env: Adsr.Perc, retrig: t == 0);
        return true;
    }

    /// <summary>Short electric bite — hit confirm, menu move.</summary>
    public static bool Zap(Chip chip, int t, int voice = 1)
    {
        if (t is < 0 or > 8)
        {
            return false;
        }

        chip.Vox(voice, VoxWave.Saw, 220 + (t % 2) * 170, 210, env: Adsr.Perc, retrig: t == 0);
        return true;
    }

    /// <summary>Noise bloom darkening as it fades, with a falling thump under it.</summary>
    public static bool Explode(Chip chip, int t, int voiceA = 0, int voiceB = 4)
    {
        if (t is < 0 or > 40)
        {
            return false;
        }

        chip.Vox(voiceB, VoxWave.Noise, Math.Max(1600, 5200 - t * 120), Math.Max(0, 235 - t * 6), env: Adsr.Perc, retrig: t == 0);

        if (t < 20)
        {
            chip.Vox(voiceA, VoxWave.Tri, Math.Max(35, 130 - t * 5), 200, env: Adsr.Perc, retrig: t == 0);
        }

        return true;
    }

    /// <summary>Rising chirp — the hop.</summary>
    public static bool Jump(Chip chip, int t, int voice = 1)
    {
        if (t is < 0 or > 12)
        {
            return false;
        }

        chip.Vox(voice, VoxWave.Pulse, 250 + t * 62, 170, shape: 128, env: Adsr.Perc, retrig: t == 0);
        return true;
    }

    /// <summary>Falling wobble — took damage.</summary>
    public static bool Hurt(Chip chip, int t, int voice = 1)
    {
        if (t is < 0 or > 16)
        {
            return false;
        }

        chip.Vox(voice, VoxWave.Saw, 300 - t * 14 + (t % 4 < 2 ? 40 : 0), 190, env: Adsr.Perc, retrig: t == 0);
        return true;
    }

    /// <summary>Ascending sparkle arpeggio — the reward.</summary>
    public static bool PowerUp(Chip chip, int t, int voice = 1)
    {
        if (t is < 0 or > 24)
        {
            return false;
        }

        int[] steps = [523, 659, 784, 1047];
        chip.Vox(voice, VoxWave.Pulse, steps[t / 6 % steps.Length], 185, shape: 64, env: Adsr.Perc, retrig: t % 6 == 0);
        return true;
    }

    /// <summary>Low landing thud — boxes, boulders, bodies.</summary>
    public static bool Thud(Chip chip, int t, int voiceA = 0, int voiceB = 4)
    {
        if (t is < 0 or > 10)
        {
            return false;
        }

        chip.Vox(voiceA, VoxWave.Tri, Math.Max(30, 90 - t * 7), 220, env: Adsr.Perc, retrig: t == 0);

        if (t < 4)
        {
            chip.Vox(voiceB, VoxWave.Noise, 2600, 120 - t * 25, env: Adsr.Perc, retrig: t == 0);
        }

        return true;
    }
}

/// <summary>The stock effects, by name — for <see cref="VoxFxSlot"/>.</summary>
public enum VoxFxKind
{
    None = 0,
    Coin,
    Laser,
    Zap,
    Explode,
    Jump,
    Hurt,
    PowerUp,
    Thud
}

/// <summary>
/// A one-effect slot that carries the fire-then-assert pattern so a cart
/// cannot get it wrong: <c>Fire</c> at the event, <c>Play</c> every Update —
/// unconditionally, forever. An idle slot costs nothing; firing again cuts
/// the running effect, like real games always did.
///
///     private VoxFxSlot _fx;
///     if (grabbed) { _fx.Fire(chip, VoxFxKind.Coin); }
///     _fx.Play(chip);   // every Update
/// </summary>
public struct VoxFxSlot
{
    private VoxFxKind _kind;
    private int _startFrame;

    public void Fire(Chip chip, VoxFxKind kind)
    {
        _kind = kind;
        _startFrame = chip.Frame;
    }

    /// <summary>Assert the running effect's registers; true while it sounds.</summary>
    public bool Play(Chip chip)
    {
        if (_kind == VoxFxKind.None)
        {
            return false;
        }

        var t = chip.Frame - _startFrame;

        var alive = _kind switch
        {
            VoxFxKind.Coin => VoxFx.Coin(chip, t),
            VoxFxKind.Laser => VoxFx.Laser(chip, t),
            VoxFxKind.Zap => VoxFx.Zap(chip, t),
            VoxFxKind.Explode => VoxFx.Explode(chip, t),
            VoxFxKind.Jump => VoxFx.Jump(chip, t),
            VoxFxKind.Hurt => VoxFx.Hurt(chip, t),
            VoxFxKind.PowerUp => VoxFx.PowerUp(chip, t),
            _ => VoxFx.Thud(chip, t)
        };

        if (!alive)
        {
            _kind = VoxFxKind.None;
        }

        return alive;
    }
}
