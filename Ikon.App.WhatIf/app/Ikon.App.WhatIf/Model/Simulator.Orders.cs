/// <summary>Work that comes in at any hour and is done in the open hours, the oldest first.</summary>
public sealed partial class Simulator
{
    private void RunOrders()
    {
        const int Day = 1440;
        var usual = _business[Dial.ServeMinutes];
        var patience = _business[Dial.Patience] * Day;
        var items = _business[Dial.Items];
        var stations = (int)_business[Dial.Stations];
        var waiting = new Queue<(double Arrives, ulong Who)>();
        var free = new double[Math.Min(_staff + _weekendStaff, stations)];

        // From the watched morning on, an order that was there already keeps its place on the shelf
        var watchFrom = _watch * (double)Day;

        for (var day = 0; day < _days.Length; day++)
        {
            Begin();
            var midnight = day * (double)Day;
            var busy = Busy(day);
            var servers = Math.Min(StaffOn(day), stations);
            var (opens, closes) = (midnight + _business.Opens, midnight + _business.Closes);

            for (var hour = 0; hour < 24; hour++)
            {
                var count = Crowd.Fill(HourSeed(day, hour), _perHour[hour] * busy, hour * 60, hour * 60 + 60, _minutes, _whos);

                for (var i = 0; i < count; i++)
                {
                    waiting.Enqueue((midnight + _minutes[i], _whos[i]));
                    _came++;
                }
            }

            if (IsOpen(day))
            {
                for (var s = 0; s < servers; s++)
                {
                    free[s] = Math.Max(free[s], opens);
                }

                while (waiting.TryPeek(out var order))
                {
                    var server = 0;

                    for (var s = 1; s < servers; s++)
                    {
                        if (free[s] < free[server])
                        {
                            server = s;
                        }
                    }

                    var starts = Math.Max(order.Arrives, free[server]);

                    if (starts > order.Arrives + patience)
                    {
                        // They cancelled before anybody got to it, perhaps days ago
                        waiting.Dequeue();
                        Lose(Fate.GaveUp);
                        Watch(day, new Visit(order.Arrives, order.Arrives + patience, order.Arrives + patience, order.Arrives + patience, -1, -1, Fate.GaveUp, 0, order.Who));
                        continue;
                    }

                    if (starts >= closes)
                    {
                        break;
                    }

                    waiting.Dequeue();
                    var ends = starts + Service(order.Who, usual);
                    var bought = ItemsOf(order.Who, items);
                    free[server] = ends;
                    _overtime += Math.Max(0, ends - Math.Max(starts, closes));
                    _served++;
                    _waited += starts - order.Arrives;
                    _bought += bought;
                    Watch(day, new Visit(order.Arrives, starts, ends, ends, server, -1, Fate.Served, Sell(bought), order.Who));
                }

                _paidMinutes = _business.Closes - _business.Opens;
            }

            _longest = waiting.Count;

            if (day == _watch)
            {
                foreach (var (arrives, who) in waiting)
                {
                    var end = arrives + 1000 * Day;
                    Watch(day, new Visit(arrives, end, end, end, -1, -1, Fate.Unfinished, 0, who));
                }
            }

            End(day);
        }

        void Watch(int day, Visit visit)
        {
            if (day == _watch)
            {
                _visits.Add(visit with { Arrives = visit.Arrives - watchFrom, Starts = visit.Starts - watchFrom, Ends = visit.Ends - watchFrom, Leaves = visit.Leaves - watchFrom });
            }
        }
    }
}
