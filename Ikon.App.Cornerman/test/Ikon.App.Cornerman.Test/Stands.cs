/// <summary>Coaches made of a few numbers, and whole bouts between them, for tests that count who wins.</summary>
public static class Stands
{
    /// <param name="Reaction">Seconds from the first sign of an attack until the fighter has heard the word.</param>
    /// <param name="Right">How often the word is the right one, 0 to 1.</param>
    /// <param name="Attentive">How often an attack is answered at all.</param>
    /// <param name="Opportunist">Sees when the other one is helpless.</param>
    /// <param name="Wrong">Shouts what is sure to fail.</param>
    public sealed record Coach(double Reaction, double Right, double Attentive, bool Opportunist = false, bool Wrong = false, double Babble = 0);

    public static readonly Coach Good = new(Reaction: 1.1, Right: 0.95, Attentive: 0.9, Opportunist: true);
    public static readonly Coach Beginner = new(Reaction: 1.35, Right: 0.6, Attentive: 0.6);
    public static readonly Coach Bad = new(Reaction: 1.1, Right: 0, Attentive: 0.9, Wrong: true);
    public static readonly Coach Babbler = new(Reaction: 1, Right: 0, Attentive: 0, Babble: 0.7);
    public static readonly Coach Silent = new(Reaction: 1, Right: 0, Attentive: 0);

    /// <returns>How often the blue corner wins, 0 to 1.</returns>
    public static double Wins(Coach coach, int bouts, double rival = 0.25, string blue = "hippo", string red = "frog", Career? career = null, Tactic? agreed = null)
    {
        return Enumerable.Range(0, bouts).Count(seed => Play(coach, rival, new Random(seed), blue, red, career, agreed).Winner == 0) / (double)bouts;
    }

    public static Bout Play(Coach coach, double rival, Random random, string blue = "hippo", string red = "frog", Career? career = null, Tactic? agreed = null, Action<Event>? see = null)
    {
        var bout = new Bout(new Wrestler(Cast.Of(blue), career ?? Career.New), new Wrestler(Cast.Of(red), Career.New), random);
        var other = new RivalCoach(rival, random);
        double seen = -1, opened = -1;
        var words = new List<(double At, Command Command)>();

        while (bout.Phase != Phase.Over)
        {
            if (bout.Phase == Phase.Corner)
            {
                if (agreed is { } tactic)
                {
                    bout.MindOf(0).Adopt(tactic, double.MaxValue);
                }

                bout.MindOf(1).Adopt(other.Advise(bout, 1), double.MaxValue);
                bout.Skip();
            }

            foreach (var e in bout.Step())
            {
                see?.Invoke(e);
            }

            var you = bout.Fighters[1];

            if (Moves.Threats.Contains(you.Move) && you.Since > seen)
            {
                seen = you.Since;

                if (random.NextDouble() < coach.Attentive)
                {
                    var answer = Moves.Answer(you.Move);
                    var command = coach.Wrong ? (answer == Command.Duck ? Command.Jump : Command.Duck) : random.NextDouble() < coach.Right ? answer : Any(random);
                    words.Add((bout.Time + coach.Reaction + (random.NextDouble() - 0.5) * 0.3, command));
                }
            }

            if (coach.Opportunist && you.Move == Move.Reel && you.Since > opened)
            {
                opened = you.Since;
                words.Add((bout.Time + coach.Reaction * 0.75, Command.Belly));
            }

            if (random.NextDouble() < coach.Babble * Bout.StepSeconds)
            {
                words.Add((bout.Time, Any(random)));
            }

            for (var i = 0; i < words.Count; i++)
            {
                var word = words[i];

                if (word.At > bout.Time)
                {
                    continue;
                }

                words.RemoveAt(i--);

                if (bout.Phase == Phase.Fight)
                {
                    bout.MindOf(0).Hear(bout, 0, word.Command, 0.3, []);
                }
            }

            if (other.Watch(bout, 1) is { } shout)
            {
                bout.MindOf(1).Hear(bout, 1, shout, 0, []);
            }
        }

        return bout;
    }

    private static Command Any(Random random) => (Command)random.Next((int)Command.Praise);
}
