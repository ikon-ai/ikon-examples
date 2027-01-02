/// <summary>Where a table is between games. While a game is on or over, the game says so itself.</summary>
public enum Stage
{
    /// <summary>No room yet: the page shows the sample room in the dark.</summary>
    Lobby,

    /// <summary>A model is looking at somebody's photos.</summary>
    Looking,

    /// <summary>The things of a room are known, and the lights are still on.</summary>
    Found,

    /// <summary>A game is on, or over.</summary>
    Game,
}

/// <summary>One table: the people who play together, their room and their game. A room has one, and somebody who plays alone has one.</summary>
public sealed class Table
{
    /// <summary>Held for every read and change of the table and its game.</summary>
    public Lock Gate { get; } = new();

    /// <summary>Held while the pages are shown the table, so that they get its states in the order in which they came about. Never taken inside <see cref="Gate"/>.</summary>
    public Lock Showing { get; } = new();

    /// <summary>Goes up whenever the room or the game is another one. What an AI answers for an earlier number is dropped.</summary>
    public int Number { get; set; }

    public Stage Stage { get; set; }

    /// <summary>The things come from somebody's photos, not from the sample room.</summary>
    public bool IsOwn { get; set; }

    public IReadOnlyList<Thing> Things { get; set; } = [];

    public Game? Game { get; set; }

    /// <summary>The user who put the lights out. Only they give up for everybody.</summary>
    public string? Starter { get; set; }

    /// <summary>The user whose photos are being looked at.</summary>
    public string? Looker { get; set; }

    public DateTimeOffset BeganAt { get; set; }

    /// <summary>The users who have been at the table while the game that is on was played. An escape is saved for each of them.</summary>
    public Crew Crew { get; } = new();

    /// <summary>What the voice said last.</summary>
    public (long Id, string Words)? Line { get; set; }

    /// <summary>What the last scan or code did, for the pages to flash.</summary>
    public (long Id, Outcome Outcome, int Thing)? Flash { get; set; }

    public long Moments { get; set; }

    public bool IsAnswering { get; set; }

    /// <summary>Since when no page is at the table. After a while it is cleared, so whoever comes next finds nothing of the last game.</summary>
    public DateTimeOffset? EmptySince { get; set; }

    /// <summary>Whether the escape that has just been won could not be saved for at least one of the people who played.</summary>
    public bool IsEscapeLost { get; set; }

    /// <summary>Back to the lobby, with nothing of the room or the game left.</summary>
    public void Clear()
    {
        Number++;
        Stage = Stage.Lobby;
        IsOwn = false;
        Things = [];
        Game = null;
        Starter = null;
        Looker = null;
        Crew.Clear();
        Line = null;
        Flash = null;
        IsAnswering = false;
        IsEscapeLost = false;
    }
}
