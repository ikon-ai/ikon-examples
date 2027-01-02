/// <summary>A kind of room. Floor is counted from the ground, and each floor of the hotel has one kind.</summary>
public sealed record RoomType(string Id, string Name, string Description, int Sleeps, int Count, int Floor, decimal Price);

/// <summary>Something a guest can do. A price is for one person, or for the whole party when PerParty.</summary>
public sealed record Activity(string Id, string Name, string Description, decimal Price, bool PerParty, int Places, IReadOnlyList<int> Starts, int Hours);

public sealed record Extra(string ActivityId, DateOnly Date, int Start, int People, decimal Price);

public sealed record Booking(string Code, string Guest, string RoomTypeId, string Room, DateOnly Arrives, DateOnly Leaves, int People, decimal RoomPrice, IReadOnlyList<Extra> Extras)
{
    [JsonIgnore]
    public int Nights => Leaves.DayNumber - Arrives.DayNumber;

    [JsonIgnore]
    public decimal Total => RoomPrice + Extras.Sum(e => e.Price);

    public bool Sleeps(DateOnly night) => night >= Arrives && night < Leaves;
}

public sealed record FreeRoom(RoomType Type, int Free, decimal Total);

/// <summary>Something the hotel cannot do. The message is written for the receptionist, who says it in the caller's language.</summary>
public sealed class HotelException(string message) : Exception(message);

/// <summary>
/// The hotel's rooms and activities, and one person's bookings. The hotel's other guests are made up from the date, so that they
/// are the same every time and need no storage.
/// </summary>
public sealed class Hotel(Func<DateOnly> today)
{
    public const string Name = "Hotel Kaarna";

    private const int FurthestDays = 365;

    // No 0 or O and no 1 or I, because the code is said aloud
    private const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static readonly IReadOnlyList<RoomType> RoomTypes =
    [
        new("standard", "Forest room", "a double room that looks into the forest", 2, 6, 1, 129),
        new("superior", "Lake room", "a large room with a balcony over the lake", 3, 4, 2, 169),
        new("suite", "Attic suite", "a suite under the roof with its own sauna", 4, 2, 3, 289),
    ];

    public static readonly IReadOnlyList<Activity> Activities =
    [
        new("sauna", "Lakeside sauna", "the sauna by the lake, for your party alone", 45, true, 8, [16, 17, 18, 19, 20, 21], 1),
        new("husky", "Husky ride", "a ride behind huskies on the fells", 95, false, 8, [10, 14], 2),
        new("aurora", "Northern lights trip", "an evening trip with a guide, and supper by the fire", 79, false, 12, [21], 3),
        new("massage", "Massage", "a classic massage in the hotel", 69, false, 2, [12, 13, 14, 15, 16], 1),
    ];

    public static readonly IReadOnlyList<(string Number, RoomType Type)> Rooms =
        [.. RoomTypes.SelectMany(t => Enumerable.Range(1, t.Count).Select(n => ($"{t.Floor}{n:00}", t)))];

    private readonly Lock _lock = new();
    private IReadOnlyList<Booking> _bookings = [];

    /// <summary>The bookings changed. Raised outside the lock, on the thread that changed them.</summary>
    public event Action<IReadOnlyList<Booking>>? Changed;

    /// <summary>The person's own bookings that are not over, the earliest first.</summary>
    public IReadOnlyList<Booking> Bookings
    {
        get
        {
            lock (_lock)
            {
                return [.. _bookings.Where(b => b.Leaves >= today()).OrderBy(b => b.Arrives)];
            }
        }
    }

    public DateOnly Today => today();

    public void Load(IReadOnlyList<Booking> bookings)
    {
        lock (_lock)
        {
            _bookings = bookings;
        }
    }

    public Booking Find(string? code)
    {
        var bookings = Bookings;

        if (string.IsNullOrWhiteSpace(code))
        {
            return bookings.Count switch
            {
                0 => throw new HotelException("The caller has no booking. Book a room first."),
                1 => bookings[0],
                _ => throw new HotelException($"The caller has {bookings.Count} bookings. Say which one, by its code: {string.Join(", ", bookings.Select(b => $"{b.Code} from {b.Arrives:yyyy-MM-dd}"))}."),
            };
        }

        return bookings.FirstOrDefault(b => string.Equals(b.Code, code.Trim(), StringComparison.OrdinalIgnoreCase)) ?? throw new HotelException($"The caller has no booking {code}.");
    }

    public static Activity ActivityOf(string id) =>
        Activities.FirstOrDefault(a => a.Id.Equals(id?.Trim(), StringComparison.OrdinalIgnoreCase) || a.Name.Equals(id?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new HotelException($"The hotel has no '{id}'. It has {string.Join(", ", Activities.Select(a => a.Id))}.");

    /// <summary>A date in any form a language model writes it. Without a year it is the next such day.</summary>
    public DateOnly Day(string text)
    {
        var day = (text ?? "").Trim();

        if (DateOnly.TryParseExact(day, ["yyyy-MM-dd", "yyyy-M-d", "d.M.yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        if (DateTime.TryParseExact(day.TrimEnd('.'), ["M-d", "d.M"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var bare))
        {
            var thisYear = new DateOnly(Today.Year, bare.Month, bare.Day);
            return thisYear >= Today ? thisYear : thisYear.AddYears(1);
        }

        throw new HotelException($"'{text}' is not a date. Write it as yyyy-MM-dd.");
    }

    /// <summary>Whether another guest sleeps in the room that night.</summary>
    public static bool TakenByOthers(string room, DateOnly night)
    {
        // Others stay from Monday at the earliest to Monday at the latest, so one week is enough to look at
        var weekday = ((int)night.DayOfWeek + 6) % 7;
        var chance = Chance(room, night.DayNumber - weekday);
        var arrives = chance % 5;
        var nights = 1 + chance / 5 % 4;
        return chance / 20 % 10 < 7 && weekday >= arrives && weekday < arrives + nights;
    }

    /// <summary>The types that have a room free for every night of the stay, with the price of the whole stay.</summary>
    /// <param name="replacing">Bookings that the new one would take the place of, so their rooms count as free.</param>
    public IReadOnlyList<FreeRoom> FreeRooms(DateOnly arrives, DateOnly leaves, int people, IReadOnlyList<Booking>? replacing = null)
    {
        CheckStay(arrives, leaves, people);
        return [.. RoomTypes.Where(t => t.Sleeps >= people).Select(t => new FreeRoom(t, FreeOf(t, arrives, leaves, replacing).Count, t.Price * (leaves.DayNumber - arrives.DayNumber))).Where(f => f.Free > 0)];
    }

    /// <param name="replacing">Bookings that are cancelled when this one succeeds.</param>
    public Booking Book(string guest, string roomTypeId, DateOnly arrives, DateOnly leaves, int people, IReadOnlyList<Booking>? replacing = null)
    {
        CheckStay(arrives, leaves, people);

        if (string.IsNullOrWhiteSpace(guest))
        {
            throw new HotelException("A booking needs the guest's name.");
        }

        var type = RoomTypes.FirstOrDefault(t => t.Id == roomTypeId) ?? throw new HotelException($"There is no room type '{roomTypeId}'. The types are {string.Join(", ", RoomTypes.Select(t => t.Id))}.");
        CheckPeople(type, people);

        return Change(bookings =>
        {
            var room = FreeOf(type, arrives, leaves, replacing).FirstOrDefault() ?? throw NoRoom(type);
            var code = new string([.. Enumerable.Range(0, 4).Select(_ => CodeLetters[Random.Shared.Next(CodeLetters.Length)])]);
            var booking = new Booking(code, guest.Trim(), type.Id, room, arrives, leaves, people, type.Price * (leaves.DayNumber - arrives.DayNumber), []);
            return ([.. bookings.Where(b => replacing?.Any(r => r.Code == b.Code) != true), booking], booking);
        });
    }

    public Booking Rename(string? code, string guest) =>
        string.IsNullOrWhiteSpace(guest) ? throw new HotelException("The name is empty.") : Amend(code, b => b with { Guest = guest.Trim() });

    public Booking ChangeStay(string? code, DateOnly arrives, DateOnly leaves) => Amend(code, booking =>
    {
        CheckStay(arrives, leaves, booking.People, arrived: booking.Arrives);

        if (booking.Extras.Where(e => e.Date < arrives || e.Date > leaves).ToList() is { Count: > 0 } outside)
        {
            throw new HotelException($"These would fall outside the new dates and have to be removed first: {string.Join(", ", outside.Select(e => $"{ActivityOf(e.ActivityId).Name} on {e.Date:yyyy-MM-dd}"))}.");
        }

        var type = RoomTypes.First(t => t.Id == booking.RoomTypeId);
        var free = FreeOf(type, arrives, leaves, [booking]);

        if (free.Count == 0)
        {
            throw NoRoom(type);
        }

        return booking with
        {
            Arrives = arrives,
            Leaves = leaves,
            Room = free.Contains(booking.Room) ? booking.Room : free[0],
            RoomPrice = type.Price * (leaves.DayNumber - arrives.DayNumber),
        };
    });

    public Booking ChangePeople(string? code, int people) => Amend(code, booking =>
    {
        CheckPeople(RoomTypes.First(t => t.Id == booking.RoomTypeId), people);
        return booking with { People = people };
    });

    public Booking Cancel(string? code) => Change(bookings =>
    {
        var booking = Find(code);
        return ([.. bookings.Where(b => b.Code != booking.Code)], booking);
    });

    /// <summary>The places left at each start of an activity that day. Starts with none left are not in it.</summary>
    public IReadOnlyList<(int Start, int Places)> FreeTimes(string activityId, DateOnly date)
    {
        var activity = ActivityOf(activityId);
        return [.. activity.Starts.Select(start => (start, PlacesLeft(activity, date, start))).Where(t => t.Item2 > 0)];
    }

    public Booking AddExtra(string? code, string activityId, DateOnly date, int start, int people)
    {
        var activity = ActivityOf(activityId);

        if (!activity.Starts.Contains(start))
        {
            throw new HotelException($"{activity.Name} starts at {Hours(activity.Starts)}, not at {start}:00.");
        }

        return Amend(code, booking =>
        {
            if (date < booking.Arrives || date > booking.Leaves)
            {
                throw new HotelException($"{date:yyyy-MM-dd} is outside the stay, which is from {booking.Arrives:yyyy-MM-dd} to {booking.Leaves:yyyy-MM-dd}.");
            }

            if (booking.Extras.FirstOrDefault(e => e.Date == date && start < e.Start + ActivityOf(e.ActivityId).Hours && e.Start < start + activity.Hours) is { } busy)
            {
                throw new HotelException($"The caller already has {ActivityOf(busy.ActivityId).Name} at {busy.Start}:00 that day.");
            }

            var left = PlacesLeft(activity, date, start);

            if (people < 1 || people > left)
            {
                throw new HotelException(left > 0
                    ? $"{activity.Name} at {start}:00 has {left} places, which is not enough for {people}. Free times that day: {Hours(FreeTimes(activityId, date).Where(t => t.Places >= people).Select(t => t.Start))}."
                    : $"{activity.Name} is full at {start}:00. Free times that day: {Hours(FreeTimes(activityId, date).Select(t => t.Start))}.");
            }

            return booking with { Extras = [.. booking.Extras, new Extra(activity.Id, date, start, people, activity.PerParty ? activity.Price : activity.Price * people)] };
        });
    }

    public Booking RemoveExtra(string? code, string activityId, DateOnly date) => Amend(code, booking =>
    {
        var activity = ActivityOf(activityId);
        var extra = booking.Extras.FirstOrDefault(e => e.ActivityId == activity.Id && e.Date == date) ?? throw new HotelException($"The booking has no {activity.Name} on {date:yyyy-MM-dd}.");
        return booking with { Extras = [.. booking.Extras.Where(e => e != extra)] };
    });

    public static string Hours(IEnumerable<int> starts) => string.Join(", ", starts.Select(s => $"{s}:00")) is { Length: > 0 } hours ? hours : "none";

    private int PlacesLeft(Activity activity, DateOnly date, int start)
    {
        var chance = Chance(activity.Id, date.DayNumber * 24 + start);
        var own = Bookings.SelectMany(b => b.Extras).Where(e => e.ActivityId == activity.Id && e.Date == date && e.Start == start).Sum(e => e.People);

        // A party has the whole of a PerParty activity, so it is either free or full
        return activity.PerParty
            ? own > 0 || chance % 3 == 0 ? 0 : activity.Places
            : Math.Max(0, activity.Places - chance % (activity.Places + 1) - own);
    }

    private List<string> FreeOf(RoomType type, DateOnly arrives, DateOnly leaves, IReadOnlyList<Booking>? except = null)
    {
        var nights = Enumerable.Range(0, leaves.DayNumber - arrives.DayNumber).Select(arrives.AddDays).ToList();
        var own = Bookings.Where(b => except?.Any(e => e.Code == b.Code) != true).ToList();
        return [.. Rooms.Where(r => r.Type == type && !nights.Any(n => TakenByOthers(r.Number, n) || own.Any(b => b.Room == r.Number && b.Sleeps(n)))).Select(r => r.Number)];
    }

    /// <param name="arrived">The day the guest came or will come. A stay that has begun can still be made longer or shorter.</param>
    private void CheckStay(DateOnly arrives, DateOnly leaves, int people, DateOnly? arrived = null)
    {
        if (leaves <= arrives)
        {
            throw new HotelException("The day of leaving has to be after the day of arriving.");
        }

        if (leaves < today())
        {
            throw new HotelException($"{leaves:yyyy-MM-dd} has passed. Today is {today():yyyy-MM-dd}.");
        }

        if (arrives < today() && arrives != arrived)
        {
            throw new HotelException($"{arrives:yyyy-MM-dd} has passed. Today is {today():yyyy-MM-dd}.");
        }

        if (leaves.DayNumber - today().DayNumber > FurthestDays)
        {
            throw new HotelException("The hotel takes bookings for one year ahead.");
        }

        if (people < 1)
        {
            throw new HotelException("Ask how many people are coming.");
        }
    }

    private static void CheckPeople(RoomType type, int people)
    {
        if (people < 1 || people > type.Sleeps)
        {
            throw new HotelException($"{type.Name} sleeps {type.Sleeps} at most.");
        }
    }

    private static HotelException NoRoom(RoomType type) => new($"No {type.Name} is free for all of those nights.");

    private Booking Amend(string? code, Func<Booking, Booking> change) => Change(bookings =>
    {
        var booking = Find(code);
        var changed = change(booking);
        return ([.. bookings.Select(b => b.Code == booking.Code ? changed : b)], changed);
    });

    private Booking Change(Func<IReadOnlyList<Booking>, (IReadOnlyList<Booking> Bookings, Booking Booking)> change)
    {
        Booking booking;
        IReadOnlyList<Booking> bookings;

        lock (_lock)
        {
            (_bookings, booking) = change(_bookings);
            bookings = _bookings;
        }

        Changed?.Invoke(bookings);
        return booking;
    }

    // The same number every time for the same thing on the same day, on every computer
    private static int Chance(string thing, int day)
    {
        var hash = 2166136261u;

        foreach (var c in $"{thing}/{day}")
        {
            hash = (hash ^ c) * 16777619;
        }

        hash ^= hash >> 15;
        hash *= 2246822519;
        return (int)((hash ^ (hash >> 13)) & 0x7fffffff);
    }
}
