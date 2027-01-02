/// <summary>One page to print or send: the business, the range of results and every assumption with its source.</summary>
public static class Summary
{
    public static string Html(Business now, WhatIf? change, SeasonResult nowResult, SeasonResult? thenResult, Outlook outlook)
    {
        var money = now.Money;
        var rows = new StringBuilder();
        Row($"{now.Name}", nowResult, outlook.Now);

        if (change != null && thenResult != null && outlook.Then != null)
        {
            Row(change.Say(now), thenResult, outlook.Then);
        }

        var weights = string.Join(" and ", outlook.Weights.Take(2).Select(w => Words.ShortName(w.Dial, now).ToLowerInvariant()));
        var cards = string.Concat(Dials.On(now).Select(d => (Dial: d, Known: now.Dials[d])).Select(c => $"<tr><td>{Safe(Words.Name(c.Dial, now))}</td><td class=n>{Safe(Words.Of(c.Dial, now))}</td><td>{SourceOf(c.Known, c.Dial, now)}</td></tr>"));
        var twists = string.Concat(now.Twists.Select(t => $"<tr><td>{Safe(new Change.OfDays(t, Basis.Chosen).Say(now))}</td><td class=n></td><td>{(t.IsGuess ? "Guess" : "You set it")}</td></tr>"));
        return $$"""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><title>{{Safe(now.Name)}}</title><style>
            @page { size: A4; margin: 13mm 15mm }
            body { font: 16pt/1.3 Helvetica, Arial, sans-serif; color: #2a1e1b; margin: 0 }
            h1 { font-size: 36pt; margin: 0 0 1mm } h2 { font-size: 19pt; margin: 7mm 0 2mm }
            p { margin: 0 0 1.5mm } table { width: 100%; border-collapse: collapse }
            td, th { text-align: left; padding: 1.1mm 2mm 1.1mm 0; border-bottom: .2mm solid #cfd8bb; vertical-align: top } th { font-weight: 600 }
            .n { text-align: right; padding-right: 5mm; white-space: nowrap } .small { font-size: 13pt; color: #5c4b45 } a { color: #2a1e1b }
            </style></head><body>
            <h1>{{Safe(now.Name)}}</h1>
            <p>{{(now.Town.Length > 0 ? $"{Safe(now.Town)}. " : "")}}Open {{Words.Date(now.From)}} to {{Words.Date(now.To)}}, {{Words.Days(now.OpenOn)}}, {{Words.Clock(now.Opens)}} to {{Words.Clock(now.Closes)}}.</p>
            <h2>What is left after all costs and taxes</h2>
            <table><tr><th></th><th class=n>A bad {{now.Period}}</th><th class=n>A middling one</th><th class=n>A good one</th><th class=n>Loses money</th><th class=n>Lost customers</th></tr>{{rows}}</table>
            <p class=small>From {{outlook.Now.Seasons}} simulated {{now.Period}}s with other weather, other people and other values of every guess. One in ten was worse than the bad one, and one in ten better than the good one.{{(weights.Length > 0 ? $" It depends most on {Safe(weights)}." : "")}}</p>
            <h2>What the result is based on</h2>
            <table>{{cards}}{{twists}}<tr><td>Weather</td><td class=n></td><td>{{LinkTo(now.Climate.Note, now.Climate.Link, now.Climate.Basis == Basis.Guess ? "Guess" : "Public source")}}</td></tr></table>
            <p class=small style="margin-top:3mm">Made with What If. It is a thinking tool, not financial advice.</p>
            </body></html>
            """;

        void Row(string name, SeasonResult result, Spread spread) =>
            rows.Append(CultureInfo.InvariantCulture, $"<tr><td>{Safe(name)}</td><td class=n>{Safe(money.Round(spread.Low))}</td><td class=n>{Safe(money.Round(spread.Middle))}</td><td class=n>{Safe(money.Round(spread.High))}</td><td class=n>{spread.Losing} of {spread.Seasons}</td><td class=n>{Words.Number(result.Lost)}</td></tr>");
    }

    private static string SourceOf(Assumption known, Dial dial, Business b) => known.Basis switch
    {
        Basis.Said => $"You said it{(known.Note.Length > 0 ? $": “{Safe(known.Note)}”" : "")}",
        Basis.Chosen => "You set it",
        Basis.Public => LinkTo(known.Note, known.Link, "Public source"),
        _ => known.Low < known.High ? $"Guess, {Safe(Words.Of(dial, b, known.Low))} to {Safe(Words.Of(dial, b, known.High))}" : "Guess",
    };

    private static string LinkTo(string note, string link, string kind) => link.StartsWith("https://", StringComparison.Ordinal) ? $"{kind}: <a href=\"{Safe(link)}\">{Safe(note)}</a>" : $"{kind}{(note.Length > 0 ? $": {Safe(note)}" : "")}";

    // Names and quotes were written by somebody
    private static string Safe(string text) => System.Net.WebUtility.HtmlEncode(text);
}
