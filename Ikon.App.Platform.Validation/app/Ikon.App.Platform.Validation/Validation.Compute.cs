using Ikon.Agentic.Compute;

public sealed record ComputeQuoteRequest(string Sku, int Quantity, int DelayMs = 0);

public sealed record ComputeQuote(string Sku, int Quantity, decimal Total);

public partial class Validation
{
    private const string ComputeQuoteFunction = "validation.compute.quote";

    // A parked run gives up its turn, so the parking check's runs finish in about one wait. Runs that kept their
    // turns while waiting would go ComputeParkingTurns at a time, one wait after another.
    private const int ComputeParkingRuns = 24;
    private const int ComputeParkingDelayMs = 300;
    private const int ComputeParkingTurns = 2;

    private readonly ComputeHost _compute = new(concurrentRuns: ComputeParkingTurns);

    private readonly ClientReactive<string?> _computeRunResult = new(null);
    private readonly ClientReactive<string?> _computeFilesResult = new(null);
    private readonly ClientReactive<string?> _computeCallsResult = new(null);
    private readonly ClientReactive<string?> _computeParkingResult = new(null);
    private readonly ClientReactive<string?> _computeLimitsResult = new(null);
    private readonly ClientReactive<string?> _computeBusy = new(null);

    [Function(Name = ComputeQuoteFunction, Description = "Prices a quantity of one SKU, after an optional wait", Visibility = FunctionVisibility.Local, Runs = FunctionRunner.Anyone)]
    public async Task<ComputeQuote> QuoteForComputeAsync(ComputeQuoteRequest request)
    {
        if (request.DelayMs > 0)
        {
            await Task.Delay(request.DelayMs);
        }

        var unit = request.Sku switch
        {
            "A1" => 2.5m,
            "B2" => 4m,
            _ => 1m,
        };

        return new ComputeQuote(request.Sku, request.Quantity, unit * request.Quantity);
    }

    private void RenderComputeSection(UIView view)
    {
        view.Column([Layout.Column.Lg], content: view =>
        {
            view.Text([Text.H2], "Compute");
            view.Text([Text.Caption], "JavaScript programs compiled to WebAssembly and run under Wasmtime, as an agent's compute tool runs them.");

            RenderComputeCard(view, "Program", "Sorting, regular expressions and JSON in one run.",
                "compute-run", "compute-run-result", _computeRunResult.Value, CheckComputeRunAsync);
            RenderComputeCard(view, "Files", "A CSV read line by line and a report written back.",
                "compute-files", "compute-files-result", _computeFilesResult.Value, CheckComputeFilesAsync);
            RenderComputeCard(view, "Registered functions", $"The program calls {ComputeQuoteFunction} with typed records.",
                "compute-calls", "compute-calls-result", _computeCallsResult.Value, CheckComputeCallsAsync);
            RenderComputeCard(view, "Waiting without a thread", $"{ComputeParkingRuns} runs, {ComputeParkingTurns} at a time, each waiting {ComputeParkingDelayMs} ms for a function.",
                "compute-parking", "compute-parking-result", _computeParkingResult.Value, CheckComputeParkingAsync);
            RenderComputeCard(view, "Limits", "Fuel ends a loop that never stops, and a program reaches only what it is given.",
                "compute-limits", "compute-limits-result", _computeLimitsResult.Value, CheckComputeLimitsAsync);
        });
    }

    private void RenderComputeCard(UIView view, string title, string description, string buttonId, string resultId, string? result, Func<Task<string>> check)
    {
        view.Box([Card.Default, "p-6"], key: buttonId, content: view =>
        {
            view.Text([Text.H3, "mb-1"], title);
            view.Text([Text.Caption, "mb-3"], description);

            view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
            {
                view.Button([Button.PrimaryMd],
                    text: "Run",
                    ariaLabel: $"Run {title}",
                    disabled: _computeBusy.Value != null,
                    disabledReason: _computeBusy.Value != null ? $"{_computeBusy.Value} is running" : null,
                    onClick: () => RunComputeCheckAsync(title, check, resultId),
                    props: TestId(buttonId));

                if (_computeBusy.Value == title)
                {
                    view.Spinner();
                }
            });

            if (result != null)
            {
                view.Text([Text.Body, "mt-3 break-all", result.StartsWith("PASS", StringComparison.Ordinal) ? "text-success-primary" : "text-error-primary"],
                    result, props: TestId(resultId));
            }
        });
    }

    private async Task RunComputeCheckAsync(string title, Func<Task<string>> check, string resultId)
    {
        var target = resultId switch
        {
            "compute-run-result" => _computeRunResult,
            "compute-files-result" => _computeFilesResult,
            "compute-calls-result" => _computeCallsResult,
            "compute-parking-result" => _computeParkingResult,
            _ => _computeLimitsResult,
        };

        _computeBusy.Value = title;
        target.Value = null;

        try
        {
            target.Value = await check();
        }
        catch (Exception ex)
        {
            target.Value = $"FAIL {ex.GetType().Name}: {ex.Message}";
        }
        finally
        {
            _computeBusy.Value = null;
        }
    }

    private async Task<string> CheckComputeRunAsync()
    {
        const string program = """
            function run(input) {
              const sorted = input.orders.slice().sort((a, b) => b.total - a.total);
              const dates = input.note.match(/\d{4}-\d{2}-\d{2}/g);
              const byCustomer = {};
              for (const o of input.orders) byCustomer[o.customer] = (byCustomer[o.customer] || 0) + o.total;
              return { top: sorted[0].id, dates, byCustomer, json: JSON.parse(JSON.stringify({ n: 1.5 })).n };
            }
            """;
        const string input = """{"orders":[{"id":"o1","customer":"Ada","total":12},{"id":"o2","customer":"Bob","total":30},{"id":"o3","customer":"Ada","total":5}],"note":"Shipped 2026-12-15, billed 2026-12-31"}""";
        const string expected = """{"top":"o2","dates":["2026-12-15","2026-12-31"],"byCustomer":{"Ada":17,"Bob":30},"json":1.5}""";

        var started = Stopwatch.GetTimestamp();
        var result = await _compute.RunJsonAsync(program, input);
        var ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        if (!result.Succeeded)
        {
            return $"FAIL run: {result.Failure} {result.Message}";
        }

        return result.Json == expected
            ? $"PASS run: {result.Json} in {ms:F0} ms"
            : $"FAIL run: got {result.Json}, expected {expected}";
    }

    private async Task<string> CheckComputeFilesAsync()
    {
        const string program = """
            function run() {
              const totals = new Map();
              let rows = 0;
              for (const row of csv.rows("orders.csv", { header: true })) {
                totals.set(row.customer, (totals.get(row.customer) || 0) + Number(row.total));
                rows++;
              }
              const names = [...totals.keys()].sort();
              files.writeLine("report.csv", "customer,total");
              for (const name of names) files.writeLine("report.csv", name + "," + totals.get(name));
              return rows;
            }
            """;

        var csv = new StringBuilder("customer,total\n");

        for (var i = 0; i < 5000; i++)
        {
            csv.Append(i % 3 == 0 ? "Ada" : i % 3 == 1 ? "Bob" : "Cy").Append(',').Append(i % 10).Append('\n');
        }

        using var report = new MemoryStream();
        var files = new ComputeFiles().Input("orders.csv", csv.ToString()).Output("report.csv", report);
        var result = await _compute.RunJsonAsync(program, null, files);

        if (!result.Succeeded)
        {
            return $"FAIL files: {result.Failure} {result.Message}";
        }

        var expected = new StringBuilder("customer,total\n");
        var sums = new Dictionary<string, int> { ["Ada"] = 0, ["Bob"] = 0, ["Cy"] = 0 };

        for (var i = 0; i < 5000; i++)
        {
            sums[i % 3 == 0 ? "Ada" : i % 3 == 1 ? "Bob" : "Cy"] += i % 10;
        }

        foreach (var (name, total) in sums)
        {
            expected.Append(name).Append(',').Append(total).Append('\n');
        }

        var written = Encoding.UTF8.GetString(report.ToArray());

        if (result.Json != "5000" || written != expected.ToString())
        {
            return $"FAIL files: read {result.Json} rows, wrote {written.Replace("\n", "|")}";
        }

        return $"PASS files: 5000 rows read ({files.BytesRead} bytes), report {written.Trim().Replace("\n", " | ")}";
    }

    private async Task<string> CheckComputeCallsAsync()
    {
        const string program = """
            function run(input) {
              const quotes = input.items.map(item => tools.validation_compute_quote({ sku: item.sku, quantity: item.quantity, delayMs: 20 }));
              let failed = null;
              try { tools.validation_compute_quote({ sku: "A1" }); } catch (e) { failed = e.message; }
              return { total: quotes.reduce((sum, q) => sum + q.total, 0), skus: quotes.map(q => q.sku), refused: failed !== null };
            }
            """;
        const string input = """{"items":[{"sku":"A1","quantity":3},{"sku":"B2","quantity":2},{"sku":"C3","quantity":4}]}""";
        const string expected = """{"total":19.5,"skus":["A1","B2","C3"],"refused":true}""";

        var result = await _compute.RunJsonAsync(program, input, calls: ComputeCalls.FromRegistry([ComputeQuoteFunction]));

        if (!result.Succeeded)
        {
            return $"FAIL calls: {result.Failure} {result.Message}";
        }

        return result.Json == expected
            ? $"PASS calls: {result.Json}"
            : $"FAIL calls: got {result.Json}, expected {expected}";
    }

    private async Task<string> CheckComputeParkingAsync()
    {
        const string program = """
            function run(input) {
              const q = tools.validation_compute_quote({ sku: "A1", quantity: input.n, delayMs: input.delay });
              return q.total;
            }
            """;

        var calls = ComputeCalls.FromRegistry([ComputeQuoteFunction]);
        using var compiled = _compute.Compile(program);
        var started = Stopwatch.GetTimestamp();
        var runs = Enumerable.Range(1, ComputeParkingRuns)
            .Select(n => _compute.RunJsonAsync(compiled, $$"""{"n":{{n}},"delay":{{ComputeParkingDelayMs}}}""", calls: calls))
            .ToArray();
        var results = await Task.WhenAll(runs);
        var ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        for (var i = 0; i < results.Length; i++)
        {
            var expected = ((i + 1) * 2.5).ToString(CultureInfo.InvariantCulture);

            if (!results[i].Succeeded || results[i].Json != expected)
            {
                return $"FAIL parking: run {i + 1} gave {results[i].Failure} {results[i].Json ?? results[i].Message}, expected {expected}";
            }
        }

        var keptTurns = ComputeParkingRuns / ComputeParkingTurns * ComputeParkingDelayMs;

        return ms < keptTurns / 2.0
            ? $"PASS parking: {ComputeParkingRuns} runs in {ms:F0} ms; keeping their turns while waiting would take at least {keptTurns} ms"
            : $"FAIL parking: {ComputeParkingRuns} runs took {ms:F0} ms; keeping their turns while waiting would take {keptTurns} ms";
    }

    private async Task<string> CheckComputeLimitsAsync()
    {
        var looped = await _compute.RunJsonAsync("function run() { let i = 0; while (true) { i++; } }", null,
            limits: _compute.Limits with { Fuel = 50_000_000 });

        if (looped.Failure != ComputeFailure.OutOfFuel)
        {
            return $"FAIL limits: the endless loop ended with {looped.Failure} {looped.Message}";
        }

        var reached = await _compute.RunJsonAsync("function run() { return fetch('https://example.com'); }", null);

        if (reached.Succeeded)
        {
            return $"FAIL limits: a program called fetch and got {reached.Json}";
        }

        var called = await _compute.RunJsonAsync("function run() { return tools.validation_compute_quote({ sku: 'A1', quantity: 1 }); }", null);

        if (called.Succeeded)
        {
            return $"FAIL limits: a program called a function it was not given and got {called.Json}";
        }

        return $"PASS limits: endless loop {looped.Failure}; fetch {reached.Failure}; an ungiven function {called.Failure}";
    }
}
