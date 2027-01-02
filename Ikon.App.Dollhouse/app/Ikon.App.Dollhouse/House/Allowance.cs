/// <summary>What the AI has done for one person today. Photos and decorators cost money, so a day has an end. A long evening of playing doesn't come near it.</summary>
/// <param name="Day">The day in UTC, as <see cref="DateOnly.DayNumber"/>.</param>
/// <param name="Rooms">Rooms that decorators furnished or changed. A whole house is four.</param>
public sealed record Allowance(int Day, int Photos = 0, int Rooms = 0)
{
    public const int MostPhotos = 20;
    public const int MostRooms = 16;

    public Allowance On(int today) => Day == today ? this : new Allowance(today);

    public string? WhyNotPhoto() => Photos >= MostPhotos ? $"That's {MostPhotos} photos today. The camera is back tomorrow. Everything else still works." : null;

    public string? WhyNotRooms(int rooms) => Rooms + rooms <= MostRooms ? null
        : Rooms < MostRooms && rooms > 1 ? "The decorators can't do a whole house any more today, but they can still do a room. Open a room and ask there, or come back tomorrow."
        : "The decorators have gone home for today. They are back tomorrow, and you can still furnish by hand.";

    public Allowance WithPhoto() => this with { Photos = Photos + 1 };

    public Allowance WithRooms(int rooms) => this with { Rooms = Rooms + rooms };
}
