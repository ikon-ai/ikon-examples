/// <summary>A set the made-up body does, for anybody without a camera and for the first screen.</summary>
/// <param name="Id">Its name in an action from a page.</param>
/// <param name="IsTiring">The form falls apart toward the end. The other kind is clean throughout.</param>
public sealed record Sample(string Id, Movement Movement, bool IsTiring, string Label);

public static class Samples
{
    public static IReadOnlyList<Sample> All { get; } = [.. MoveRules.All.SelectMany(m => new[]
    {
        new Sample($"{m.Movement}-tiring".ToLowerInvariant(), m.Movement, true, "A tiring set"),
        new Sample($"{m.Movement}-clean".ToLowerInvariant(), m.Movement, false, "A clean set"),
    })];

    public static Sample? Find(string id) => All.FirstOrDefault(s => s.Id == id);

    /// <summary>The sample the first screen plays for a movement.</summary>
    public static Sample First(Movement movement) => All.First(s => s.Movement == movement && s.IsTiring);

    /// <summary>The frames of a sample. They are the same every time.</summary>
    public static List<Frame> Frames(Sample sample)
    {
        if (sample.Movement == Movement.Plank)
        {
            return Figure.Hold(sample.IsTiring ? 34 : 22, t => new RepPlan(HipsSag: sample.IsTiring ? Math.Clamp((t - 17) / 9, 0, 1) : 0));
        }

        return Figure.Set(sample.Movement, sample.IsTiring ? Tiring(sample.Movement) : Enumerable.Repeat(new RepPlan(), 5));
    }

    /// <summary>Six reps that start clean. Then the fault this movement is known for creeps in, the reps slow down, and the last try stops halfway.</summary>
    private static IEnumerable<RepPlan> Tiring(Movement movement)
    {
        RepPlan With(double fault, double depth, double seconds) => movement switch
        {
            Movement.Squat => new RepPlan(depth, seconds, KneesIn: fault),
            Movement.Lunge => new RepPlan(depth, seconds, ChestDown: fault),
            Movement.PushUp => new RepPlan(depth, seconds, HipsSag: fault),
            _ => new RepPlan(depth, seconds, BackArch: fault),
        };

        return [With(0, 1, 2.6), With(0, 1, 2.6), With(0, 1, 2.7), With(0.55, 1, 3.0), With(0.8, 0.95, 3.3), With(1, 0.9, 3.6), With(0.6, HalfWay(movement), 2.4)];
    }

    /// <summary>How deep the body goes in a try that is plainly a try and does not count.</summary>
    public static double HalfWay(Movement movement) => movement switch { Movement.Squat => 0.45, Movement.Lunge => 0.38, Movement.PushUp => 0.4, _ => 0.5 };
}
