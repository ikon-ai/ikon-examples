namespace Ikon.App.FrontDesk.Test;

public class HotelTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    private readonly Hotel _hotel = new(() => Today);

    // The first coming night on which the activity has room for the party at the hour
    private DateOnly DayWith(string activity, int start, int people) =>
        Enumerable.Range(1, 200).Select(Today.AddDays).First(d => _hotel.FreeTimes(activity, d).Any(t => t.Start == start && t.Places >= people) && _hotel.FreeRooms(d, d.AddDays(1), 2).Any(f => f.Type.Id == "standard"));

    [Fact]
    public void NoRoomIsGivenTwiceForTheSameNight()
    {
        var arrives = Today.AddDays(9);
        var leaves = arrives.AddDays(3);
        var free = _hotel.FreeRooms(arrives, leaves, 2).Sum(f => f.Free);
        var given = new List<string>();

        while (_hotel.FreeRooms(arrives, leaves, 2) is { Count: > 0 } left)
        {
            given.Add(_hotel.Book("Emma", left[0].Type.Id, arrives, leaves, 2).Room);
        }

        Assert.Equal(free, given.Count);
        Assert.Equal(given.Count, given.Distinct().Count());
        Assert.DoesNotContain(given, room => Enumerable.Range(0, 3).Any(n => Hotel.TakenByOthers(room, arrives.AddDays(n))));
    }

    [Fact]
    public void ARoomIsFreeAgainOnTheDayItsGuestLeaves()
    {
        var day = DayWith("husky", 10, 1);
        var first = _hotel.Book("Emma", "standard", day, day.AddDays(1), 2);
        var before = _hotel.FreeRooms(day.AddDays(1), day.AddDays(2), 2).Sum(f => f.Free);
        _hotel.Cancel(first.Code);

        Assert.Equal(before, _hotel.FreeRooms(day.AddDays(1), day.AddDays(2), 2).Sum(f => f.Free));
    }

    [Theory]
    [InlineData(0, 0, 2)]
    [InlineData(-1, 2, 2)]
    [InlineData(360, 370, 2)]
    [InlineData(1, 2, 0)]
    public void AStayThatCannotBeIsRefused(int arrives, int leaves, int people) =>
        Assert.Throws<HotelException>(() => _hotel.FreeRooms(Today.AddDays(arrives), Today.AddDays(leaves), people));

    [Fact]
    public void ARoomTooSmallForThePartyIsNeitherOfferedNorBooked()
    {
        Assert.DoesNotContain(_hotel.FreeRooms(Today.AddDays(9), Today.AddDays(10), 3), f => f.Type.Sleeps < 3);
        Assert.Throws<HotelException>(() => _hotel.Book("Emma", "standard", Today.AddDays(9), Today.AddDays(10), 3));
    }

    [Fact]
    public void TheCallersOwnRoomIsFreeForTheBookingThatReplacesIt()
    {
        var day = DayWith("husky", 10, 1);
        var last = _hotel.Book("Emma", "standard", day, day.AddDays(1), 2);

        while (_hotel.FreeRooms(day, day.AddDays(1), 2).Any(f => f.Type.Id == "standard"))
        {
            last = _hotel.Book("Emma", "standard", day, day.AddDays(1), 2);
        }

        var before = _hotel.Bookings.Count;
        Assert.Contains(_hotel.FreeRooms(day, day.AddDays(1), 1, [last]), f => f.Type.Id == "standard");
        var booking = _hotel.Book("Emma", "standard", day, day.AddDays(1), 1, [last]);

        Assert.Equal(last.Room, booking.Room);
        Assert.Equal(before, _hotel.Bookings.Count);
        Assert.DoesNotContain(_hotel.Bookings, b => b.Code == last.Code);
    }

    [Fact]
    public void AGuestWhoHasArrivedCanStayLongerButNotArriveOnAnotherPastDay()
    {
        var today = DayWith("husky", 10, 1);
        var hotel = new Hotel(() => today);
        var arrives = today;
        hotel.Book("Emma", "standard", arrives, arrives.AddDays(1), 2);
        today = today.AddDays(1);

        Assert.Throws<HotelException>(() => hotel.ChangeStay(null, arrives.AddDays(-1), today.AddDays(1)));
        Assert.Equal(today, hotel.ChangeStay(null, arrives, today).Leaves);
    }

    [Fact]
    public void MovingAStayKeepsItsActivitiesOrIsRefused()
    {
        var day = DayWith("husky", 10, 2);
        var booking = _hotel.Book("Emma", "standard", day, day.AddDays(1), 2);
        _hotel.AddExtra(null, "husky", day, 10, 2);

        Assert.Throws<HotelException>(() => _hotel.ChangeStay(null, day.AddDays(7), day.AddDays(8)));
        Assert.Equal(day, _hotel.Find(booking.Code).Arrives);
        Assert.Equal(129 + 2 * 95, _hotel.Find(null).Total);
    }

    [Fact]
    public void TheSaunaIsForOnePartyAndCostsTheSameForAll()
    {
        var day = DayWith("sauna", 18, 2);
        _hotel.Book("Emma", "standard", day, day.AddDays(1), 2);
        var booking = _hotel.AddExtra(null, "sauna", day, 18, 2);

        Assert.Equal(129 + 45, booking.Total);
        Assert.DoesNotContain(_hotel.FreeTimes("sauna", day), t => t.Start == 18);
    }

    [Fact]
    public void OnePersonCannotBeInTwoPlacesAtOnce()
    {
        // The husky ride from 14 takes two hours
        var day = Enumerable.Range(1, 300).Select(Today.AddDays).First(d =>
            _hotel.FreeTimes("husky", d).Any(t => t.Start == 14) && _hotel.FreeTimes("massage", d).Any(t => t.Start == 15) && _hotel.FreeRooms(d, d.AddDays(1), 1).Any(f => f.Type.Id == "standard"));
        _hotel.Book("Emma", "standard", day, day.AddDays(1), 1);
        _hotel.AddExtra(null, "husky", day, 14, 1);

        Assert.Throws<HotelException>(() => _hotel.AddExtra(null, "massage", day, 15, 1));
    }

    [Fact]
    public void ACallerWithTwoBookingsHasToSayWhich()
    {
        Assert.Throws<HotelException>(() => _hotel.Find(null));
        var free = Enumerable.Range(1, 60).Select(Today.AddDays).Where(d => _hotel.FreeRooms(d, d.AddDays(1), 2).Any(f => f.Type.Id == "standard")).Take(2).ToList();
        var first = _hotel.Book("Emma", "standard", free[0], free[0].AddDays(1), 2);
        _hotel.Book("Emma", "standard", free[1], free[1].AddDays(1), 2);

        Assert.Throws<HotelException>(() => _hotel.Cancel(null));
        Assert.Equal(first, _hotel.Cancel(first.Code.ToLowerInvariant()));
        Assert.Single(_hotel.Bookings);
    }

    [Theory]
    [InlineData("2027-01-04", 2027, 1, 4)]
    [InlineData("4.1.", 2027, 1, 4)]
    [InlineData("12-24", 2026, 12, 24)]
    public void ADateWithoutAYearIsTheNextOne(string text, int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), _hotel.Day(text));
}
