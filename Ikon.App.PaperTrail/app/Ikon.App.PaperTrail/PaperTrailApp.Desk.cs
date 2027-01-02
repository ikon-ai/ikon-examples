/// <summary>The desk: a person's reports and receipts as this instance holds them, what a page may do to them, and what a page is sent. Every number on the desk is worked out in Rules/ at the moment it is shown.</summary>
public partial class PaperTrailApp
{
    private const string SampleId = "sample";

    /// <summary>A receipt on the desk.</summary>
    private sealed class Paper
    {
        public required string Id { get; init; }

        /// <summary>"reading", "read", "failed" (it could not be read just now) or "not" (it is no receipt, or one too long for the page).</summary>
        public string Phase { get; set; } = "reading";

        /// <summary>"picture", "pdf", "sample", or "hidden": a picture that was read and not kept, because a card number on it could not be covered.</summary>
        public string Kind { get; set; } = "picture";

        /// <summary>Its place in the report, given once when it is added and never changed, so that the order is the same after receipts before it were deleted.</summary>
        public int Place { get; init; }

        public Reading? Read { get; set; }

        public Dictionary<string, string> Fixes { get; set; } = [];

        /// <summary>The picture as it is kept (a JPEG, with a bar over the card number where there is one), or a PDF until it was read. Null for a sample, for a PDF that was read, for a picture that is not kept, and for a kept receipt until a page opens it.</summary>
        public byte[]? File { get; set; }

        /// <summary>A small copy of the picture as a data URL, for the strip of receipts.</summary>
        public string Thumb { get; set; } = "";

        /// <summary>The picture as a data URL, made once.</summary>
        public string? Shown { get; set; }

        /// <summary>The row is in the database, so the file can be read from there.</summary>
        public bool IsKept { get; set; }

        /// <summary>A card number was painted over.</summary>
        public bool HasBar { get; set; }

        /// <summary>How long the model took to read it.</summary>
        public double Seconds { get; set; }

        /// <summary>Counts the readings of this receipt, so that an answer to an earlier one is not taken.</summary>
        public int Attempt { get; set; }

        public Receipt? Receipt => Read == null ? null : new Receipt(Id, Read, Fixes);
    }

    /// <summary>A link that the owner made for an approver, and what the approver decided.</summary>
    /// <param name="Digest">The fingerprint of the report as it was sent (<see cref="Report.Digest"/>).</param>
    /// <param name="Decision">"approved", "returned" or null.</param>
    private sealed record Link(string Id, string Digest, string? Decision, string? Note);

    /// <summary>A report on the desk.</summary>
    private sealed class Folder
    {
        public required string Id { get; init; }

        public required DateTimeOffset Since { get; init; }

        public List<Paper> Papers { get; } = [];

        public Link? Link { get; set; }
    }

    /// <summary>What one page has open.</summary>
    private sealed record Place(string ReportId, string? ReceiptId, string Tab);

    private readonly Dictionary<int, Place> _at = [];
    private readonly List<Folder> _folders = [];
    private Folder _sample = NewSample();
    private string? _lastReport;
    private readonly Allowance _adding = new(most: Picture.MostInReport * 2, TimeSpan.FromSeconds(60));
    private readonly Newest _views = new();
    private readonly Sends _sends = new();

    /// <summary>The report that the first file of a batch began, under the batch's name, so that the rest of the batch goes into it too.</summary>
    private readonly Dictionary<string, string> _batches = new(StringComparer.Ordinal);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static Folder NewSample()
    {
        var sample = new Folder { Id = SampleId, Since = DateTimeOffset.UtcNow };
        sample.Papers.AddRange(Samples.Trip(Today).Select(r => new Paper { Id = r.Id, Phase = "read", Kind = "sample", Read = r.Read }));
        return sample;
    }

    private Folder? Find(string id) => id == SampleId ? _sample : _folders.FirstOrDefault(f => f.Id == id);

    /// <param name="D">With "decide": the fingerprint of the report the page showed when the button was pressed.</param>
    /// <param name="B">With "add": a name that the files of one drop share.</param>
    private sealed record Press(string T, string? Id, string? Key, string? V, string? D, string? B, bool On);

    private static readonly JsonSerializerOptions PressFormat = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Everything a page does comes here, as a small message.</summary>
    private async Task ActAsync(string message)
    {
        Press? press;

        try
        {
            press = JsonSerializer.Deserialize<Press>(message, PressFormat);
        }
        catch (JsonException)
        {
            return;
        }

        if (press == null)
        {
            return;
        }

        var (client, id, value) = (ReactiveScope.ClientId, press.Id ?? "", press.V ?? "");

        if (press.T == "ok")
        {
            _problem.Value = null;
            return;
        }

        if (_review.Value != null)
        {
            // A page that shows somebody's report by its link can decide on it and open the menu, and nothing else
            if (press.T == "decide")
            {
                await DecideAsync(client, press.On, value, press.D ?? "");
            }
            else if (press.T == "menu")
            {
                _isMenu.Value = true;
            }

            return;
        }

        // Only the person's own desk acts on their reports
        if (ReactiveScope.UserId != UserId)
        {
            return;
        }

        switch (press.T)
        {
            case "report":
                Go(client, place => place with { ReportId = Find(id)?.Id ?? SampleId, ReceiptId = null });
                break;
            case "tab":
                Go(client, place => place with { Tab = value == "report" ? "report" : "receipts" });
                break;
            case "open":
                Go(client, place => place with { ReceiptId = id, Tab = "receipts" });
                break;
            case "new":
                NewReport(client);
                break;
            case "drop-report":
                DropReport(id);
                break;
            case "add":
                await AddAsync(client, id, press.B ?? "", value);
                break;
            case "again":
                await ReadAgainAsync(id);
                break;
            case "fix":
                Fix(id, press.Key ?? "", value);
                break;
            case "unfix":
                Unfix(id, press.Key ?? "");
                break;
            case "drop":
                Drop(id);
                break;
            case "reset":
                ResetSample();
                break;
            case "send":
                _link.Value = await ShareAsync(client);
                break;
            case "link":
                ShowLink(client);
                break;
            case "unsend":
                await UnshareAsync(id);
                break;
            case "menu":
                _isMenu.Value = true;
                break;
        }
    }

    private void Go(int client, Func<Place, Place> move)
    {
        lock (_gate)
        {
            if (!_at.TryGetValue(client, out var place))
            {
                return;
            }

            _at[client] = place = move(place);

            if (place.ReportId != SampleId)
            {
                _lastReport = place.ReportId;
            }
        }

        Show();
    }

    private string? WhyNotNewReport() => _folders.Count >= Picture.MostReports ? string.Create(CultureInfo.InvariantCulture, $"You have {Picture.MostReports} reports. Delete one first.") : null;

    /// <summary>Starts an empty report and opens it on the page that asked.</summary>
    private void NewReport(int client)
    {
        lock (_gate)
        {
            if (WhyNotNewReport() is { } reason)
            {
                throw new UserException(reason);
            }

            Open(client, AddFolder());
        }

        Show();
    }

    /// <summary>Called with the gate held.</summary>
    private Folder AddFolder()
    {
        var folder = new Folder { Id = Stored.NewId(), Since = DateTimeOffset.UtcNow };
        _folders.Add(folder);
        KeepFolder(folder);
        return folder;
    }

    /// <summary>Called with the gate held.</summary>
    private void Open(int client, Folder folder, string? receiptId = null)
    {
        _at[client] = new Place(folder.Id, receiptId, "receipts");
        _lastReport = folder.Id;
    }

    /// <summary>Deletes a report with its receipts, their pictures and its link.</summary>
    private void DropReport(string id)
    {
        lock (_gate)
        {
            if (_folders.FirstOrDefault(f => f.Id == id) is not { } folder)
            {
                return;
            }

            _folders.Remove(folder);
            // A sending that is under way leaves no link behind
            _sends.Stop(id);
            _lastReport = _lastReport == id ? null : _lastReport;

            foreach (var (client, place) in _at.ToList())
            {
                if (place.ReportId == id)
                {
                    _at[client] = new Place(_folders.LastOrDefault()?.Id ?? SampleId, null, "receipts");
                }
            }

            ForgetFolder(folder);
        }

        Show();
    }

    /// <summary>The report and the receipt a change is for, or a refusal. Called with the gate held.</summary>
    private (Folder Folder, Paper Paper) Locate(string receiptId)
    {
        foreach (var folder in _folders.Prepend(_sample))
        {
            if (folder.Papers.FirstOrDefault(p => p.Id == receiptId) is { } paper)
            {
                return (folder, paper);
            }
        }

        throw new UserException("That receipt is no longer here.");
    }

    /// <summary>A person corrects one figure. What the model read stays beside it.</summary>
    private void Fix(string receiptId, string key, string value)
    {
        lock (_gate)
        {
            var (folder, paper) = Locate(receiptId);

            if (paper.Receipt is not { } receipt)
            {
                throw new UserException("That receipt has not been read.");
            }

            value = value.Trim();

            if (receipt.WhyNotFix(key, value) is { } reason)
            {
                throw new UserException(reason);
            }

            paper.Fixes = new Dictionary<string, string>(paper.Fixes) { [key] = value };
            KeepPaper(folder, paper);
        }

        Show();
    }

    /// <summary>Takes a correction back: the figure is what was read again.</summary>
    private void Unfix(string receiptId, string key)
    {
        lock (_gate)
        {
            var (folder, paper) = Locate(receiptId);

            if (!paper.Fixes.ContainsKey(key))
            {
                return;
            }

            paper.Fixes = paper.Fixes.Where(f => f.Key != key).ToDictionary();
            KeepPaper(folder, paper);
        }

        Show();
    }

    /// <summary>Deletes one receipt and its picture.</summary>
    private void Drop(string receiptId)
    {
        lock (_gate)
        {
            var (folder, paper) = Locate(receiptId);

            if (folder == _sample)
            {
                throw new UserException("Receipts of the sample trip can't be deleted. Start your own report.");
            }

            folder.Papers.Remove(paper);
            ForgetPaper(paper);
        }

        Show();
    }

    private void ResetSample()
    {
        lock (_gate)
        {
            _sample = NewSample();
        }

        Show();
    }

    private static readonly JsonSerializerOptions ViewFormat = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DictionaryKeyPolicy = null };

    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    private static string Short(DateOnly day) => FormattableString.Invariant($"{day.Day} {Months[day.Month - 1]}");

    /// <summary>A report is named by the days of its receipts. Nobody types a name, so none has to be checked.</summary>
    private static string NameOf(Folder folder, Summary summary)
    {
        if (folder.Id == SampleId)
        {
            return "Sample trip";
        }

        var days = summary.Receipts.Select(r => r.Figures.Date).OfType<DateOnly>().ToList();

        if (days.Count == 0)
        {
            return "New report";
        }

        var (first, last) = (days.Min(), days.Max());
        return first == last ? FormattableString.Invariant($"{Short(first)} {first.Year}") : FormattableString.Invariant($"{Short(first)} to {Short(last)} {last.Year}");
    }

    /// <summary>Called with the gate held.</summary>
    private Summary Sum(Folder folder)
    {
        var earlier = folder.Id == SampleId
            ? []
            : _folders.Where(f => f.Since < folder.Since).SelectMany(f => f.Papers).Select(p => p.Receipt).OfType<Receipt>().Select(r => Policy.Print(r.Figures())).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return Report.Build([.. folder.Papers.Select(p => p.Receipt).OfType<Receipt>()], Today, earlier);
    }

    /// <summary>Where a report stands with its approver. Called with the gate held.</summary>
    private static string StateOf(Folder folder) => Approval.State(folder.Link?.Digest, folder.Link?.Decision, Report.Digest([.. folder.Papers.Select(p => p.Receipt).OfType<Receipt>()]));

    private static string Amount(decimal? amount, string currency) => amount is { } value ? Money.Show(value, Rates.PerEuro.ContainsKey(currency) ? currency : "EUR") : "";

    /// <summary>
    /// A report's numbers as a page or an approver reads them. No picture is in it, and no text that a person typed: a correction is told in numbers that code wrote.
    /// </summary>
    private static object Drawn(Summary summary) => new
    {
        Rows = summary.Receipts.Select(c => new
        {
            c.Receipt.Id,
            Date = c.Figures.Date is { } date ? Dates.Plain(date) : "",
            c.Figures.Merchant,
            c.Figures.Category,
            c.Figures.Currency,
            Net = Amount(c.Net, c.Figures.Currency),
            Vat = Amount(c.Figures.VatTotal, c.Figures.Currency),
            Total = Amount(c.Figures.Total, c.Figures.Currency),
            InEuros = Amount(c.InEuros, "EUR"),
            // A sentence is said once: two VAT rows with the same figures and the same fault read the same
            Notes = c.Findings.Select(f => f.Says).Concat(c.Breaches.Select(b => b.Says)).Distinct(StringComparer.Ordinal),
            Fixes = c.Receipt.Corrections().Select(x => new { x.Name, x.Read, x.Now }),
            c.IsBare,
        }),
        ByCategory = summary.ByCategory.Select(c => new { c.Category, c.Count, InEuros = Money.Show(c.InEuros) }),
        ByRate = summary.ByRate.Select(r => new { Rate = Money.Bare(r.Rate), Base = r.BaseInEuros is { } known ? Money.Show(known) : "", r.WithoutBase, Vat = Money.Show(r.VatInEuros) }),
        VatWithoutRate = summary.VatWithoutRate == 0m ? "" : Money.Show(summary.VatWithoutRate),
        Total = Money.Show(summary.Total),
        summary.Unconverted,
        summary.Flags,
        RateDay = Dates.Plain(Rates.Day),
        Rates = summary.Receipts.Select(c => c.Figures.Currency).Where(c => c != Rates.ReportCurrency && Rates.PerEuro.ContainsKey(c)).Distinct(StringComparer.Ordinal)
            .Select(c => new { Currency = c, PerEuro = Rates.PerEuro[c].ToString("0.0000", CultureInfo.InvariantCulture) }),
    };

    private static double[]? Corners(Box? box) => box == null ? null : [box.X, box.Y, box.W, box.H];

    /// <summary>One receipt with every figure under its name, the text in force and what was read when a person changed it.</summary>
    private static object Drawn(Paper paper, Checked? found)
    {
        var figures = new Dictionary<string, object>(StringComparer.Ordinal);

        if (paper.Read is { } read)
        {
            void Put(string key, string text, Box? box) => figures[key] = new { T = paper.Fixes.GetValueOrDefault(key, text), R = paper.Fixes.ContainsKey(key) ? text : null, B = Corners(box) };
            Put(Keys.Date, read.Date, read.DateBox);
            Put(Keys.Currency, read.Currency, null);
            Put(Keys.Category, read.Category, null);
            Put(Keys.Gross, read.IsGross ? "yes" : "no", null);
            Put(Keys.Subtotal, read.Subtotal, read.SubtotalBox);
            Put(Keys.Total, read.Total, read.TotalBox);

            for (var i = 0; i < read.Lines.Count; i++)
            {
                var line = read.Lines[i];
                Put(Keys.LineQuantity(i), line.Quantity, line.Box);
                Put(Keys.LineUnit(i), line.UnitPrice, line.Box);
                Put(Keys.LineAmount(i), line.Amount, line.Box);
                Put(Keys.LineRate(i), line.VatRate, line.Box);
            }

            for (var i = 0; i < read.Vat.Count; i++)
            {
                var row = read.Vat[i];
                Put(Keys.VatRate(i), row.Rate, row.Box);
                Put(Keys.VatBase(i), row.Base, row.Box);
                Put(Keys.VatAmount(i), row.Amount, row.Box);
            }
        }

        return new
        {
            paper.Id,
            paper.Phase,
            paper.Kind,
            paper.HasBar,
            Seconds = Math.Round(paper.Seconds, 1),
            Merchant = paper.Read?.Merchant ?? "",
            VatNumber = paper.Read?.VatNumber ?? "",
            Lines = paper.Read?.Lines.Select((l, i) => new { l.Text, IsAlcohol = found != null && Policy.IsAlcohol(found.Figures.Lines[i], found.Figures.Currency) }),
            VatRows = paper.Read?.Vat.Count ?? 0,
            Figures = figures,
            Findings = found?.Findings.Select(f => new { f.Key, f.Rule, f.Computed, f.Printed, f.Says, Choices = f.Choices.Select(c => new { c.Label, c.Value }) }),
            Ran = found?.Ran ?? [],
            Breaches = found?.Breaches.Select(b => new { b.Rule, b.Says, b.Key }),
            InEuros = found == null ? "" : Amount(found.InEuros, "EUR"),
        };
    }

    /// <summary>Sends every page of the person what it has open.</summary>
    private void Show()
    {
        var views = new List<(int Client, string View, Paper? Open)>();
        long number;

        lock (_gate)
        {
            // Three readings can end at once, and each sends its view after the lock: an older view must not arrive last
            number = _views.Next();
            var summaries = new Dictionary<string, Summary>(StringComparer.Ordinal);
            Summary Of(Folder folder) => summaries.TryGetValue(folder.Id, out var made) ? made : summaries[folder.Id] = Sum(folder);

            foreach (var client in Desks)
            {
                if (!_at.TryGetValue(client, out var place))
                {
                    continue;
                }

                var folder = Find(place.ReportId) ?? _sample;
                var summary = Of(folder);
                Checked? Found(Paper paper) => summary.Receipts.FirstOrDefault(c => c.Receipt.Id == paper.Id);

                // Without a choice of its own a page opens the first receipt whose sums do not add up, or else the first with a rule broken, or else the first
                var open = folder.Papers.FirstOrDefault(p => p.Id == place.ReceiptId) ?? folder.Papers.FirstOrDefault(p => Found(p) is { Findings.Count: > 0 })
                    ?? folder.Papers.FirstOrDefault(p => Found(p) is { Flags: > 0 }) ?? folder.Papers.FirstOrDefault();
                var state = StateOf(folder);

                views.Add((client, JsonSerializer.Serialize(new
                {
                    place.Tab,
                    Reports = _folders.Prepend(_sample).Select(f => new { f.Id, Name = NameOf(f, Of(f)), Count = f.Papers.Count, Of(f).Flags, State = StateOf(f) }),
                    Report = new
                    {
                        folder.Id,
                        Name = NameOf(folder, summary),
                        IsSample = folder == _sample,
                        State = state,
                        // The approver's line stays until the report is sent again, also while its owner acts on it
                        Decision = folder.Link?.Decision ?? "",
                        Note = folder.Link?.Note ?? "",
                        HasLink = folder.Link != null,
                        WhyNotSend = folder == _sample ? "The sample trip can't be sent." : Approval.WhyNotSend([.. folder.Papers.Select(p => p.Phase)]) ?? "",
                    },
                    Receipts = folder.Papers.Select(p => new
                    {
                        p.Id,
                        p.Phase,
                        p.Kind,
                        p.Thumb,
                        Merchant = p.Read?.Merchant ?? "",
                        Total = Found(p) is { } c ? Amount(c.Figures.Total, c.Figures.Currency) : "",
                        Currency = Found(p)?.Figures.Currency ?? "",
                        Flags = Found(p)?.Flags ?? 0,
                        IsBare = Found(p)?.IsBare ?? false,
                    }),
                    Open = open == null ? null : Drawn(open, Found(open)),
                    Summary = Drawn(summary),
                    Csv = Report.Csv(summary),
                    Limits = new { Receipts = Picture.MostInReport, Reports = Picture.MostReports, PdfMb = Picture.LargestPdf / (1024 * 1024), PdfPages = Picture.MostPdfPages, Daily = DailyLimit.Most(Costly.Read), Days = KeptDays },
                    Rules = Policy.Rules.Count,
                    Categories = Categories.All,
                    Currencies = Rates.PerEuro.Keys,
                    IsUnread = _isUnread,
                    IsUnsaved = _isUnsaved,
                }, ViewFormat), open));
            }
        }

        foreach (var (client, view, open) in views)
        {
            _views.Send(client, number, () =>
            {
                _view.SetFor(client, view);
                ShowPicture(client, open);
            });
        }
    }

    /// <summary>Sends a page the picture of the receipt it has open. A kept picture that is not in memory is read from the database first.</summary>
    private void ShowPicture(int client, Paper? open)
    {
        if (open is not { Kind: "picture" })
        {
            _picture.SetFor(client, "");
            return;
        }

        if (open.File is { } file)
        {
            _picture.SetFor(client, open.Shown ??= $"data:image/jpeg;base64,{Convert.ToBase64String(file)}");
            return;
        }

        _picture.SetFor(client, "");

        if (open.IsKept)
        {
            FetchPictureAsync(open).ObserveInBackground();
        }
    }

    /// <summary>A few words about what the page shows, for a reader that cannot see the drawing.</summary>
    private string Words()
    {
        lock (_gate)
        {
            if (!_at.TryGetValue(ReactiveScope.ClientId, out var place) || Find(place.ReportId) is not { } folder)
            {
                return "Paper Trail";
            }

            var summary = Sum(folder);
            return FormattableString.Invariant($"{NameOf(folder, summary)}: {folder.Papers.Count} {(folder.Papers.Count == 1 ? "receipt" : "receipts")}, {Money.Plain(summary.Total)} EUR, {summary.Flags} marked.");
        }
    }
}
