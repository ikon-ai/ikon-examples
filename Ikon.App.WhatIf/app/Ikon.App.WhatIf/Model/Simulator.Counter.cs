/// <summary>One line in front of a counter, with as many people behind it as work that day.</summary>
public sealed partial class Simulator
{
    private readonly List<double> _line = [];
    private readonly List<double> _seats = [];
    private double[] _free = [];

    private void RunCounter(int day)
    {
        var (opens, closes) = (_business.Opens, _business.Closes);
        var servers = Math.Min(StaffOn(day), (int)_business[Dial.Stations]);
        var usual = _business[Dial.ServeMinutes];
        var patience = _business[Dial.Patience];
        var items = _business[Dial.Items];
        var seats = (int)_business[Dial.Places];
        var sits = seats > 0 ? _business[Dial.SitShare] / 100 : 0;
        var stay = _business[Dial.StayLength];
        var stock = (int)_business[Dial.Stock];
        var left = stock > 0 ? stock : int.MaxValue;
        var emptyFrom = double.PositiveInfinity;
        var busy = Busy(day);
        var isWatched = day == _watch;

        if (_free.Length != servers)
        {
            _free = new double[servers];
        }

        Array.Fill(_free, opens);
        _line.Clear();
        _seats.Clear();

        for (var hour = opens / 60; hour * 60 < closes; hour++)
        {
            var count = Crowd.Fill(HourSeed(day, hour), _perHour[hour] * busy, Math.Max(opens, hour * 60), Math.Min(closes, hour * 60 + 60), _minutes, _whos);

            for (var i = 0; i < count; i++)
            {
                var (now, who) = (_minutes[i], _whos[i]);
                _came++;
                MoveUp(now);
                var patient = _isPatienceEqual ? patience : patience * (0.5 + Chance.Unit(who, Draw.Patience));
                var wantsSeat = sits > 0 && Chance.Unit(who, Draw.Sits) < sits;
                var seat = -1;

                if (wantsSeat && (seat = FreeSeat(now, seats)) < 0)
                {
                    Leave(Fate.NoPlace, now);
                    continue;
                }

                if (now >= emptyFrom)
                {
                    Leave(Fate.SoldOut, now);
                    continue;
                }

                // People count the heads before them and judge by that
                if (_line.Count > 0 && _line.Count * usual / servers > patient)
                {
                    Leave(Fate.WalkedOn, now);
                    continue;
                }

                var server = 0;

                for (var s = 1; s < servers; s++)
                {
                    if (_free[s] < _free[server])
                    {
                        server = s;
                    }
                }

                var starts = Math.Max(now, _free[server]);

                if (starts > now)
                {
                    _line.Add(Math.Min(starts, now + patient));
                    _longest = Math.Max(_longest, _line.Count);
                }

                if (starts > now + patient)
                {
                    Leave(Fate.GaveUp, now + patient);
                    continue;
                }

                if (starts >= emptyFrom)
                {
                    Leave(Fate.SoldOut, Math.Max(now, emptyFrom));
                    continue;
                }

                var bought = Math.Min(ItemsOf(who, items), left);
                left -= stock > 0 ? bought : 0;
                emptyFrom = left == 0 ? starts : emptyFrom;
                var ends = starts + Service(who, usual);
                _free[server] = ends;
                var leaves = wantsSeat ? ends + stay * (0.5 + 0.5 * Chance.Exponential(who, Draw.Stay)) : ends;

                if (seat >= 0)
                {
                    _seats[seat] = leaves;
                }

                _served++;
                _waited += starts - now;
                _bought += bought;
                var paid = Sell(bought);

                if (isWatched)
                {
                    _visits.Add(new Visit(now, starts, ends, leaves, server, seat, Fate.Served, paid, who));
                }

                void Leave(Fate fate, double at)
                {
                    Lose(fate);

                    // A seat was only looked for, so it stays free
                    if (isWatched)
                    {
                        _visits.Add(new Visit(now, at, at, at, -1, -1, fate, 0, who));
                    }
                }
            }
        }

        // Food made in the morning is paid for whether it is sold or not
        _bought = stock > 0 ? stock : _bought;
        _paidMinutes = closes - opens;

        foreach (var free in _free)
        {
            _overtime += Math.Max(0, free - closes);
        }
    }

    /// <summary>Takes those out of the line who have been served or have left it by now.</summary>
    private void MoveUp(double now)
    {
        var kept = 0;

        for (var i = 0; i < _line.Count; i++)
        {
            if (_line[i] > now)
            {
                _line[kept++] = _line[i];
            }
        }

        _line.RemoveRange(kept, _line.Count - kept);
    }

    /// <summary>A seat that nobody has at a time, or -1.</summary>
    private int FreeSeat(double now, int seats)
    {
        for (var s = 0; s < _seats.Count; s++)
        {
            if (_seats[s] <= now)
            {
                return s;
            }
        }

        if (_seats.Count == seats)
        {
            return -1;
        }

        _seats.Add(0);
        return _seats.Count - 1;
    }
}
