/// <summary>The coach in the other corner when no person sits there. It sees what a person sees, needs time to say it, and isn't always right.</summary>
/// <param name="skill">0 for somebody on their first day, 1 for a champion's coach.</param>
public sealed class RivalCoach(double skill, Random random)
{
    private double _seen = -1;
    private (Command Command, double At)? _next;
    private double _quietUntil;

    /// <summary>What the coach shouts now, or null.</summary>
    public Command? Watch(Bout bout, int who)
    {
        var now = bout.Time;
        var (mine, other) = (bout.Fighters[who], bout.Fighters[1 - who]);

        if (bout.Phase != Phase.Fight)
        {
            _next = null;
            return null;
        }

        if (_next is { } next)
        {
            if (now < next.At)
            {
                return null;
            }

            _next = null;
            _quietUntil = now + 1.5;
            return next.Command;
        }

        if (now < _quietUntil)
        {
            return null;
        }

        if (Moves.Threats.Contains(other.Move) && other.Since > _seen)
        {
            _seen = other.Since;

            if (random.NextDouble() < 0.15 + 0.6 * skill)
            {
                var isRight = random.NextDouble() < 0.6 + 0.35 * skill;
                var command = isRight ? Moves.Answer(other.Move) : Any(Command.Duck, Command.Jump, Command.Dodge);
                _next = (command, now + 1.0 - 0.25 * skill + random.NextDouble() * 0.5);
            }

            return null;
        }

        if (mine.Move != Move.Stand || random.NextDouble() > (0.1 + 0.25 * skill) * Bout.StepSeconds)
        {
            return null;
        }

        _next = (other.IsOpen(now) ? Command.Belly : mine.IsTired ? Command.Away : mine.Nerve < 45 ? Command.Praise : Any(Command.Belly, Command.Grab, Command.Behind, Command.Tickle, Command.Pie, Command.Roll), now + 0.3);
        return null;
    }

    /// <summary>What the two in that corner agree on between rounds.</summary>
    public Tactic Advise(Bout bout, int who)
    {
        // Watch for what has hurt most, or use an attack picked at random
        var hurt = bout.Tallies[1 - who].Habits.Where(h => Moves.Threats.Contains(h.Key)).OrderByDescending(h => h.Value).Select(h => (Move?)h.Key).FirstOrDefault();
        return hurt is { } move && random.NextDouble() < 0.35 + 0.5 * skill ? Tactics.Watching(move) : Tactics.Using(Moves.Attacks[random.Next(Moves.Attacks.Length)]);
    }

    private Command Any(params Command[] commands) => commands[random.Next(commands.Length)];
}
