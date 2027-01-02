public enum Doing
{
    /// <summary>On the round.</summary>
    Round,
    Wait,

    /// <summary>Has seen or heard something and looks that way.</summary>
    Wonder,

    /// <summary>Goes to where it was.</summary>
    Check,
    LookRound,
    Chat,
    Talk,
    Chase,

    /// <summary>Goes to a room because of a phone call or a dark lamp.</summary>
    Errand,
    Escort,
}

/// <summary>One guard: where they are, what they are up to and what they think of the sneaker.</summary>
public sealed class Guard(int number, GuardCard card, Spot at)
{
    public int Number { get; } = number;
    public GuardCard Card { get; } = card;
    public Spot At { get; set; } = at;

    /// <summary>Radians: 0 looks south, and a quarter turn to the left is east.</summary>
    public float Heading { get; set; }
    public float Speed { get; set; }
    public Doing Doing { get; set; } = Doing.Round;

    /// <summary>Seconds left of what the guard is doing.</summary>
    public float Left { get; set; }

    /// <summary>0 hasn't noticed the sneaker, 1 has seen them.</summary>
    public float Notice { get; set; }

    /// <summary>0 trusts the sneaker, 100 shows them the door.</summary>
    public float Doubt { get; set; } = Judge.FirstDoubt(card);

    /// <summary>Seconds in which the guard leaves the sneaker alone, because of a good story.</summary>
    public float Pass { get; set; }
    public int NextStop { get; set; }
    public Queue<Spot> Way { get; } = new();
    public Spot? Interest { get; set; }

    /// <summary>What to do on arrival: the room whose lamps to turn on again, or null.</summary>
    public int? RoomToLight { get; set; }
    public float SinceChat { get; set; }
    public float SinceSeen { get; set; }

    /// <summary>What this guard was told on the phone.</summary>
    public List<string> Calls { get; } = [];
    public int TimesSentAway { get; set; }

    public bool IsBusy => Doing is Doing.Talk or Doing.Chase or Doing.Escort;
}
