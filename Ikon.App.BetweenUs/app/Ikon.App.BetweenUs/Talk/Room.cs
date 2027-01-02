/// <summary>The two halves of the conversation. On one phone, Near is the half by the phone's owner and Far the half across the table.</summary>
public enum Side
{
    Near,
    Far,
}

public enum LineState
{
    /// <summary>The recognizer was not sure of what it heard. Only the speaker sees the line, and decides.</summary>
    Unsure,

    /// <summary>On its way into the other language. Only the speaker sees the words.</summary>
    Translating,

    /// <summary>The other person can read it, in their language.</summary>
    Delivered,

    /// <summary>It never reached the other person. Only the speaker sees it, with the reason.</summary>
    Stopped,
}

/// <summary>Something one of the two said.</summary>
/// <param name="From">The language it was said in.</param>
/// <param name="To">The language it is put into, fixed when it was said.</param>
/// <param name="Translation">Set when the line is delivered.</param>
/// <param name="Why">For a stopped line, the key of the words that tell its speaker why.</param>
/// <param name="By">The user id of the phone it was said into, who pays for it and whose deletion takes it.</param>
/// <param name="OnlyFor">Set on a line from before a second phone was let in: the user id of the first phone, the only one that reads or hears it.</param>
public sealed record Line(int Number, Side Side, string By, string Original, string From, string To, LineState State, string? Translation = null, string? Why = null, string? OnlyFor = null);

/// <summary>The end of a conversation: each half says whether the transcript is kept.</summary>
/// <param name="Number">Counts the endings of the room, so that the timer of one ending never gives up another.</param>
/// <param name="Keeps">What each half has answered so far.</param>
/// <param name="IsFailed">Whether saving it failed, so that it can be tried again.</param>
/// <param name="IsKept">Whether it is saved.</param>
public sealed record Ending(int Number, ImmutableDictionary<Side, bool> Keeps, bool IsSaving = false, bool IsFailed = false, bool IsKept = false)
{
    public bool IsAgreed => Keeps.Count == 2 && Keeps.Values.All(k => k);
}

/// <summary>One conversation between two halves, on one phone or two.</summary>
/// <param name="Talk">Counts the conversations of the room. Work that began in an earlier one changes nothing in a later one.</param>
/// <param name="Holders">The user id of the phone each half is on. Both halves on one phone have the same holder.</param>
/// <param name="Asking">The user id of a second phone that asks to join, or null.</param>
/// <param name="Talking">The half whose microphone is open, or null.</param>
/// <param name="IsSample">Whether the sample conversation is shown, which is until somebody talks.</param>
/// <param name="Refused">How often each phone that asked to join was told no in this conversation.</param>
public sealed record Room(
    int Talk,
    ImmutableDictionary<Side, string> Holders,
    ImmutableDictionary<Side, string> Languages,
    ImmutableList<Line> Lines,
    int LastNumber = 0,
    string? Asking = null,
    Side? Talking = null,
    Ending? Ending = null,
    bool IsSample = true,
    int LastEnding = 0,
    ImmutableDictionary<string, int>? Refused = null)
{
    public static Room Empty { get; } = new(1, ImmutableDictionary<Side, string>.Empty, ImmutableDictionary<Side, string>.Empty.Add(Side.Near, "en").Add(Side.Far, "es"), []);

    public bool IsOnTwoPhones => Holders.Count == 2 && Holders[Side.Near] != Holders[Side.Far];

    public bool Holds(string userId, Side side) => Holders.GetValueOrDefault(side) == userId;

    public bool IsHere(string userId) => Holders.Values.Contains(userId);

    public Line? Find(int number) => Lines.FirstOrDefault(l => l.Number == number);
}

/// <summary>What a reader of one half sees of a line.</summary>
/// <param name="IsMine">Whether this half said it.</param>
/// <param name="Text">Their own words for the speaker, the translation for the other.</param>
public sealed record Shown(int Number, bool IsMine, string Text, string Language, LineState State, string? Why);

/// <summary>What may happen in a conversation. Each rule takes a room and gives the next one, and knows nothing of screens, voices or AI.</summary>
public static class Rules
{
    public const int LongestLine = 400;
    public const int MostLines = 200;

    // Each question puts a dialog over the conversation, so a phone that was told no twice can't ask again
    public const int MostRefusals = 2;

    // The most characters of earlier talk the translator is given, so that a long conversation costs no more for each line than a short one
    public const int MostContext = 600;

    public static Side Other(Side side) => side == Side.Near ? Side.Far : Side.Near;

    /// <summary>Whether a phone may read a line at all. A phone that was let in reads nothing from before it joined.</summary>
    public static bool Reads(string? userId, Line line) => line.OnlyFor == null || line.OnlyFor == userId;

    /// <summary>
    /// The phone that decides about a line which was not passed on, and is told why. That is the phone its half is on, and for a line from
    /// before the second phone was let in, the first phone.
    /// </summary>
    public static string? Speaker(Room room, Line line) => line.OnlyFor ?? room.Holders.GetValueOrDefault(line.Side);

    /// <summary>Whether a line is longer than a conversation holds, so that its end would be cut off.</summary>
    public static bool IsCut(string? text) => Clean(text, int.MaxValue).Length > LongestLine;

    /// <summary>One line of plain text, cut to a length.</summary>
    public static string Clean(string? text, int longest)
    {
        var words = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (words.Length <= longest)
        {
            return words;
        }

        // Never between the two halves of an emoji
        return words[..(char.IsHighSurrogate(words[longest - 1]) ? longest - 1 : longest)].TrimEnd();
    }

    /// <summary>The first phone to open a room gets both halves. Anybody after that holds nothing until they are let in.</summary>
    public static Room Arrive(Room room, string userId) =>
        room.Holders.Count == 0 ? room with { Holders = room.Holders.Add(Side.Near, userId).Add(Side.Far, userId) } : room;

    /// <returns>The key of the words that say why a second phone can't ask to join, or null when it can.</returns>
    public static string? WhyNotAsk(Room room, string userId) =>
        room.Holders.Count == 0 || room.IsHere(userId) ? "here"
        : room.IsOnTwoPhones ? "full"
        : room.Refused?.GetValueOrDefault(userId) >= MostRefusals ? "notLetIn"
        : room.Asking != null && room.Asking != userId ? "otherAsks"
        : null;

    public static Room Ask(Room room, string userId) => WhyNotAsk(room, userId) == null ? room with { Asking = userId } : room;

    /// <summary>
    /// The phone that holds both halves lets the asking phone in, which takes the far half. Everything said until then stays with the first
    /// phone: the question it answered promised the second phone only what is said from now on.
    /// </summary>
    /// <param name="asking">The phone the answer is about. An answer to somebody who has stopped asking does nothing.</param>
    public static Room Answer(Room room, string userId, string asking, bool isLetIn)
    {
        if (room.Asking != asking || room.IsOnTwoPhones || !room.Holds(userId, Side.Near))
        {
            return room;
        }

        return isLetIn
            ? room with
            {
                Asking = null,
                Holders = room.Holders.SetItem(Side.Far, asking),
                Lines = [.. room.Lines.Select(l => l with { OnlyFor = userId })],
                Talking = room.Talking == Side.Far ? null : room.Talking,
            }
            : room with { Asking = null, Refused = (room.Refused ?? ImmutableDictionary<string, int>.Empty).SetItem(asking, (room.Refused?.GetValueOrDefault(asking) ?? 0) + 1) };
    }

    /// <summary>
    /// A phone leaves. Its half goes to the phone that stays, which is the near half from then on. When no phone stays, the conversation is over
    /// and nothing of it is left for whoever opens the room next. An ending that both have not answered keeps nothing, because the phone
    /// that stays would answer for the one that left. The lines that only the leaving phone could read go with it, and so does what its
    /// half said that was never passed on: the phone that stays was never shown those words.
    /// </summary>
    public static Room Leave(Room room, string userId)
    {
        if (room.Asking == userId)
        {
            return room with { Asking = null };
        }

        if (!room.IsHere(userId))
        {
            return room;
        }

        if (!room.IsOnTwoPhones)
        {
            return Room.Empty with { Talk = room.Talk + 1, LastNumber = room.LastNumber };
        }

        var stays = room.Holders.Values.First(h => h != userId);
        var left = room.Ending is { IsAgreed: false } ? StartOver(room) : room with { Lines = room.Lines.RemoveAll(l => !Reads(stays, l) || (l.State != LineState.Delivered && Speaker(room, l) == userId)) };
        var turned = left.Holds(stays, Side.Near) ? left : Turn(left);
        return turned with { Holders = turned.Holders.SetItem(Side.Near, stays).SetItem(Side.Far, stays), Talking = null };
    }

    /// <summary>The same conversation with its halves the other way round.</summary>
    private static Room Turn(Room room) => room with
    {
        Holders = room.Holders.ToImmutableDictionary(h => Other(h.Key), h => h.Value),
        Languages = room.Languages.ToImmutableDictionary(l => Other(l.Key), l => l.Value),
        Lines = [.. room.Lines.Select(l => l with { Side = Other(l.Side) })],
        Talking = room.Talking is { } talking ? Other(talking) : null,
        Ending = room.Ending is { } ending ? ending with { Keeps = ending.Keeps.ToImmutableDictionary(k => Other(k.Key), k => k.Value) } : null,
    };

    /// <summary>A half changes its language. Lines that were said keep the languages they were said in and put into.</summary>
    public static Room Speak(Room room, string userId, Side side, string language) =>
        room.Holds(userId, side) && room.Ending == null ? room with { Languages = room.Languages.SetItem(side, global::Languages.Of(language).Code) } : room;

    /// <returns>The key of the words that say why this half can't talk now, or null when it can.</returns>
    public static string? WhyNotTalk(Room room, string userId, Side side) =>
        !room.Holds(userId, side) ? "notYours"
        : room.Ending != null ? "ended"
        : room.Talking == Other(side) ? "otherTalks"
        : room.Lines.Count >= MostLines ? "long"
        : null;

    /// <summary>A half opens its microphone. The sample conversation goes away.</summary>
    public static Room Begin(Room room, string userId, Side side) =>
        WhyNotTalk(room, userId, side) == null ? room with { Talking = side, IsSample = false } : room;

    /// <summary>A half's microphone has closed.</summary>
    public static Room Rest(Room room, Side side) => room.Talking == side ? room with { Talking = null } : room;

    /// <summary>Adds what a half said. A line the recognizer was unsure of waits for its speaker.</summary>
    /// <param name="talk">The conversation it was said in. What was said in an earlier one is not added.</param>
    public static (Room Room, Line? Said) Say(Room room, int talk, string userId, Side side, string text, bool isSure)
    {
        text = Clean(text, LongestLine);

        if (text.Length == 0 || room.Talk != talk || !room.Holds(userId, side) || room.Ending != null || room.Lines.Count >= MostLines)
        {
            return (room, null);
        }

        var line = new Line(room.LastNumber + 1, side, userId, text, room.Languages[side], room.Languages[Other(side)], isSure ? LineState.Translating : LineState.Unsure);
        return (room with { Lines = room.Lines.Add(line), LastNumber = line.Number, IsSample = false }, line);
    }

    /// <summary>The speaker says that an unsure line is what they said.</summary>
    public static (Room Room, Line? Confirmed) Confirm(Room room, string userId, int number)
    {
        if (room.Find(number) is not { State: LineState.Unsure } line || Speaker(room, line) != userId || room.Ending != null)
        {
            return (room, null);
        }

        var confirmed = line with { State = LineState.Translating };
        return (room with { Lines = room.Lines.Replace(line, confirmed) }, confirmed);
    }

    /// <summary>The speaker takes away a line that never reached the other half, to say it again.</summary>
    public static Room TakeBack(Room room, string userId, int number) =>
        room.Find(number) is { State: LineState.Unsure or LineState.Stopped } line && Speaker(room, line) == userId ? room with { Lines = room.Lines.Remove(line) } : room;

    /// <summary>A translation has arrived and passed its checks. One that arrives for a line that is gone, or for an earlier conversation, changes nothing.</summary>
    public static (Room Room, Line? Delivered) Deliver(Room room, int talk, int number, string translation)
    {
        if (room.Talk != talk || room.Find(number) is not { State: LineState.Translating } line || Clean(translation, LongestLine * 4) is not { Length: > 0 } text)
        {
            return (room, null);
        }

        var delivered = line with { State = LineState.Delivered, Translation = text };
        return (room with { Lines = room.Lines.Replace(line, delivered) }, delivered);
    }

    /// <summary>A line could not be passed on. Its speaker is told why and can say it again.</summary>
    public static Room Stop(Room room, int talk, int number, string why) =>
        room.Talk == talk && room.Find(number) is { State: LineState.Translating } line ? room with { Lines = room.Lines.Replace(line, line with { State = LineState.Stopped, Why = why }) } : room;

    /// <summary>The delivered lines that came before a given line, oldest first, for the translator.</summary>
    public static string Context(Room room, int before)
    {
        var lines = new List<string>();
        var length = 0;

        foreach (var line in room.Lines.Where(l => l.Number < before && l.State == LineState.Delivered).Reverse())
        {
            var text = $"{(line.Side == Side.Near ? "A" : "B")}: {line.Original}";

            if ((length += text.Length) > MostContext)
            {
                break;
            }

            lines.Insert(0, text);
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// What the reader of a half sees: everything that half said, and of the other half only what was delivered, in the reader's language.
    /// A phone that was let in sees nothing from before it joined, in either half. A line from before that, which was not passed on and whose
    /// half is on the second phone now, is shown to the first phone as its own, so that its speaker is still told what became of it.
    /// </summary>
    public static IReadOnlyList<Shown> ShownTo(Room room, Side reader)
    {
        var holder = room.Holders.GetValueOrDefault(reader);
        bool IsMine(Line line) => line.Side == reader || (line.State != LineState.Delivered && !Reads(room.Holders.GetValueOrDefault(line.Side), line));

        return
        [
            .. room.Lines
                .Where(l => Reads(holder, l) && (IsMine(l) || l.State == LineState.Delivered))
                .Select(l => IsMine(l) ? new Shown(l.Number, true, l.Original, l.From, l.State, l.Why) : new Shown(l.Number, false, l.Translation!, l.To, l.State, null)),
        ];
    }

    /// <summary>Whether the conversation can be ended now. Not while a line is on its way: its speaker would never learn what became of it.</summary>
    public static bool CanEnd(Room room) => room.Ending == null && room.Lines.Count > 0 && room.Lines.All(l => l.State != LineState.Translating);

    /// <summary>A phone ends the conversation. A conversation in which nothing was delivered has nothing to keep and starts over at once.</summary>
    public static Room End(Room room, string userId)
    {
        if (!room.IsHere(userId) || !CanEnd(room))
        {
            return room;
        }

        return room.Lines.Any(l => l.State == LineState.Delivered)
            ? room with { Ending = new Ending(room.LastEnding + 1, ImmutableDictionary<Side, bool>.Empty), LastEnding = room.LastEnding + 1, Talking = null }
            : StartOver(room);
    }

    /// <summary>A half answers whether the transcript is kept. One "no" from either half deletes the conversation at once.</summary>
    public static Room Vote(Room room, string userId, Side side, bool isKept)
    {
        if (room.Ending is not { IsSaving: false, IsKept: false } ending || !room.Holds(userId, side) || ending.IsAgreed)
        {
            return room;
        }

        return isKept ? room with { Ending = ending with { Keeps = ending.Keeps.SetItem(side, true) } } : StartOver(room);
    }

    /// <summary>Marks an agreed ending as being saved. False when there is nothing to save, or it is being saved or is saved already.</summary>
    public static (Room Room, bool IsMine) Save(Room room, int talk)
    {
        if (room.Talk != talk || room.Ending is not { IsAgreed: true, IsSaving: false, IsKept: false } ending)
        {
            return (room, false);
        }

        return (room with { Ending = ending with { IsSaving = true, IsFailed = false } }, true);
    }

    public static Room Saved(Room room, int talk, bool isKept) =>
        room.Talk == talk && room.Ending is { IsSaving: true } ending ? room with { Ending = ending with { IsSaving = false, IsKept = isKept, IsFailed = !isKept } } : room;

    /// <summary>The ending was not answered in time, so nothing is kept.</summary>
    /// <param name="ending">The number of the ending that timed out. A later ending of the same conversation has its own time.</param>
    public static Room GiveUp(Room room, int talk, int ending) =>
        room.Talk == talk && room.Ending is { IsSaving: false, IsKept: false } now && now.Number == ending ? StartOver(room) : room;

    /// <summary>The same phones and languages, and nothing of what was said.</summary>
    public static Room StartOver(Room room) => room with { Talk = room.Talk + 1, Lines = [], Talking = null, Ending = null, IsSample = true };

    /// <summary>
    /// A phone's owner deleted their data: the phone leaves, and what was said into it goes with it. What was said into a phone that left
    /// the conversation earlier goes too.
    /// </summary>
    public static Room Forget(Room room, string userId)
    {
        var lines = room.Lines.RemoveAll(l => l.By == userId);

        if (!room.IsHere(userId) && lines.Count == room.Lines.Count)
        {
            return Leave(room, userId);
        }

        // An ending under way is over too: what the two agreed to keep is not what is left
        return Leave(room with { Lines = lines, Ending = null }, userId);
    }
}
