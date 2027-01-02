/// <summary>One line of the log.</summary>
/// <param name="At">Seconds into the dive.</param>
/// <param name="Score">How good it was for the boat: above 0 good, below 0 bad.</param>
/// <param name="IsEnd">How the dive ended, which is neither its best moment nor its worst.</param>
public sealed record Moment(double At, string Text, double Score, double Depth, bool IsEnd = false);

/// <summary>The log of a dive as it is kept and shown by its link. It holds nothing about who was on board.</summary>
/// <param name="Stations">For each station, whether a person stood there at the end.</param>
/// <param name="Profile">The depth every five seconds.</param>
public sealed record DiveLog(string Mission, Ending Ending, double Seconds, double Deepest, IReadOnlyList<Moment> Moments, IReadOnlyList<bool> Stations, IReadOnlyList<double> Profile)
{
    public Moment? Best => Moments.Where(m => m is { Score: > 0, IsEnd: false }).MaxBy(m => m.Score);

    public Moment? Worst => Moments.Where(m => m is { Score: < 0, IsEnd: false }).MinBy(m => m.Score);
}

/// <summary>Writes the log while the dive runs. Every line is put together here from what happened, and no AI writes any of it.</summary>
public sealed class Logbook
{
    public const int MostMoments = 60;

    private readonly List<Moment> _moments = [];
    private readonly List<double> _profile = [];
    private readonly List<(int Where, double Size, double At)> _leaks = [];
    private readonly Dictionary<int, double> _fireAt = [];
    private double _deepest;
    private double _pastSafe;
    private bool _wasHeard;

    public IReadOnlyList<Moment> Moments => _moments;

    private void Add(Dive dive, string text, double score)
    {
        if (_moments.Count < MostMoments)
        {
            _moments.Add(new Moment(Math.Round(dive.Time), text, Math.Round(score, 1), Math.Round(dive.Depth)));
        }
    }

    private static string Metres(double value) => Math.Round(value).ToString(CultureInfo.InvariantCulture);

    public static string Clock(double seconds) => string.Create(CultureInfo.InvariantCulture, $"{(int)seconds / 60}:{(int)seconds % 60:00}");

    /// <summary>Called for every step of the dive.</summary>
    public void Watch(Dive dive, IReadOnlyList<Happening> happened)
    {
        if (dive.Time >= _profile.Count * 5 && _profile.Count < 240)
        {
            _profile.Add(Math.Round(dive.Depth));
        }

        _deepest = Math.Max(_deepest, dive.Depth);
        _pastSafe = Math.Max(_pastSafe, dive.Depth - dive.SafeDepth);

        foreach (var h in happened)
        {
            var space = Captain.NameOf((Space)Math.Clamp(h.Where, 0, 3));

            switch (h.What)
            {
                case What.LeakSprung:
                    _leaks.Add((h.Where, h.Value, dive.Time));
                    break;

                case What.LeakPatched:
                    // A compartment may have several leaks. Each is timed from when it sprang, and its size tells it from the others
                    var sprung = _leaks.FindIndex(l => l.Where == h.Where && Math.Abs(l.Size - h.Value) < 1e-9);
                    var took = sprung < 0 ? 0 : dive.Time - _leaks[sprung].At;

                    if (sprung >= 0)
                    {
                        _leaks.RemoveAt(sprung);
                    }

                    Add(dive, $"Leak in the {space} patched in {Metres(took)} s", 2 + Math.Max(0, 30 - took) / 6);
                    break;

                case What.FireStarted:
                    _fireAt[h.Where] = dive.Time;
                    break;

                case What.FireOut:
                    var burnt = dive.Time - _fireAt.GetValueOrDefault(h.Where, dive.Time);
                    Add(dive, $"Fire in the {space} out in {Metres(burnt)} s", 2 + Math.Max(0, 24 - burnt) / 5);
                    break;

                case What.Flooded:
                    Add(dive, $"The {space} flooded", -7);
                    break;

                case What.Scram:
                    Add(dive, "The reactor overheated and tripped", -5);
                    break;

                case What.NamedRight:
                    Add(dive, $"Sonar named the {Captain.NameOf((Kind)h.Where)} from {Metres(Math.Round(h.Value / 10) * 10)} m away", 3 + h.Value / 400);
                    break;

                case What.NamedWrong:
                    Add(dive, $"Sonar called something {Captain.OneOf((Kind)h.Where)}, and it was not", -2);
                    break;

                case What.Heard:
                    _wasHeard = true;
                    Add(dive, "The patrol boat heard the boat", -6);
                    break;

                case What.Shaken:
                    Add(dive, "The patrol boat lost the boat again", 6);
                    break;

                case What.Charge:
                    Add(dive, "A depth charge went off close by", -4 - h.Value * 3);
                    break;

                case What.RockHit:
                    Add(dive, "Ran into rocks", -7);
                    break;

                case What.BottomHit:
                    Add(dive, "Hit the sea bed", -7);
                    break;

                case What.LegDone when dive.Mission.Legs[h.Where].Kind == LegKind.Hold:
                    Add(dive, "Hovered beside the wreck", 6);
                    break;

                case What.LegDone when dive.Mission.Legs[h.Where].Kind == LegKind.Snorkel:
                    Add(dive, "Charged the battery on the surface", 5);
                    break;

                case What.Ended:
                    Close(dive);
                    break;
            }
        }
    }

    private void Close(Dive dive)
    {
        if (_pastSafe > 0)
        {
            _moments.Add(new Moment(Math.Round(dive.Time), $"Went {Metres(_pastSafe)} m deeper than was safe for the hull", -3 - _pastSafe / 8, Math.Round(_deepest)));
        }

        if (dive.Ending == Ending.Surfaced && !_wasHeard && dive.Mission.Things.Any(t => t.Kind == Kind.Patrol))
        {
            _moments.Add(new Moment(Math.Round(dive.Time), "Slipped past the patrol boat unheard", 8, 0));
        }

        var (text, score) = dive.Ending switch
        {
            Ending.Surfaced => ($"Surfaced after {Clock(dive.Time)}", 7.0),
            Ending.Crushed => ($"The hull gave way at {Metres(dive.Depth)} m", -12),
            Ending.OutOfTime => ("Called home: the time was up", -8),
            _ => ("The air ran out", -12),
        };
        _moments.Add(new Moment(Math.Round(dive.Time), text, score, Math.Round(dive.Depth), IsEnd: true));
    }

    public DiveLog Log(Dive dive, IReadOnlyList<bool> stations) => new(dive.Mission.Name, dive.Ending, Math.Round(dive.Time), Math.Round(_deepest), [.. _moments], [.. stations], [.. _profile]);
}
