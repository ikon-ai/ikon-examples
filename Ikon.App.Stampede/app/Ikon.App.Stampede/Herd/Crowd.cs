/// <summary>
/// The animals that the computer plays, so that one person can try the game and an empty hall can be shown full. They play like a crowd: most
/// do the right thing a little late, some do nothing, and a few do the wrong thing.
/// </summary>
public static class Crowd
{
    /// <summary>What one computer animal does in this step of the round.</summary>
    public static void Play(Show show, Animal bot, int at)
    {
        switch (show.Game)
        {
            case Run run:
                Steer(show, run, bot, at);
                break;
            case Rope rope:
                // Each side pulls in waves, so the rope goes back and forth
                var (phase, steps) = rope.Surge[Teams.SideOf(bot.Team)];
                var wave = 1.6f * MathF.Sin(phase + at / steps);
                bot.Taps += show.Dice.Roll() < (3f + 3.5f * bot.Skill + wave) / Show.Rate ? 1 : 0;
                break;
            case Beat beat:
                Tap(show, beat, bot, at);
                break;
            case Muster:
                // Each finds its team after a while, and a few let go now and then
                var found = (4f + 30f * Chance(bot.Place, show.Round) * (1.3f - bot.Skill) + 1.5f * ((show.Round * 7 + bot.Team * 13) % 5)) * Show.Rate;
                bot.Hold = at >= found && Chance(bot.Place * 31 + at / Show.Rate, show.Round) > 0.18f * (1.5f - bot.Skill);
                break;
        }
    }

    private static void Steer(Show show, Run run, Animal bot, int at)
    {
        // People look up, see where the gap is, and then steer for a moment
        if ((at + bot.Place) % 10 != 0 || run.Next >= Run.Gates)
        {
            return;
        }

        var gate = run.Course[run.Next];
        var need = gate.Center - run.X;

        if (Math.Abs(need) <= gate.Half * 0.5f)
        {
            bot.Steer = 0;
        }
        else if (show.Dice.Roll() < 0.3f + 0.45f * bot.Skill)
        {
            bot.Steer = Math.Sign(need) * (int)show.Dice.Between(60, 100);
        }
        else
        {
            bot.Steer = show.Dice.Roll() < 0.5f ? 0 : -Math.Sign(need) * 60;
        }
    }

    private static void Tap(Show show, Beat beat, Animal bot, int at)
    {
        var next = (at + 2) / Beat.Period;

        if ((at + 2) % Beat.Period != 0 || next < Beat.From || next >= Beat.Until)
        {
            return;
        }

        // Without the drum more of them lose the beat, and those who keep it drift
        var isDark = next is >= Beat.DarkFrom and < Beat.DarkUntil;

        if (show.Dice.Roll() >= (0.55f + 0.4f * bot.Skill) * (isDark ? 0.85f : 1f))
        {
            return;
        }

        var off = show.Dice.Bell() * (35f + 80f * (1f - bot.Skill)) * (isDark ? 1.7f : 1f);
        Span<byte> tap = [(byte)next, unchecked((byte)(sbyte)Math.Clamp((int)(off / 2), -127, 127))];
        beat.Hear(show, bot, tap);
    }

    /// <returns>0 to 1, always the same for the same two numbers.</returns>
    private static float Chance(int a, int b)
    {
        var x = unchecked((uint)a * 2654435761u + (uint)b * 40503u + 0x9E3779B9u);
        x ^= x >> 15;
        x *= 2246822519u;
        x ^= x >> 13;
        return (x >> 8) / 16777216f;
    }
}
