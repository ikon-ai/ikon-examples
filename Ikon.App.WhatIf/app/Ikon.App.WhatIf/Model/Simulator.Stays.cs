/// <summary>Places for the night. Somebody who finds all of them taken goes elsewhere.</summary>
public sealed partial class Simulator
{
    private const int CheckInFrom = 14 * 60;
    private const int CheckInTo = 20 * 60;
    private const int CheckOut = 10 * 60;

    private sealed record Guest(int From, int Until, double Arrives, double Leaves, long Paid, ulong Who);

    private void RunStays()
    {
        var places = new Guest?[(int)_business[Dial.Places]];
        var nights = _business[Dial.StayLength];

        for (var day = 0; day < _days.Length; day++)
        {
            Begin();

            if (day == _watch)
            {
                for (var p = 0; p < places.Length; p++)
                {
                    if (places[p] is { } old && old.Until >= day)
                    {
                        var leaves = old.Until == day ? old.Leaves : 2 * 1440;
                        _visits.Add(new Visit(-1440, -1440, leaves, leaves, -1, p, Fate.Served, 0, old.Who));
                    }
                }
            }

            if (IsOpen(day))
            {
                var count = Crowd.Fill(HourSeed(day, 0), _business[Dial.Visitors] * Busy(day), 0, 60, _minutes, _whos);

                for (var i = 0; i < count; i++)
                {
                    var who = _whos[i];
                    var arrives = CheckInFrom + (CheckInTo - CheckInFrom) * _minutes[i] / 60;
                    var place = Array.FindIndex(places, g => g == null || g.Until <= day);
                    _came++;

                    if (place < 0)
                    {
                        Lose(Fate.NoPlace);

                        if (day == _watch)
                        {
                            _visits.Add(new Visit(arrives, arrives, arrives, arrives, -1, -1, Fate.NoPlace, 0, who));
                        }

                        continue;
                    }

                    // The last guests leave when the season ends
                    var stays = Math.Min(NightsOf(who, nights), _days.Length - day);
                    var guest = new Guest(day, day + stays, arrives, CheckOut - 120 * Chance.Unit(who, Draw.Service), Sell(stays), who);
                    places[place] = guest;
                    _served++;
                    _bought += stays;

                    if (day == _watch)
                    {
                        _visits.Add(new Visit(arrives, arrives, 2 * 1440, 2 * 1440, -1, place, Fate.Served, guest.Paid, who));
                    }
                }
            }

            // A campsite with guests in it is looked after, also on a day when nobody new is let in
            _longest = places.Count(g => g != null && g.Until > day);
            _paidMinutes = IsOpen(day) || _longest > 0 ? _business.Closes - _business.Opens : 0;
            End(day);
        }
    }

    /// <summary>At least one night. The nights after the first are geometric, so many stay briefly and a few long.</summary>
    private static int NightsOf(ulong who, double usual)
    {
        if (usual <= 1)
        {
            return 1;
        }

        var goOn = 1 - 1 / usual;
        return 1 + (int)(Math.Log(1 - Chance.Unit(who, Draw.Stay)) / Math.Log(goOn));
    }
}
