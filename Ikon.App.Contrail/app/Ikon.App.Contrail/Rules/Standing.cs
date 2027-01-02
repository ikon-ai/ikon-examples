/// <summary>What the sky remembers about a person while it runs, also when they leave and come back: whom they hide, and what was refused of their trails.</summary>
public sealed class Standing
{
    private const double FirstPause = 60;
    private const double LongestPause = 900;
    private const double Hour = 3600;
    private const int LooksAnHour = 90;

    private readonly Queue<double> _looks = new();
    private int _refusals;
    private double _refusedAt = double.NegativeInfinity;

    /// <summary>The user ids of the pilots whose trail and name this person does not want to see.</summary>
    public HashSet<string> Hides { get; } = [];

    /// <summary>Nobody else sees what this person drew before this moment.</summary>
    public double HiddenUntil { get; private set; } = double.NegativeInfinity;

    /// <summary>Hides the trail from everybody else. Each refusal within an hour of the last one doubles the pause.</summary>
    public void Refuse(double now)
    {
        _refusals = now - _refusedAt < Hour ? _refusals + 1 : 1;
        _refusedAt = now;
        HiddenUntil = now + Math.Min(LongestPause, FirstPause * Math.Pow(2, _refusals - 1));
    }

    /// <summary>Uses one look at the trail, if there is one left this hour.</summary>
    public bool TakeLook(double now)
    {
        while (_looks.TryPeek(out var first) && first <= now - Hour)
        {
            _looks.Dequeue();
        }

        if (_looks.Count >= LooksAnHour)
        {
            return false;
        }

        _looks.Enqueue(now);
        return true;
    }

    public bool IsBlank(double now) => Hides.Count == 0 && now - _refusedAt > Hour && _looks.All(l => l <= now - Hour);
}
