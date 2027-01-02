using System.Collections.Immutable;

/// <summary>What each decorator is doing now, by room, for everyone watching. A room that nobody works on is not in it.</summary>
public sealed record DecoratorWork(ImmutableSortedDictionary<int, string> Notes);

public sealed record RoomBrief(
    [property: Description("What the room is, one or two words and at most 16 letters, such as Nursery")] string Name,
    [property: Description("Three or four sentences for the decorator")] string Brief,
    [property: Description("Wall colour, like #DFD8CC")] string Wall,
    [property: Description("Floor colour, like #C9A27A")] string Floor);

public sealed record HousePlan(
    [property: Description("Colour of the outside walls, like #B9705A")] string Outside,
    RoomBrief UpstairsLeft,
    RoomBrief UpstairsRight,
    RoomBrief DownstairsLeft,
    RoomBrief DownstairsRight);

public sealed record RoomAnswer(
    [property: Description("The number of the room to keep")] int Room,
    [property: Description("What the room is now, one or two words and at most 16 letters")] string Name,
    [property: Description("Wall colour, like #DFD8CC")] string Wall,
    [property: Description("Floor colour, like #C9A27A")] string Floor);

/// <summary>The decorators: language models that choose and place the furniture, one for each room, while code checks every room they try.</summary>
public partial class DollhouseApp
{
    private static readonly LLMModel Decorator = LLMModel.Gpt63Astra;

    private const int MostTries = 5;

    private readonly Reactive<DecoratorWork?> _work = new(null);
    private readonly Lock _showing = new();
    private CancellationTokenSource? _working;

    /// <param name="room">The room the words are about, or null for the whole house.</param>
    private void Ask(string words, int? room)
    {
        words = Briefing.Words(words);

        if (words.Length == 0 || _work.Value != null)
        {
            return;
        }

        _problem.Value = null;
        _chosen.Value = null;
        _work.Value = new DecoratorWork(ImmutableSortedDictionary<int, string>.Empty);
        _working = new CancellationTokenSource();
        var stop = _working.Token;
        var client = ReactiveScope.ClientId;
        var userId = UserId;

        _ = Task.Run(async () =>
        {
            try
            {
                var rooms = room == null ? House.RoomCount : 1;
                var epoch = await UseAsync(userId, a => a.WhyNotRooms(rooms), a => a.WithRooms(rooms));
                await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(10), "decorators");
                var failed = room is { } one ? await ChangeRoomAsync(one, words, userId, epoch, stop) : await BuildHouseAsync(words, userId, epoch, stop);

                if (failed.Count > 0)
                {
                    _problem.SetFor(client, $"The {string.Join(" and the ", failed)} didn't get finished. Open the room and ask again.");
                }
            }
            catch (UserException refused)
            {
                _problem.SetFor(client, refused.Message);
            }
            catch (Exception e)
            {
                if (!stop.IsCancellationRequested)
                {
                    Log.Instance.Error($"The decorators failed for user {Faults.Short(userId)}: {Faults.Kind(e)}");
                    _problem.SetFor(client, "The decorators couldn't finish. Try again.");
                }
            }
            finally
            {
                // Stopped or failed, the house goes back to the one that is saved
                Show(Saved);
                _work.Value = null;
            }
        });
    }

    private async Task<List<string>> ChangeRoomAsync(int index, string words, string userId, int epoch, CancellationToken ct)
    {
        var room = Saved.Rooms[index];
        var command = $"The room is the {room.Name}. Walls {room.Wall}, floor {room.Floor}. {Door(index)}\nIt has now:\n{Briefing.Describe(new Layout(room, index))}\n\nWhat the person wants: {words}";
        var done = await FurnishAsync(index, room, command, ct);
        await KeepWorkAsync(Saved.With(index, done), userId, epoch, ct);
        return [];
    }

    /// <summary>Keeps what the decorators made, unless they were stopped or their person deleted their data meanwhile.</summary>
    private async Task KeepWorkAsync(House house, string userId, int epoch, CancellationToken ct)
    {
        // Asking and keeping are one step: "Delete my data" waits for it, or comes first and is found here
        await _keeping.WaitAsync(ct);

        try
        {
            if (!await MaySaveAsync(userId, epoch))
            {
                throw new OperationCanceledException();
            }

            ct.ThrowIfCancellationRequested();
            Keep(house);
        }
        finally
        {
            _keeping.Release();
        }
    }

    private async Task<List<string>> BuildHouseAsync(string words, string userId, int epoch, CancellationToken ct)
    {
        var plan = await Emerge.Run<HousePlan>(Decorator, pass =>
        {
            pass.SystemPrompt = Briefing.Architect;
            pass.Command = $"Who lives here: {words}";
            pass.ReasoningEffort = ReasoningEffort.Low;
            pass.MaxWallTime = TimeSpan.FromMinutes(1);
        }, ct).AsTask();

        ct.ThrowIfCancellationRequested();
        RoomBrief[] briefs = [plan.UpstairsLeft, plan.UpstairsRight, plan.DownstairsLeft, plan.DownstairsRight];
        var house = new House(Color(plan.Outside, Saved.Outside), [.. briefs.Select((b, i) => new Room(Short(b.Name), Color(b.Wall, Saved.Rooms[i].Wall), Color(b.Floor, Saved.Rooms[i].Floor), []))], Saved.Evening);

        lock (_showing)
        {
            Show(house);
        }

        var rooms = await Task.WhenAll(briefs.Select(async (brief, i) =>
        {
            try
            {
                var command = $"The room is the {house.Rooms[i].Name}, in a house for: {words}\n{brief.Brief}\nWalls {house.Rooms[i].Wall}, floor {house.Rooms[i].Floor}. {Door(i)}\nIt is empty.";
                return await FurnishAsync(i, house.Rooms[i], command, ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                // The other three rooms are still worth keeping, and the person is told which one is missing
                Log.Instance.Warning($"The decorator of room {i} failed for user {Faults.Short(userId)}: {Faults.Kind(e)}");
                return null;
            }
        }));

        ct.ThrowIfCancellationRequested();

        if (rooms.All(r => r == null))
        {
            throw new InvalidOperationException("No room was furnished");
        }

        await KeepWorkAsync(house with { Rooms = [.. rooms.Select((r, i) => r ?? house.Rooms[i])] }, userId, epoch, ct);
        return [.. rooms.Select((r, i) => (r, i)).Where(x => x.r == null).Select(x => house.Rooms[x.i].Name)];
    }

    private async Task<Room> FurnishAsync(int index, Room room, string command, CancellationToken ct)
    {
        Note(index, "Looking around");
        var tries = new List<Room>();

        var answer = await Emerge.Run<RoomAnswer>(Decorator, pass =>
        {
            pass.SystemPrompt = Briefing.Decorator;
            pass.Command = command;
            pass.ReasoningEffort = ReasoningEffort.Low;
            pass.MaxIterations = MostTries * 2;
            pass.MaxWallTime = TimeSpan.FromMinutes(4);
            pass.AddTool(Tool.Of("try_room", "Puts these pieces in the room, moves the ones that nearly fit, and says what is wrong",
                ([Description("Every piece of the room, one per line: kind x,y faces colour")] string pieces, [Description("What you are doing, in two to six plain words, such as Moving the bed under the window")] string note) => TryRoom(index, room, pieces, note, tries, ct)));
        }, ct).AsTask();

        ct.ThrowIfCancellationRequested();

        if (tries.Count == 0)
        {
            throw new InvalidOperationException($"The decorator of room {index} tried nothing");
        }

        var best = answer.Room >= 1 && answer.Room <= tries.Count ? tries[answer.Room - 1] : tries.MinBy(t => new Layout(t, index).Problems.Count)!;
        var done = best with { Name = Short(answer.Name), Wall = Color(answer.Wall, room.Wall), Floor = Color(answer.Floor, room.Floor) };
        ShowRoom(index, done);

        lock (_showing)
        {
            _work.Value = _work.Value is { } work ? new DecoratorWork(work.Notes.Remove(index)) : null;
        }

        return done;
    }

    private string TryRoom(int index, Room room, string pieces, string note, List<Room> tries, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (tries.Count >= MostTries)
        {
            return "No tries are left. Answer with the best room so far.";
        }

        var read = Briefing.Read(pieces, tries.Count > 0 ? tries[^1].Pieces : room.Pieces, out var unread);

        if (read.Count > MostPieces)
        {
            return $"Use at most {MostPieces} pieces.";
        }

        var tidied = room with { Pieces = new Layout(room with { Pieces = read }, index).Tidied() };
        tries.Add(tidied);
        Note(index, note);
        ShowRoom(index, tidied);
        var skipped = unread.Count == 0 ? "" : $"\nThese lines name no piece there is, and were left out: {string.Join(" | ", unread.Take(6))}";
        return $"Room number {tries.Count}, after moving what nearly fitted:\n{Briefing.Describe(new Layout(tidied, index))}{skipped}";
    }

    private void ShowRoom(int index, Room room)
    {
        lock (_showing)
        {
            Show(_shown.Value!.With(index, room));
        }
    }

    private void Note(int index, string note)
    {
        lock (_showing)
        {
            _work.Value = _work.Value is { } work ? new DecoratorWork(work.Notes.SetItem(index, note.Trim().TrimEnd('.'))) : null;
        }
    }

    private static string Door(int index) => Shell.DoorOnRight(index) ? "The door is in the right wall." : "The door is in the left wall.";

    private static string Color(string? given, string otherwise) => given != null && Regex.IsMatch(given, "^#[0-9a-fA-F]{6}$") ? given : otherwise;

    private static string Short(string name) => name.Trim() is var n && n.Length > 28 ? n[..28].TrimEnd() : n;
}
