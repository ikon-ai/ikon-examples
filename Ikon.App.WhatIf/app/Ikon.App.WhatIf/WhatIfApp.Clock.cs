using Ikon.App.WhatIf.Protocol;

/// <summary>Lets the days pass, and sends each page who comes. The pages draw them.</summary>
public partial class WhatIfApp
{
    /// <summary>How long a day of the business takes, in real seconds.</summary>
    private const double DaySeconds = 30;

    private static readonly TimeSpan Beat = TimeSpan.FromMilliseconds(250);

    /// <summary>The clock is told again this often, for a page that missed it.</summary>
    private const int BeatsPerClock = 8;

    private const int BytesPerVisit = 29;

    /// <summary>A room that could not be written is tried again this often.</summary>
    private const int BeatsPerSave = 40;

    private readonly Hands _hands = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _minute;
    private double _begins = 600;
    private double _ends = 1200;
    private TimeSpan _at;

    private double MinutesPerSecond => _isPaused.Value ? 0 : (_ends - _begins) / DaySeconds;

    private async Task RunClockAsync(CancellationToken stop)
    {
        for (var beat = 0; !stop.IsCancellationRequested; beat++)
        {
            await Task.Delay(Beat, stop);

            try
            {
                if (_isUnsaved && beat % BeatsPerSave == 0)
                {
                    await KeepAsync();
                }

                if (!app.Clients.ConnectedIds.Any())
                {
                    lock (_gate)
                    {
                        _at = _clock.Elapsed;
                    }

                    continue;
                }

                bool isOver;

                lock (_gate)
                {
                    GoOn();
                    isOver = _minute >= _ends && !_isPaused.Value;

                    if (isOver)
                    {
                        _day.Value = NextDay(_day.Value);
                        RestartDay();
                    }
                }

                if (isOver)
                {
                    await SendDaysAsync();
                }
                else if (beat % BeatsPerClock == 0)
                {
                    await SendClockAsync();
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Instance.Error($"The clock of room {Room} failed for one beat: {e}");
            }
        }
    }

    private void GoOn()
    {
        var now = _clock.Elapsed;
        _minute = Math.Min(_ends, _minute + (now - _at).TotalSeconds * MinutesPerSecond);
        _at = now;
    }

    private void RestartDay()
    {
        _minute = double.MinValue;
        _at = _clock.Elapsed;
    }

    /// <summary>The next day on which somebody is there. After the last one it begins again.</summary>
    private int NextDay(int day)
    {
        if (_season.Value is not { } season)
        {
            return day;
        }

        var count = season.NowResult.Days.Count;
        return Enumerable.Range(1, count).Select(i => (day + i) % count).FirstOrDefault(d => season.NowResult.Days[d].IsOpen || season.ThenResult?.Days.ElementAtOrDefault(d).IsOpen == true, day);
    }

    private async Task GoToDayAsync(int day)
    {
        lock (_gate)
        {
            if (_season.Value is not { } season)
            {
                return;
            }

            _day.Value = Math.Clamp(day, 0, season.NowResult.Days.Count - 1);
            RestartDay();
        }

        await SendDaysAsync();
    }

    private async Task PauseAsync(bool isPaused)
    {
        lock (_gate)
        {
            GoOn();
            _isPaused.Value = isPaused;
        }

        await SendClockAsync();
    }

    /// <summary>Sends who comes on the shown day, in both versions, and the time.</summary>
    private async Task SendDaysAsync(int? client = null)
    {
        PlaceDay[] days;

        lock (_gate)
        {
            if (_season.Value is not { } season)
            {
                return;
            }

            var date = season.Now.From.AddDays(_day.Value);
            days = [DayOf(season.Now, 0, date), DayOf(season.Then, 1, date)];
            var isNew = _minute == double.MinValue;
            var there = days.Where(d => d.IsThere).ToList();
            (_begins, _ends) = (there.Min(d => d.Begins), there.Max(d => d.Ends));

            foreach (var day in there)
            {
                (day.Begins, day.Ends) = ((float)_begins, (float)_ends);
            }

            _minute = isNew ? _begins : Math.Clamp(_minute, _begins, _ends);
        }

        foreach (var day in days)
        {
            await SendAsync(day, client);
        }

        await SendClockAsync(client);
    }

    private async Task SendClockAsync(int? client = null)
    {
        PlaceClock clock;

        lock (_gate)
        {
            GoOn();
            clock = new PlaceClock { Day = _day.Value, Minute = (float)_minute, Pace = (float)MinutesPerSecond };
        }

        await SendAsync(clock, client);
    }

    private async Task SendAsync(PlaceDay day, int? client) => await app.SendMessageAsync(day, client is { } one ? [one] : app.Clients.ConnectedIds.ToArray());

    private async Task SendAsync(PlaceClock clock, int? client) => await app.SendMessageAsync(clock, client is { } one ? [one] : app.Clients.ConnectedIds.ToArray());

    private PlaceDay DayOf(Business? business, int side, DateOnly date)
    {
        if (business == null)
        {
            return new PlaceDay { Side = side, Classes = [], Visits = [] };
        }

        // A version with another season may be closed on that day, or not have it at all
        var at = date.DayNumber - business.From.DayNumber;
        var isIn = at >= 0 && at < business.DaysLong;
        var result = Simulator.Run(business, business.Seed, isIn ? at : -1);
        var day = isIn ? result.Days[at] : default;
        var staff = day.IsOpen ? Simulator.StaffOn(business, date) : 0;
        var visits = result.Watched;
        var isStay = business.Mode == Mode.Stays;
        var last = isStay || visits.Count == 0 ? 0 : visits.Where(v => v.Fate != Fate.Unfinished).Select(v => business.Mode == Mode.Orders ? v.Arrives : v.Leaves).DefaultIfEmpty(0).Max();

        return new PlaceDay
        {
            Side = side,
            IsThere = true,
            Day = _day.Value,
            Opens = business.Opens,
            Closes = business.Closes,
            Begins = isStay ? 7 * 60 : business.Opens - 20,
            Ends = isStay ? 23 * 60 + 30 : (float)Math.Max(business.Closes + 15, Math.Min(last + 20, business.Closes + 90)),
            IsRainy = day.Weather.IsRainy,
            Warmth = (float)day.Weather.Warmth,
            Staff = staff,
            MostServers = Math.Max(1, (int)Math.Min(business[Dial.Staff] + business[Dial.WeekendStaff], business.Mode is Mode.Classes or Mode.Stays ? 99 : business[Dial.Stations])),
            Places = business.Dials.ContainsKey(Dial.Places) ? (int)business[Dial.Places] : 0,
            Classes = business.Mode == Mode.Classes ? [.. Simulator.ClassTimes(business).Select(t => (float)t)] : [],
            ClassMinutes = business.Mode == Mode.Classes ? (float)business[Dial.StayLength] : 0,
            Visits = Pack(visits),
        };
    }

    private static byte[] Pack(IReadOnlyList<Visit> visits)
    {
        var bytes = new byte[visits.Count * BytesPerVisit];

        for (var i = 0; i < visits.Count; i++)
        {
            var v = visits[i];
            var at = bytes.AsSpan(i * BytesPerVisit);
            BinaryPrimitives.WriteSingleLittleEndian(at, (float)v.Arrives);
            BinaryPrimitives.WriteSingleLittleEndian(at[4..], (float)v.Starts);
            BinaryPrimitives.WriteSingleLittleEndian(at[8..], (float)v.Ends);
            BinaryPrimitives.WriteSingleLittleEndian(at[12..], (float)v.Leaves);
            BinaryPrimitives.WriteInt16LittleEndian(at[16..], (short)v.Server);
            BinaryPrimitives.WriteInt16LittleEndian(at[18..], (short)v.Place);
            at[20] = (byte)v.Fate;
            BinaryPrimitives.WriteUInt32LittleEndian(at[21..], (uint)Math.Clamp(v.Paid, 0, uint.MaxValue));
            BinaryPrimitives.WriteUInt32LittleEndian(at[25..], (uint)(v.Who >> 32));
        }

        return bytes;
    }

    /// <summary>Passes on where people point.</summary>
    private void ListenToHands() => app.OnMessage<PlaceHand>(async (hand, client) =>
    {
        if (!_hands.IsHere(client) || !float.IsFinite(hand.X) || !float.IsFinite(hand.Z) || Math.Abs(hand.X) > 20 || Math.Abs(hand.Z) > 20 || hand.Side is < -1 or > 1)
        {
            return;
        }

        var others = Others(client);

        if (others.Length > 0)
        {
            await app.SendMessageAsync(new PlaceHand { Person = client, Color = _hands.ColourOf(client), Side = hand.Side, X = hand.X, Z = hand.Z }, others);
        }
    });

    private int[] Others(int client) => [.. app.Clients.ConnectedIds.Where(c => c != client)];

    private async Task HideHandAsync(int client)
    {
        if (Others(client) is { Length: > 0 } others)
        {
            await app.SendMessageAsync(new PlaceHand { Person = client, Side = -1 }, others);
        }
    }
}
