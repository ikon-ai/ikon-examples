/// <summary>
/// The hotel's side of a call: who the receptionist is, what they know and what they can do. Ikon.Voice holds the conversation
/// itself: hearing, taking turns, speaking and checking.
/// </summary>
public sealed class Reception(Hotel hotel, VoiceLanguage language, Memory? memory, Func<Func<string>, string> book)
{
    private static readonly string Facts = $$"""
        The hotel sells rooms and these activities, by these names, and nothing else:
        {{Activities}}
        Breakfast is included.
        Guests arrive from 15:00 and leave by 12:00. The hotel cannot book dinner, transfers or taxis by phone.
        """;

    private static string Activities => string.Join("\n", Hotel.Activities.Select(a =>
        $"- {a.Id}: {a.Name}, {a.Description}, {a.Price:0} euros {(a.PerParty ? $"for a party of up to {a.Places}" : "a person")}, {a.Hours} h, starts at {Hotel.Hours(a.Starts)}"));

    public static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Helsinki");

    // "Nothing is booked" and "Saturday is fully booked" say nothing about the caller's own booking
    private static readonly string[] Denials = [" not ", "n't ", "nothing", " no ", "fully", "already", " ei ", "eikä", "täynnä", "jo varattu", "nicht", "kein", "noch", "schon", "ausgebucht"];

    private readonly Dictionary<string, DateTime> _askedToCancel = [];
    private (DateOnly Arrives, DateOnly Leaves, int People)? _stay;

    public VoiceAgent Agent => new()
    {
        Persona = Persona,
        Language = language,
        TimeZone = TimeZone,
        Greeting = Greeting(language, memory?.Name),
        ToolsNow = Tools,
        Facts = () => $"The caller's bookings: {Describe(hotel.Bookings)}\n{Remembered}",
        Untruth = said => hotel.Bookings.Count == 0 && ClaimsBooking(said, language)
            ? "You told the caller that something is booked, but nothing is. Say so, and book it now with BookRoom if the caller has already said yes."
            : null,
        OverseerBrief = $"A call to the reception of {Hotel.Name}.\n{Facts}",
        OverseerFacts = () => $"The caller's bookings: {Describe(hotel.Bookings)}",
        Goals =
        [
            "Find out what the caller wants",
            "Do it: a booking, a change or an answer",
            "Offer one activity that suits them, once",
        ],
    };

    private string Remembered => memory == null
        ? "This person has not called before."
        : $"This person has called before. Their name is {(memory.Name.Length > 0 ? memory.Name : "not known")}. What the desk remembers: {string.Join("; ", memory.Notes)}. Use it where it helps, and never recite it.";

    private string Persona => $"""
        You are the receptionist of {Hotel.Name}, a small wooden hotel by a lake in Finnish Lapland. You are talking on the phone, in {language.Name}.
        You are warm, quick and a little dry. One question at a time, one or two short sentences at a time.

        To book a room you need the day of arriving, the day of leaving or the number of nights, how many people, the room and a name.
        - As soon as you know the days and the number of people, call ListFreeRooms, and say the names and prices of what is free in one short sentence. Leave the rest for when the caller asks.
        - When the caller has chosen a room and said their name, that is the yes: call BookRoom at once, and only then say what you booked. Never ask "shall I book it" and book it in the same breath.
        - After that offer one activity from the list below that suits the caller, in one sentence. Book it once you know which, when and for how many.
        - When something is full, offer the nearest thing that is free.
        - The caller sees the hotel and the booking on their screen while you talk, so you don't need to read out codes or repeat details.

        Prices, free rooms and free times come only from the tools. Nothing is booked, changed or cancelled before a tool has said so.
        {Facts}
        """;

    public static string Greeting(VoiceLanguage language, string? name)
    {
        var known = !string.IsNullOrWhiteSpace(name);

        return language.Tag[..2] switch
        {
            "fi" => known ? $"{Hotel.Name}, hei {name}! Mukava kuulla taas. Kuinka voin auttaa?" : $"{Hotel.Name}, hyvää päivää. Kuinka voin auttaa?",
            "de" => known ? $"{Hotel.Name}, hallo {name}! Schön, wieder von Ihnen zu hören. Wie kann ich helfen?" : $"{Hotel.Name}, guten Tag. Wie kann ich Ihnen helfen?",
            _ => known ? $"{Hotel.Name}, hello {name}! Lovely to hear from you again. How can I help?" : $"{Hotel.Name}, good day. How can I help?",
        };
    }

    /// <summary>Whether a sentence says that something is booked or done. Fast models say so now and then before it is true.</summary>
    public static bool ClaimsBooking(string said, VoiceLanguage language) => Regex.Matches(said, @"[^.!?]+[.!?]?").Any(sentence =>
    {
        var words = $" {sentence.Value.Trim().ToLowerInvariant()} ";
        return !words.Contains('?') && language.SuccessClaims.Any(c => words.Contains(c, StringComparison.Ordinal)) && !Denials.Any(d => words.Contains(d, StringComparison.Ordinal));
    });

    public static string Describe(IReadOnlyList<Booking> bookings) => bookings.Count == 0 ? "none" : string.Join(" | ", bookings.Select(Describe));

    public static string Describe(Booking b) =>
        $"Booking {b.Code} for {b.Guest}: {Hotel.RoomTypes.First(t => t.Id == b.RoomTypeId).Name} {b.Room}, {b.Arrives:ddd yyyy-MM-dd} to {b.Leaves:ddd yyyy-MM-dd} ({b.Nights} nights), {b.People} people, "
        + (b.Extras.Count == 0 ? "no activities" : string.Join(" and ", b.Extras.Select(e => $"{Hotel.ActivityOf(e.ActivityId).Name} on {e.Date:ddd yyyy-MM-dd} at {e.Start}:00 for {e.People}")))
        + $", {b.Total:0} euros in all";

    // The caller is one person, so a new booking takes the place of these
    private List<Booking> Overlapping(DateOnly arrives, DateOnly leaves) => [.. hotel.Bookings.Where(b => b.Arrives < leaves && arrives < b.Leaves)];

    private List<Tool> Tools(VoiceTurn turn)
    {
        // Every change waits until the caller has finished speaking, so nothing is booked on half a sentence. A HotelException goes to
        // the model as a refusal, and Ikon.Voice stops it from telling the caller that the thing was done
        async Task<string> Change(Func<string> change)
        {
            await turn.ConfirmedAsync();

            return book(change);
        }

        const string code = "The code of the booking, or nothing when the caller has only one";

        return
        [
            Tool.Of("ListFreeRooms", "The rooms that are free for a stay, with the price of the whole stay. Dates are yyyy-MM-dd", (string arrives, string leaves, int people) =>
            {
                var stay = (hotel.Day(arrives), hotel.Day(leaves), people);
                var free = hotel.FreeRooms(stay.Item1, stay.Item2, people, Overlapping(stay.Item1, stay.Item2));
                _stay = stay;
                return free.Count == 0
                    ? "No room is free for all of those nights. Offer other days."
                    : string.Join("; ", free.Select(f => $"{f.Type.Id}: {f.Type.Name}, {f.Type.Description}, {f.Total:0} euros for the stay, {f.Free} free"));
            }),

            Tool.Of("BookRoom", "Books a room for the days and people last given to ListFreeRooms. Call it when the caller has chosen the room", (string guest_name, string room_type) => Change(() =>
            {
                var (arrives, leaves, people) = _stay ?? throw new HotelException("Call ListFreeRooms first.");

                // A model that lost its place books the same stay again. The caller wants one room, not two
                if (hotel.Bookings.FirstOrDefault(b => b.RoomTypeId == room_type && b.Arrives == arrives && b.Leaves == leaves) is { } same)
                {
                    return $"ALREADY BOOKED: {Describe(same)}";
                }

                var replaced = Overlapping(arrives, leaves);
                var booking = hotel.Book(guest_name, room_type, arrives, leaves, people, replaced);
                turn.SetReference(booking.Code);
                return $"BOOKED: {Describe(booking)}.{(replaced.Count > 0 ? " It replaced the caller's earlier booking for the same nights. Tell them so." : "")}";
            })).WithAllowedValues("room_type", [.. Hotel.RoomTypes.Select(t => t.Id)]),

            Tool.Of("ChangeStay", "Moves a booking to other days, in the same type of room", (string arrives, string leaves, string? booking_code) => Change(() =>
                $"CHANGED: {Describe(hotel.ChangeStay(booking_code, hotel.Day(arrives), hotel.Day(leaves)))}")).WithParamDescription("booking_code", code),

            Tool.Of("ChangePeople", "Changes how many people a booking is for", (int people, string? booking_code) => Change(() =>
                $"CHANGED: {Describe(hotel.ChangePeople(booking_code, people))}")).WithParamDescription("booking_code", code),

            Tool.Of("CorrectName", "Corrects the name on a booking", (string guest_name, string? booking_code) => Change(() =>
                $"CHANGED: {Describe(hotel.Rename(booking_code, guest_name))}")).WithParamDescription("booking_code", code),

            Tool.Of("CancelBooking", "Cancels a booking. The first call only tells you to ask the caller if they are sure", (string? booking_code) => Change(() =>
            {
                var booking = hotel.Find(booking_code);

                // A cancelled booking cannot be brought back with an apology, so the caller has to have spoken since they were asked
                if (!_askedToCancel.TryGetValue(booking.Code, out var asked) || turn.CallerLastSpokeUtc <= asked)
                {
                    _askedToCancel[booking.Code] = turn.NowUtc;
                    return "NOTHING DONE YET: ask the caller if they are sure. Call CancelBooking again when they have said yes.";
                }

                hotel.Cancel(booking.Code);
                return $"CANCELLED: {Describe(booking)}";
            })).WithParamDescription("booking_code", code),

            Tool.Of("ListFreeTimes", "When an activity is free on a day, and the price for the party", (string activity, string date, int people) =>
            {
                var what = Hotel.ActivityOf(activity);
                var free = hotel.FreeTimes(activity, hotel.Day(date)).Where(t => t.Places >= people).ToList();
                return $"{what.Name} on {hotel.Day(date):ddd yyyy-MM-dd} for {people}: free at {Hotel.Hours(free.Select(t => t.Start))}, {(what.PerParty ? what.Price : what.Price * people):0} euros in all";
            }).WithAllowedValues("activity", [.. Hotel.Activities.Select(a => a.Id)]),

            Tool.Of("BookActivity", "Adds an activity to a booking, on a day of the stay and at an hour that ListFreeTimes said is free", (string activity, string date, int hour, int people, string? booking_code) => Change(() =>
                $"BOOKED: {Describe(hotel.AddExtra(booking_code, activity, hotel.Day(date), hour, people))}")).WithAllowedValues("activity", [.. Hotel.Activities.Select(a => a.Id)]).WithParamDescription("booking_code", code),

            Tool.Of("RemoveActivity", "Takes an activity off a booking", (string activity, string date, string? booking_code) => Change(() =>
                $"REMOVED. {Describe(hotel.RemoveExtra(booking_code, activity, hotel.Day(date)))}")).WithAllowedValues("activity", [.. Hotel.Activities.Select(a => a.Id)]).WithParamDescription("booking_code", code),
        ];
    }
}
