/// <summary>How many pages a room holds, and how many stations one person may hold.</summary>
public static class Room
{
    /// <summary>MaxClients in ikon-config.development.toml. The next page lands in another instance of the room, with a boat of its own.</summary>
    public const int Pages = 24;

    /// <summary>Whether the next page to come gets a boat of its own. A big screen takes a place like any other page.</summary>
    public static bool IsFull(int people, int bigScreens) => people + bigScreens >= Pages;

    /// <summary>
    /// How many stations one person may hold. One person walks between the stations, two or three take two each, and with four or more it is one each.
    /// It is only looked at when somebody takes a station, so whoever already holds two keeps both until they let go or take another.
    /// </summary>
    public static int MostStations(int people) => people is 2 or 3 ? 2 : 1;
}
