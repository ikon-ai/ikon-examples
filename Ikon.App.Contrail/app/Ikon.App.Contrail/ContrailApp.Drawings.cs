using System.Numerics;

/// <summary>Drawings made of trails: they are checked and kept, and those that their pilots let hang are in the sky of the next morning.</summary>
public partial class ContrailApp
{
    private const string PlainTitle = "A drawing in the sky";
    private const int MorningDrawings = 3;
    private const int PicturesPerDay = 40;
    private const float DrawingSize = 540;
    private static readonly TimeSpan LongestLook = TimeSpan.FromSeconds(20);

    /// <summary>A kept drawing that a page shows. Its picture is drawn anew each time and stored nowhere.</summary>
    private sealed record Kept(string Id, string Title, string Name, byte[] Picture, bool MayHang);

    public sealed class Look : Fit
    {
        [Description("What the lines show, as a title of one to four plain words, such as \"A heart\" or \"Two circles\"")]
        public string Title { get; set; } = "";

        [Description("0 for a random line, 5 for a simple shape that one can name, 10 for a drawing that everybody would show to a friend")]
        public int Score { get; set; }
    }

    private readonly ConcurrentDictionary<int, bool> _isOpen = new();
    private readonly ConcurrentDictionary<int, List<SkyTrail>> _drawings = new();
    private readonly ClientReactive<bool> _isKeeping = new(false);
    private readonly ClientReactive<Kept?> _kept = new(null);
    private readonly Allowance _pictures = new(12, TimeSpan.FromHours(1));

    private async Task KeepDrawingAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        IReadOnlyList<Stroke> strokes;
        string name;
        double drawnAt;

        lock (_gate)
        {
            var (pilot, now) = (_sky.Find(client) ?? throw new UserException("You are not in the sky. Reload the page."), Now);
            var own = pilot.Trail.Strokes(now);

            if (Drawing.WhyNotKeep(own) is { } reason)
            {
                throw new UserException(reason);
            }

            strokes = _sky.DrawingOf(pilot, own, now);
            (name, drawnAt) = (pilot.Name, now);
        }

        if (!_pictures.Take(userId, DateTimeOffset.UtcNow))
        {
            throw new UserException("You can't keep more drawings this hour. Try again later.");
        }

        _problem.Value = null;
        _isKeeping.Value = true;

        if (!await MayUseAsync(userId, "pictures", PicturesPerDay))
        {
            _isKeeping.Value = false;
            throw new UserException("You can't keep more drawings today. Try again tomorrow.");
        }

        KeepAsync(client, userId, name, strokes, drawnAt).ObserveInBackground();
    }

    private async Task KeepAsync(int client, string userId, string name, IReadOnlyList<Stroke> strokes, double drawnAt)
    {
        try
        {
            var dots = strokes.Select(s => s.Dots).ToList();
            var look = await LookAtAsync<Look>("What did they draw?", () => Sketch.Postcard(dots), Sketch.Width, Sketch.Height, LongestLook);

            if (!look.IsFitForAllAges)
            {
                _problem.SetFor(client, "That drawing can't be kept, because it may not suit all ages. Draw something else.");
                return;
            }

            var id = RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 12);
            var title = await FitTitleAsync(look.Title, id);

            // Somebody may have deleted their data while the picture was looked at
            strokes = [.. strokes.Where(s => !IsErasedSince(s.By, drawnAt))];

            if (IsErasedSince(userId, drawnAt))
            {
                return;
            }

            dots = [.. strokes.Select(s => s.Dots)];
            await SaveDrawingAsync(id, userId, name, title, strokes, Math.Clamp(look.Score, 0, 10));
            _kept.SetFor(client, new Kept(id, title, name, await Task.Run(() => ToJpeg(Sketch.Postcard(dots), Sketch.Width, Sketch.Height)), false));
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A drawing of user {userId} was not kept: {e}");
            _problem.SetFor(client, "The drawing could not be kept. Try again.");
        }
        finally
        {
            _isKeeping.SetFor(client, false);
        }
    }

    /// <summary>The title that an AI gave to a drawing, once another look at the words alone finds them fit to be read out, or a plain one.</summary>
    private static async Task<string> FitTitleAsync(string title, string id)
    {
        title = Drawing.CleanTitle(title);

        if (title.Length == 0)
        {
            return PlainTitle;
        }

        try
        {
            return await IsFitAsync("The title", title) ? title : PlainTitle;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The title of drawing {id} could not be checked, so it has a plain one: {e.Message}");
            return PlainTitle;
        }
    }

    /// <summary>The pilot says whether strangers may find their drawing in the sky of the next morning.</summary>
    private async Task LetHangAsync(Kept kept, bool mayHang)
    {
        if (mayHang && Album.WhyNotHang(InOwnSky) is { } reason)
        {
            throw new UserException(reason);
        }

        _kept.Value = kept with { MayHang = mayHang };
        await SaveMayHangAsync(kept.Id, ReactiveScope.UserId, mayHang);
    }

    /// <summary>Hangs drawings ahead of somebody who arrives: the one that their link names, or the best of yesterday.</summary>
    private async Task HangDrawingsAsync(int client, string? shared)
    {
        try
        {
            List<DrawingRow> rows = [];

            if (shared is { Length: 12 })
            {
                if (await FindDrawingAsync(shared) is { } row)
                {
                    rows.Add(row);
                }
                else
                {
                    _problem.SetFor(client, "The drawing in this link no longer exists.");
                }
            }
            else
            {
                rows.AddRange(await BestOfYesterdayAsync(MorningDrawings));
            }

            lock (_gate)
            {
                if (_sky.Find(client) is { } pilot)
                {
                    rows.RemoveAll(r => pilot.Standing.Hides.Contains(r.UserId));
                }
            }

            if (rows.Count == 0)
            {
                return;
            }

            var start = Sky.Start;
            List<SkyTrail> trails =
            [
                .. rows.SelectMany((row, i) =>
                {
                    // Side by side, and below the clouds
                    var heading = start.Yaw + (i - (rows.Count - 1) / 2f) * 22;
                    var (x, z) = Geo.Ahead(start.X, start.Z, heading, 2100);
                    return Drawing.Hang(Drawing.FromBytes(row.Strokes), new Vector3(x, 410, z), heading, DrawingSize)
                        .Select(s => new SkyTrail { IsDrawing = true, Color = i, Points = Pack(s, 0) });
                }),
            ];

            lock (_gate)
            {
                if (_sky.Find(client) == null)
                {
                    return;
                }

                _drawings[client] = trails;
            }

            if (_isOpen.ContainsKey(client))
            {
                await SendDrawingsAsync(client);
            }

            if (_receivers.ContainsKey(client))
            {
                await Task.Delay(TimeSpan.FromSeconds(shared == null ? 8 : 7));
                string name;

                lock (_gate)
                {
                    name = _sky.NameOf(client);
                }

                Broadcast(new RadioLine(client, shared == null ? "welcome.drawings" : "welcome.drawing",
                    new Dictionary<string, Word> { ["name"] = new Word.Name(name), ["other"] = new Word.Name(rows[0].Name), ["title"] = new Word.Name(rows[0].Title) }, Urgency.Tip, Now, 14));
            }
        }
        catch (Exception e)
        {
            // The sky is fine without them
            Log.Instance.Warning($"No drawings hang in the sky of client {client}: {e.Message}");
        }
    }

    private async Task SendDrawingsAsync(int client)
    {
        foreach (var stroke in _drawings.GetValueOrDefault(client) ?? [])
        {
            await app.SendMessageAsync(stroke, client);
        }
    }

    /// <summary>The platform has deleted the person's own rows. This takes their strokes out of the drawings of others.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await EraseAsync(args.UserId);
}
