return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has files and boards of their own
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

/// <summary>What was asked, and what Hunch says about it.</summary>
public sealed record Said(string Asked, string Words);

[App]
public partial class HunchApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F6F4EE",
        ["foreground"] = "#1E1D1A",
        ["card"] = "#FFFFFF",
        ["muted"] = "#ECE8DD",
        ["muted-foreground"] = "#6E6A60",
        ["border"] = "#DDD8CB",
        ["primary"] = "#1E1D1A",
        ["primary-foreground"] = "#FFFFFF",
        ["font-sans"] = "Instrument Sans",
        ["font-body"] = "Instrument Sans",
        ["font-heading"] = "Instrument Sans",
        ["text-primary"] = "#1E1D1A",
        ["text-secondary"] = "#1E1D1A",
        ["text-tertiary"] = "#6E6A60",
        ["text-quaternary"] = "#6E6A60",
    });

    private const int MostFiles = 12;
    private const long LargestFile = 20 * 1024 * 1024;

    // The person's files and boards, as they are in the app's files. An instance is one person's
    private readonly Reactive<IReadOnlyList<Sheet>> _mine = new([]);

    // Boards were kept here before they were kept beside their files. LoadAsync moves a person's old boards to the files. The field keeps its name, because the stored boards are found by that name
    private readonly PersistentUserReactive<IReadOnlyList<Sheet>> _sheets = new([]);
    private readonly PersistentUserReactive<Used?> _used = new(null, key: "used");
    private readonly ClientReactive<string> _open = new("");
    private readonly ClientReactive<IReadOnlyList<Pick>> _picks = new([]);
    private readonly ClientReactive<IReadOnlyDictionary<string, Drawing>> _drawings = new(new Dictionary<string, Drawing>());
    private readonly ClientReactive<Said?> _said = new(null);
    private readonly ClientReactive<bool> _reading = new(false);
    private readonly ClientReactive<string?> _problem = new(null);

    // What the AI is doing, by the file it works on. Every window of the person sees it
    private readonly ReactiveDictionary<string, string> _busy = new();

    private readonly Dictionary<string, Book> _books = [];
    private readonly SemaphoreSlim _opening = new(1, 1);

    private string UserId => app.SessionIdentity.UserId ?? "";
    private static int Today => DateOnly.FromDateTime(DateTime.UtcNow).DayNumber;
    private string Folder => FolderOf(UserId);

    private static string FolderOf(string userId) => $"files/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(userId)))[..24]}";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is HunchException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            // Only the kind of failure: its text can hold words of the file or of the question
            Log.Instance.Error($"A press failed for user {UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        // Reading the boards begins before the first window is there
        var early = LoadAsync();

        app.OnClientJoined(async (context, _) =>
        {
            try
            {
                await early;
            }
            catch (Exception)
            {
                // The next line reads again, and fails this join if it can't either
            }

            await LoadAsync();
            await OpenAsync(context.ClientSessionId, _mine.Value.LastOrDefault(s => !IsSample(s.Id))?.Id ?? Samples.All[0].Id);
        });

        UI.Root([Page.Default], content: Render);
    }

    private static bool IsSample(string id) => Samples.All.Any(s => s.Id == id);

    private Sheet? SheetOf(string id) =>
        _mine.Value.FirstOrDefault(s => s.Id == id) ?? (Samples.All.FirstOrDefault(s => s.Id == id) is { } sample ? new Sheet(sample.Id, sample.Name, sample.Path, sample.Charts, sample.Questions) : null);

    private async Task OpenAsync(int client, string id)
    {
        if (SheetOf(id) is not { } sheet)
        {
            throw new HunchException("That file isn't here any more.");
        }

        _open.SetFor(client, id);
        _picks.SetFor(client, []);
        _said.SetFor(client, null);
        _drawings.SetFor(client, new Dictionary<string, Drawing>());
        await DrawAsync(client, sheet, []);

        // Not waited for, because the window is drawn already. A write that fails is made again by the next opening
        _ = TouchAsync(id).ContinueWith(failed => Log.Instance.Warning($"File {id} of user {UserId} could not be marked as used: {failed.Exception?.GetBaseException().GetType().Name}"), TaskContinuationOptions.OnlyOnFaulted);
    }

    /// <summary>Draws the file in the window, unless the person has opened another one there in the meantime.</summary>
    private Task DrawAsync(int client, Sheet sheet, IReadOnlyList<Pick> picks) => WithBookAsync(sheet, book =>
    {
        if (_open.ValueFor(client) == sheet.Id)
        {
            _drawings.SetFor(client, Draw(book, sheet.Charts, picks));
        }

        return book;
    });

    private Task<Book> BookAsync(Sheet sheet) => WithBookAsync(sheet, book => book);

    /// <summary>
    /// Uses the file, ready to answer questions. Opening a file closes those that no window shows and the analyst isn't using, so a file
    /// that a window may leave is used in here.
    /// </summary>
    private async Task<T> WithBookAsync<T>(Sheet sheet, Func<Book, T> use)
    {
        await _opening.WaitAsync();

        try
        {
            if (!_books.TryGetValue(sheet.Id, out var book))
            {
                var used = app.Clients.Ids.Select(_open.ValueFor).Concat(_busy.Keys).ToHashSet();

                foreach (var idle in _books.Keys.Where(id => !used.Contains(id)).ToList())
                {
                    _books[idle].Dispose();
                    _books.Remove(idle);
                }

                using var file = new MemoryStream(await app.Files.Private.ReadBytesAsync(sheet.Path));
                book = _books[sheet.Id] = Book.Open(file, sheet.Path);
            }

            return use(book);
        }
        finally
        {
            _opening.Release();
        }
    }

    private static Dictionary<string, Drawing> Draw(Book book, IReadOnlyList<Chart> charts, IReadOnlyList<Pick> picks) => charts.ToDictionary(c => c.Id, c =>
    {
        try
        {
            return Charts.Draw(book, c, picks);
        }
        catch (HunchException)
        {
            // The reason can name the file's columns, so it stays out of the log
            Log.Instance.Warning($"Chart {c.Id} could not be drawn");
            return Drawing.Failed(c.Kind, "This chart can't be drawn any more.");
        }
    });

    /// <summary>Picks the rows of one bar, or lets them go when they were picked already.</summary>
    private async Task PickAsync(int client, Sheet sheet, Pick pick)
    {
        var picks = _picks.ValueFor(client);
        await FilterAsync(client, sheet, picks.Contains(pick) ? [.. picks.Where(p => p != pick)] : [.. picks.Where(p => p.By != pick.By), pick]);
    }

    private async Task FilterAsync(int client, Sheet sheet, IReadOnlyList<Pick> picks)
    {
        _picks.SetFor(client, picks);
        await DrawAsync(client, sheet, picks);
    }

    /// <summary>Takes a chart off the board as it is now, because another window may have changed the board since this window drew the button.</summary>
    private async Task RemoveAsync(string id, string chart)
    {
        if (SheetOf(id) is { } sheet && sheet.Charts.Any(c => c.Id == chart) && !_busy.ContainsKey(id))
        {
            await KeepAsync(sheet with { Charts = [.. sheet.Charts.Where(c => c.Id != chart)], Before = sheet.Charts });
        }
    }

    private async Task UndoAsync(Sheet sheet)
    {
        if (sheet.Before is { } before && !_busy.ContainsKey(sheet.Id))
        {
            await KeepAsync(sheet with { Charts = before, Before = null });
        }
    }

    private Task<FileUploadResult> UploadStartAsync(FileUploadStartArgs args)
    {
        _problem.Value = Path.GetExtension(args.FileName).ToLowerInvariant() is not (".csv" or ".tsv" or ".txt" or ".xlsx" or ".xls") ? "Choose a CSV or Excel file."
            : _mine.Value.Count(s => !IsSample(s.Id)) >= MostFiles ? $"You have {MostFiles} files, the most there can be. Delete one first."
            : _busy.Count > 0 ? StillWorking
            : Allowance.WhyNotAdd(Allowance.On(_used.Value, Today));
        _reading.Value = _problem.Value == null;
        return Task.FromResult<FileUploadResult>(_reading.Value);
    }

    private async Task UploadCompleteAsync(FileUploadCompleteArgs args)
    {
        var client = ReactiveScope.ClientId;
        var deletions = _deletions;

        try
        {
            var bytes = await File.ReadAllBytesAsync(args.LocalTempFilePath!);
            var id = Guid.NewGuid().ToString("N");
            var name = Path.GetFileNameWithoutExtension(args.FileName).Trim();
            var sheet = new Sheet(id, name.Length > 0 ? name : "File", $"{Folder}/{id}{Path.GetExtension(args.FileName).ToLowerInvariant()}", [], []);

            // A file that can't be read is never kept
            Book.Open(new MemoryStream(bytes), sheet.Path).Dispose();

            // "Delete my data" was pressed while the file was on its way, so the file is not kept
            if (!await AddAsync(sheet, bytes, deletions))
            {
                return;
            }

            await OpenAsync(client, id);
            Ask(client, id, null);
        }
        catch (HunchException e)
        {
            _problem.SetFor(client, e.Message);
        }
        finally
        {
            _reading.SetFor(client, false);
        }
    }
}
