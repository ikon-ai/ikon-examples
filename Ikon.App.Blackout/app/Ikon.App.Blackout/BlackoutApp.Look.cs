/// <summary>
/// The camera: photos of a room become a list of things, and one picture during a game says which thing somebody points at.
/// A picture is only ever in this server's memory, for as long as a model takes to look at it. It is never written anywhere, never logged,
/// and never sent to another page: not even back to the page it came from.
/// </summary>
public partial class BlackoutApp
{
    // Claude on Amazon Bedrock, in the EU or the United States: those routes keep nothing of a call and train on nothing. The route without a region keeps calls for 30 days, so it is left out
    private const LLMModel Eye = LLMModel.Claude55Haiku;
    private static readonly ModelRegion[] EyeRegions = [ModelRegion.Eu, ModelRegion.Us];

    private const int MostPhotos = 3;
    private const int LargestPicture = 6 * 1024 * 1024;

    /// <summary>The longest side of a picture that a model gets.</summary>
    private const int PhotoSize = 1024;
    private const int FrameSize = 640;

    private static readonly TimeSpan LongestRoomLook = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan LongestSpot = TimeSpan.FromSeconds(9);
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(7);

    // Photos wait here between the moment a page sends them and the moment it asks for the look, which is at once. What waits longer is dropped
    private static readonly TimeSpan PhotosWait = TimeSpan.FromMinutes(2);

    private sealed record Waiting(List<byte[]> Photos, DateTimeOffset Since);

    private readonly ConcurrentDictionary<int, Waiting> _photos = new();

    // One scan every other second is as fast as anybody can point at things
    private readonly Allowance _scanning = new(most: 8, TimeSpan.FromSeconds(16));

    /// <summary>A picture as a page sends it, decoded and made small. Encoding it again also leaves behind whatever the camera wrote into the file, such as the place it was taken.</summary>
    private static byte[] ReadPicture(string dataUrl, int size)
    {
        var comma = dataUrl.IndexOf(',', StringComparison.Ordinal);

        if (!dataUrl.StartsWith("data:image/", StringComparison.Ordinal) || comma < 0 || dataUrl.Length > LargestPicture)
        {
            throw new UserException("That picture didn't arrive. Try again.");
        }

        try
        {
            var bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
            // Read from the file's first bytes: nothing is decoded before the size is known to be small enough
            var (width, height) = ImageUtils.GetImageDimensions(bytes);
            return Picture.WhyNot(width, height) is { } reason ? throw new UserException(reason) : ImageUtils.EncodeJpeg(bytes, size, 80).Bytes;
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Debug($"A picture of {dataUrl.Length} characters could not be read: {e.GetType().Name}");
            throw new UserException("That picture can't be read. Try again.");
        }
    }

    private void AddPhoto(string dataUrl)
    {
        var client = ReactiveScope.ClientId;
        var table = TableOf(client);

        lock (table.Gate)
        {
            if (table.Game is { Phase: Phase.Play } || table.Stage == Stage.Looking)
            {
                return;
            }
        }

        var photo = ReadPicture(dataUrl, PhotoSize);
        var waiting = _photos.GetOrAdd(client, _ => new Waiting([], DateTimeOffset.UtcNow));

        lock (waiting)
        {
            if (waiting.Photos.Count < MostPhotos)
            {
                waiting.Photos.Add(photo);
            }
        }
    }

    private void DropOldPhotos()
    {
        foreach (var (client, waiting) in _photos)
        {
            if (DateTimeOffset.UtcNow - waiting.Since > PhotosWait)
            {
                _photos.TryRemove(client, out _);
            }
        }
    }

    /// <summary>A model looks at the photos a page has just sent and says which things are in the room. The rules then make the list, and the photos are dropped.</summary>
    private async Task LookAtRoomAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var table = TableOf(client);

        if (!_photos.TryRemove(client, out var waiting) || waiting.Photos.Count == 0)
        {
            throw new UserException("Take a photo of the room first.");
        }

        int number;

        lock (table.Gate)
        {
            if (table.Game is { Phase: Phase.Play } || table.Stage == Stage.Looking)
            {
                throw new UserException("Somebody is already setting up or playing a game in this room.");
            }

            table.Clear();
            table.Stage = Stage.Looking;
            table.Looker = userId;
            number = table.Number;
        }

        Show(table);
        string? problem = null;
        IReadOnlyList<Thing> things = [];

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(2), "looking at a room");

            if (await WhyNotAsync(userId, Costly.Room) is { } reason)
            {
                problem = reason;
            }
            else
            {
                things = await SeeRoomAsync(waiting.Photos);
                problem = things.Count < Rooms.Fewest ? $"I can only make out {things.Count} {(things.Count == 1 ? "thing" : "things")} to hide a lock on, and it takes {Rooms.Fewest}. Take photos that show more of the room, with the lights on." : null;
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A room in {Place} could not be looked at: {e.GetType().Name}");
            problem = "Nobody could look at the room just now. Try again in a moment, or play the sample room.";
        }
        finally
        {
            // Nothing holds the photos after this
            waiting.Photos.Clear();
        }

        lock (table.Gate)
        {
            // The table was cleared or taken for something else while the model looked
            if (table.Number != number || table.Stage != Stage.Looking)
            {
                return;
            }

            if (problem != null)
            {
                table.Clear();
            }
            else
            {
                table.Stage = Stage.Found;
                table.IsOwn = true;
                table.Things = things;
            }
        }

        if (problem != null && app.Clients[client] != null)
        {
            _problem.SetFor(client, problem);
        }

        Log.Instance.Info($"A room in {Place} was looked at: {things.Count} things");
        Show(table);
    }

    private async Task<IReadOnlyList<Thing>> SeeRoomAsync(IReadOnlyList<byte[]> photos)
    {
        var clock = Stopwatch.StartNew();
        var context = new LLMContext().Add(new MessageBlock(MessageBlockRole.User, [.. photos.Select(p => new ImagePart(p, MimeTypes.ImageJpeg))]));
        using var late = new CancellationTokenSource(LongestRoomLook);
        var seen = await Emerge.Run<Script.SeenRoom>(Eye, context, pass =>
        {
            pass.SystemPrompt = Script.Room;
            pass.Command = Script.RoomQuestion;
            pass.ReasoningEffort = ReasoningEffort.None;
            pass.Regions = EyeRegions;
        }, late.Token).AsTask().WaitAsync(LongestRoomLook);

        var found = (seen.Things ?? []).Select(t => new Seen(t.Kind, t.Detail, t.Colour, t.Material, t.Size, t.OnFloor, t.OnWall, t.GivesLight, t.KeepsThings, t.Soft, t.Photo, t.Left, t.Right)).ToList();
        var things = Rooms.From(found, withDetails: true);

        // The few words about a thing are a model's own, and everybody in the room reads them. When they can't be checked, the things go by their kinds alone
        var words = string.Join('\n', things.Select(t => t.Label));
        var isChecked = things.Count > 0 && await IsFriendlyAsync(words);
        Log.Instance.Debug(FormattableString.Invariant($"A model saw {found.Count} things in {photos.Count} photos in {clock.Elapsed.TotalSeconds:0.0} s{(isChecked ? "" : "; their details were not passed")}"));
        return isChecked ? things : Rooms.From(found, withDetails: false);
    }

    /// <summary>Somebody points the camera at something and presses the button: a model says which kind of thing it is, and the game decides what that means.</summary>
    /// <param name="moment">The place in the game that the page showed when the button was pressed.</param>
    private async Task ScanAsync(string dataUrl, Moment? moment)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var table = TableOf(client);
        List<Kind> kinds;

        lock (table.Gate)
        {
            kinds = [.. table.Things.Select(t => t.Kind)];

            if (MomentOf(table) == null || !table.IsOwn)
            {
                return;
            }

            // Somebody else opened the lock before this press arrived: no model is asked, and nothing is counted
            if (moment != MomentOf(table))
            {
                throw new UserException("Too late: the room has moved on. Scan again.");
            }
        }

        if (!_scanning.Take(userId, DateTimeOffset.UtcNow))
        {
            throw new UserException("Slower. One thing at a time.");
        }

        var frame = ReadPicture(dataUrl, FrameSize);

        if (await WhyNotAsync(userId, Costly.Look) is { } reason)
        {
            // With the day used up, this page taps the thing in the list from now on. A count that failed says nothing about the day, so the camera stays
            if (reason != DailyLimit.WhyNotCounted(Costly.Look))
            {
                _blind[client] = true;
                Show(table);
            }

            throw new UserException(reason);
        }

        Script.Spotted spotted;

        try
        {
            var context = new LLMContext().Add(new MessageBlock(MessageBlockRole.User, [new ImagePart(frame, MimeTypes.ImageJpeg)]));
            using var late = new CancellationTokenSource(LongestSpot);
            spotted = await Emerge.Run<Script.Spotted>(Eye, context, pass =>
            {
                pass.SystemPrompt = Script.Spot;
                pass.Command = Script.SpotQuestion(kinds);
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.Regions = EyeRegions;
            }, late.Token).AsTask().WaitAsync(LongestSpot);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A scan in {Place} got no answer: {e.GetType().Name}");
            throw new UserException("The camera's eye blinked. Scan again.");
        }

        int? thing;

        lock (table.Gate)
        {
            thing = spotted.IsSure ? table.Things.FirstOrDefault(t => t.Kind == spotted.Kind)?.Id : null;
        }

        if (thing is not { } id)
        {
            // Nothing that a lock could be on: it costs no time
            throw new UserException(Intercom.Say(Cue.Unclear, Random.Shared));
        }

        if (!Point(table, id, moment))
        {
            throw new UserException("Too late: the room has moved on. Scan again.");
        }
    }

    /// <returns>False also when it could not be checked. What nobody could check is not shown or said.</returns>
    private async Task<bool> IsFriendlyAsync(string words)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }]).WaitAsync(LongestCheck);
                return Friendly.MayShow(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check words in {Place} failed: {e.GetType().Name}");
            }
        }

        return false;
    }
}
