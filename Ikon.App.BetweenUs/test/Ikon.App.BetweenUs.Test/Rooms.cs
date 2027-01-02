/// <summary>Conversations for the tests to start from.</summary>
internal static class Rooms
{
    public const string Sam = "sam";
    public const string Kim = "kim";

    /// <summary>Sam's phone on the table, English near and Spanish far.</summary>
    public static Room OnePhone { get; } = Rules.Arrive(Room.Empty, Sam);

    /// <summary>Sam's phone has the near half and Kim's the far one.</summary>
    public static Room TwoPhones { get; } = Rules.Answer(Rules.Ask(OnePhone, Kim), Sam, Kim, isLetIn: true);

    /// <summary>Says a line and delivers it.</summary>
    public static Room Delivered(this Room room, Side side, string text, string translation)
    {
        var (said, line) = Rules.Say(room, room.Talk, room.Holders[side], side, text, isSure: true);
        return Rules.Deliver(said, said.Talk, line!.Number, translation).Room;
    }
}
