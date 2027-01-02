/// <summary>
/// Taking a picture or a PDF in and having a model copy it. The file is held in this server's memory while it is read. A picture is written to the database only afterwards,
/// with a bar over the card number where the model placed one, and not at all when a card number is on it that nobody could place (Rules/Redact.cs). A PDF is never written:
/// nothing uses it after it was read. A file that could not be read is never written anywhere. No file and no figure is logged.
/// </summary>
public partial class PaperTrailApp
{
    // Zero retention and no training on Amazon Bedrock in the EU or the United States (data/ai/ai_models.json). The route without a region is not used
    private const LLMModel Eye = LLMModel.Claude55Haiku;
    private static readonly ModelRegion[] EyeRegions = [ModelRegion.Eu, ModelRegion.Us];
    private const int ThumbSize = 200;

    /// <summary>At most this many receipts of one person are with the model at once.</summary>
    private readonly SemaphoreSlim _reading = new(3, 3);

    /// <summary>
    /// A picture or a PDF has come from a page. It goes into the report the page had open when the person chose the file, whatever the page shows by now.
    /// From the sample trip the first file of a drop begins a new report, and the rest of the drop goes into the same one.
    /// </summary>
    /// <param name="reportId">The report the page had open when the file was chosen.</param>
    /// <param name="batch">A name that the files of one drop share.</param>
    private async Task AddAsync(int client, string reportId, string batch, string dataUrl)
    {
        // Taken before anything is waited for: a file that was sent before its person deleted their data is not kept after it
        var arrived = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            if (WhyNotAdd(client, reportId, batch) is { } reason)
            {
                throw new UserException(reason);
            }
        }

        if (!_adding.Take(UserId, arrived))
        {
            throw new UserException("That was a lot of receipts in a minute. Wait a moment and try again.");
        }

        var (file, kind) = ReadFile(dataUrl);
        var thumb = kind == "picture" ? $"data:image/jpeg;base64,{Convert.ToBase64String(ImageUtils.EncodeJpeg(file, ThumbSize, 62).Bytes)}" : "";

        if (await WhyNotAsync(Costly.Read) is { } limit)
        {
            throw new UserException(limit);
        }

        if (_keeping.IsForgottenSince(UserId, arrived))
        {
            throw new UserException("Your data was deleted, so this file was not added.");
        }

        Paper paper;

        lock (_gate)
        {
            // The report may have been deleted while the day's count was saved
            if (WhyNotAdd(client, reportId, batch) is { } reason)
            {
                throw new UserException(reason);
            }

            var folder = Target(reportId, batch);

            if (folder == null)
            {
                folder = AddFolder();

                if (_batches.Count >= 64)
                {
                    _batches.Clear();
                }

                _batches[batch] = folder.Id;
            }

            paper = new Paper { Id = Stored.NewId(), Kind = kind, File = file, Thumb = thumb, Attempt = 1, Place = folder.Papers.Count == 0 ? 0 : folder.Papers.Max(p => p.Place) + 1 };
            folder.Papers.Add(paper);

            // The page follows the new receipt, unless the person has turned to another report meanwhile
            if (_at.TryGetValue(client, out var place) && (place.ReportId == folder.Id || place.ReportId == reportId))
            {
                Open(client, folder, paper.Id);
            }
        }

        Show();
        ReadAsync(paper, attempt: 1).ObserveInBackground();
    }

    /// <summary>The report a file goes into, or null when it begins a new one. Called with the gate held.</summary>
    private Folder? Target(string reportId, string batch) =>
        reportId != SampleId ? _folders.FirstOrDefault(f => f.Id == reportId)
        : _batches.TryGetValue(batch, out var begun) ? _folders.FirstOrDefault(f => f.Id == begun)
        : null;

    /// <summary>Called with the gate held.</summary>
    private string? WhyNotAdd(int client, string reportId, string batch)
    {
        if (!_at.ContainsKey(client) || batch.Length is 0 or > 32)
        {
            return "That page is no longer open.";
        }

        var folder = Target(reportId, batch);

        return folder == null && reportId != SampleId ? "That report is no longer here, so the file was not added."
            : folder == null ? WhyNotNewReport()
            : folder.Papers.Count >= Picture.MostInReport ? string.Create(CultureInfo.InvariantCulture, $"A report holds {Picture.MostInReport} receipts. Start another report.")
            : null;
    }

    /// <returns>A JPEG without the camera's metadata, at most 1280 pixels on its longer side, or a PDF as it came.</returns>
    private static (byte[] File, string Kind) ReadFile(string dataUrl)
    {
        var comma = dataUrl.IndexOf(',', StringComparison.Ordinal);

        // Base64 is four letters for three bytes. Nothing longer than the largest file is decoded at all
        if (comma < 0 || !dataUrl.StartsWith("data:", StringComparison.Ordinal) || dataUrl.Length - comma > Picture.LargestPicture / 3 * 4 + 16)
        {
            throw new UserException("That file didn't arrive, or it is too large.");
        }

        byte[] bytes;

        try
        {
            bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
        }
        catch (FormatException)
        {
            throw new UserException("That file can't be read. Try again.");
        }

        if (Picture.IsPdf(bytes))
        {
            if (bytes.Length > Picture.LargestPdf)
            {
                throw new UserException(string.Create(CultureInfo.InvariantCulture, $"That PDF is over {Picture.LargestPdf / (1024 * 1024)} MB."));
            }

            // A model is paid for every page, so the pages are counted before one is sent
            return Picture.WhyNotPdf(Picture.PdfPages(bytes)) is { } reason ? throw new UserException(reason) : (bytes, "pdf");
        }

        try
        {
            // The size is read from the head of the file before any of it is decoded
            var (width, height) = ImageUtils.GetImageDimensions(bytes);
            return Picture.WhyNot(width, height) is { } reason ? throw new UserException(reason) : (ImageUtils.EncodeJpeg(bytes, Picture.Kept, 82).Bytes, "picture");
        }
        catch (Exception e) when (e is not UserException)
        {
            throw new UserException("That is not a picture or a PDF this app can read.");
        }
    }

    /// <summary>"Read again", for a receipt that could not be read at the first try. It counts toward the day like any other reading.</summary>
    private async Task ReadAgainAsync(string receiptId)
    {
        Paper paper;

        lock (_gate)
        {
            (_, paper) = Locate(receiptId);

            if (paper.Phase != "failed" || paper.File == null)
            {
                return;
            }
        }

        if (await WhyNotAsync(Costly.Read) is { } limit)
        {
            throw new UserException(limit);
        }

        int attempt;

        lock (_gate)
        {
            if (paper.Phase != "failed")
            {
                return;
            }

            (paper.Phase, attempt) = ("reading", ++paper.Attempt);
        }

        Show();
        ReadAsync(paper, attempt).ObserveInBackground();
    }

    /// <summary>The receipt, if it is still on the desk and still waiting for this reading. Called with the gate held.</summary>
    private Folder? Waiting(Paper paper, int attempt) => paper.Phase == "reading" && paper.Attempt == attempt ? _folders.FirstOrDefault(f => f.Papers.Contains(paper)) : null;

    private async Task ReadAsync(Paper paper, int attempt)
    {
        Script.Seen? seen = null;
        var clock = Stopwatch.StartNew();

        try
        {
            await _reading.WaitAsync(app.StoppingToken);

            try
            {
                byte[]? file;

                lock (_gate)
                {
                    // Deleted while it waited its turn: nothing is sent to a model
                    file = Waiting(paper, attempt) == null ? null : paper.File;
                }

                if (file == null)
                {
                    return;
                }

                await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(2), "reading a receipt");
                clock.Restart();
                IMessagePart part = paper.Kind == "pdf" ? new PdfPart(file, "application/pdf") : new ImagePart(file, MimeTypes.ImageJpeg);
                var context = new LLMContext().Add(new MessageBlock(MessageBlockRole.User, [part]));

                seen = await Emerge.Run<Script.Seen>(Eye, context, pass =>
                {
                    pass.SystemPrompt = Script.Reading;
                    pass.Command = Script.Question;
                    pass.ReasoningEffort = ReasoningEffort.None;
                    pass.Regions = EyeRegions;
                });
                Log.Instance.Info(FormattableString.Invariant($"A model read a receipt of user {UserId} in {clock.Elapsed.TotalSeconds:0.0} s"));
            }
            finally
            {
                _reading.Release();
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A receipt of user {UserId} was not read: {e.GetType().Name}");
        }

        var copied = seen is { IsReceipt: true } ? Script.ToReading(seen) : null;
        var read = copied == null ? null : Reading.Fit(copied);
        byte[]? painted = null;
        var thumb = "";
        var isHidden = false;

        // A card number is covered before the picture is kept. Until then the picture is only in this server's memory
        if (read != null && paper.Kind == "picture")
        {
            var (cover, card) = Redact.Decide(seen!.CardNumberBox, copied!.HoldsCardNumber);

            if (cover == Cover.Bar)
            {
                try
                {
                    var file = paper.File!;
                    var (pixels, width, height) = ImageUtils.DecodeToRgba(file);
                    Redact.Paint(pixels, width, height, card!);
                    painted = ImageUtils.EncodeJpeg(ImageUtils.EncodePng(pixels, width, height), Picture.Kept, 82).Bytes;
                    thumb = $"data:image/jpeg;base64,{Convert.ToBase64String(ImageUtils.EncodeJpeg(painted, ThumbSize, 62).Bytes)}";
                }
                catch (Exception e)
                {
                    // The figures are kept and the picture is not: a picture whose card number could not be covered is never saved or shown
                    Log.Instance.Warning($"A card number on a receipt of user {UserId} could not be painted over, so its picture is not kept: {e.GetType().Name}");
                    cover = Cover.NoPicture;
                }
            }

            isHidden = cover == Cover.NoPicture;
        }

        var isGone = false;

        lock (_gate)
        {
            if (Waiting(paper, attempt) is not { } folder)
            {
                // The person deleted it, or their data, while the model read. Nothing is kept of it
                isGone = true;
            }
            else if (read != null)
            {
                (paper.Phase, paper.Read, paper.Seconds) = ("read", read, clock.Elapsed.TotalSeconds);

                if (painted != null)
                {
                    (paper.File, paper.Thumb, paper.Shown, paper.HasBar) = (painted, thumb, null, true);
                }
                else if (isHidden)
                {
                    (paper.Kind, paper.File, paper.Thumb, paper.Shown) = ("hidden", null, "", null);
                }
                else if (paper.Kind == "pdf")
                {
                    // Nothing uses a PDF after it was read, and no card number on it was covered
                    paper.File = null;
                }

                KeepPaper(folder, paper);
            }
            else if (seen != null)
            {
                // No receipt, or one with more lines than the page takes, so the file and its small copy are dropped from memory
                (paper.Phase, paper.File, paper.Shown, paper.Thumb) = ("not", null, null, "");
            }
            else
            {
                paper.Phase = "failed";
            }
        }

        if (!isGone)
        {
            Show();
        }
    }
}
