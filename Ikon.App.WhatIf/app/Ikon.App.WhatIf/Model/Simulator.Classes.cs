/// <summary>Classes at fixed times, each with so many places.</summary>
public sealed partial class Simulator
{
    /// <summary>People come within so many minutes before a class begins.</summary>
    private const double Early = 25;

    /// <summary>Opening the room and tidying it takes half an hour for each class.</summary>
    private const double Tidying = 30;

    /// <summary>When the classes of a day begin: spread evenly over the open hours, the last one ending at closing time.</summary>
    public static IReadOnlyList<double> ClassTimes(Business business)
    {
        var length = business[Dial.StayLength];
        var room = Math.Max(0, business.Closes - business.Opens - length);
        var count = Math.Min((int)business[Dial.Sessions], 1 + (int)(room / Math.Max(1, length)));
        return [.. Enumerable.Range(0, count).Select(i => business.Opens + (count == 1 ? 0 : room * i / (count - 1)))];
    }

    private void RunClasses(int day)
    {
        var busy = Busy(day);
        var places = (int)_business[Dial.Places];
        var length = _business[Dial.StayLength];
        var number = 0;

        foreach (var begins in ClassTimes(_business))
        {
            var count = Crowd.Fill(HourSeed(day, number++), _business[Dial.Visitors] * busy, 0, 60, _minutes, _whos);

            for (var i = 0; i < count; i++)
            {
                var arrives = begins - Early * (1 - _minutes[i] / 60);
                _came++;

                if (i >= places)
                {
                    Lose(Fate.NoPlace);
                }
                else
                {
                    _served++;
                    _bought++;
                    Sell(1);
                }

                if (day == _watch)
                {
                    _visits.Add(i >= places
                        ? new Visit(arrives, arrives, arrives, arrives, -1, -1, Fate.NoPlace, 0, _whos[i])
                        : new Visit(arrives, arrives, begins + length, begins + length, -1, i, Fate.Served, _price, _whos[i]));
                }
            }

            _paidMinutes += length + Tidying;
        }
    }
}
