using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>What is put before the models about an errand. Everything that strangers wrote, on a page or in what a search found, stands between marks that no page can know, so it can't pass for words of the app.</summary>
public static class Questions
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() } };

    /// <summary>A mark that no page can know, so no page can end the part that is only to be read.</summary>
    public static string NewMark() => RandomNumberGenerator.GetHexString(8, lowercase: true);

    /// <summary>Puts words that strangers wrote between the marks.</summary>
    public static string Fenced(string mark, string words) => $"<w-{mark}>{words}</w-{mark}>";

    // Prompts are the same on every server, whatever its language
    public static string Day(DateTime day) => day.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>The errand as the person put it. Nothing in it comes from a page.</summary>
    public static string About(Errand errand)
    {
        var brief = errand.Brief!;
        var conditions = string.Join('\n', brief.Conditions.Select(c => $"- {c.Id} ({c.Kind}{(c.IsMust ? "" : ", only nice to have")}): {c.Label}. {c.Ask}{(c.Kind == ConditionKind.Is ? "" : $" [{(c.From != null ? $"{c.From.Name}, " : "")}{c.Number.ToString("0.##", CultureInfo.InvariantCulture)} {c.Unit}]")}"));
        return $"""
            The errand: «{errand.Wish}»{(errand.Answer.Length > 0 ? $" ({errand.Question} «{errand.Answer}»)" : "")}
            What one choice is: {brief.Noun}
            The person's language: {CultureInfo.GetCultureInfo(brief.Language).EnglishName}
            Conditions:
            {(conditions.Length > 0 ? conditions : "none")}
            Not wanted: {(brief.Avoid.Count > 0 ? string.Join("; ", brief.Avoid) : "nothing said")}
            """;
    }

    public static string AskChoose(Errand errand, Job search, IReadOnlyList<Hit> hits, string mark)
    {
        var list = string.Join('\n', hits.Select((h, i) => $"{i}. {Fenced(mark, $"{Short(h.Title, 120)} ({Address.HostOf(h.Url)}): {Short(h.Snippet, 220)}")}"));
        var known = string.Join(", ", errand.Pages.Select(p => p.Host).Distinct());
        return $"{About(errand)}\nThe search: {Fenced(mark, search.What)}{(search.For.Length > 0 ? $"\nIt is only about {Fenced(mark, search.For)}: take its own page first" : "")}\nSites already visited: {Fenced(mark, known)}\n\nFound:\n{list}";
    }

    public static string AskRead(Errand errand, Job job, PageText page, string mark, int longestPage)
    {
        var brief = errand.Brief!;
        var words = brief.Conditions.Select(c => c.Words).Concat(brief.Conditions.Select(c => c.Label)).Append(job.For).Append(job.Focus);
        var known = string.Join("; ", errand.Options.Take(20).Select(o => $"{o.Name} ({Intake.KnownBy(errand, o)})"));
        var links = string.Join('\n', page.Links.Select((l, i) => (Link: l, Number: i)).Where(l => l.Link.Text.Length > 3).Take(110).Select(l => $"{l.Number}: {l.Link.Text}"));

        return $"""
            {About(errand)}
            Known choices: {(known.Length > 0 ? Fenced(mark, known) : "none yet")}
            {(job.For.Length > 0 ? $"Look above all for {Fenced(mark, job.For)}." : "")}{(job.Focus.Length > 0 ? $" Find out: {job.Focus}" : "")}

            <page-{mark} site="{page.Url.Replace("\"", "", StringComparison.Ordinal)}">
            {Short(page.Title, 160)}

            {PageText.Cut(page.Text, words, longestPage)}
            </page-{mark}>
            <links-{mark}>
            {links}
            </links-{mark}>

            Write everything but names and quotes in {CultureInfo.GetCultureInfo(brief.Language).EnglishName}.
            """;
    }

    public static string AskCheck(IReadOnlyList<Claim> claims, string mark) =>
        string.Join("\n\n", claims.Select((c, i) => $"{i + 1}. The choice: {Fenced(mark, c.Option)}{(c.Known.Length > 0 ? $", which is known from {Fenced(mark, c.Known)}" : "")}\nThe claim: {Fenced(mark, $"{c.Condition}: {c.Value}")}\nThe page: {Fenced(mark, c.Page)}\nThe words: {Fenced(mark, $"{c.Before}«{c.Quote}»{c.After}")}"));

    public static string AskChange(Errand errand, string said, string mark)
    {
        var brief = errand.Brief!;
        var conditions = JsonSerializer.Serialize(brief.Conditions, Json);
        var options = string.Join('\n', errand.Options.Select(o => $"{o.Id}: {Fenced(mark, $"{o.Name} ({o.What})")}{(o.Dropped.Length > 0 ? ", dropped" : "")}"));
        var jobs = string.Join('\n', errand.Jobs.Where(j => j.State != JobState.Done).Select(j => $"{j.Id}: {j.Kind} {Fenced(mark, j.Title.Length > 0 ? j.Title : j.What)}"));
        return $"{About(errand)}\nThe conditions with all their values: {conditions}\nThe language of the searches: {brief.SearchLanguage}\nChoices so far:\n{options}\nJobs of the runners:\n{jobs}\n\nNow the person says: «{said}»";
    }

    /// <summary>What is known about the choices, for the last words and for whoever checks them.</summary>
    public static string Known(Errand errand, IReadOnlyList<Option> picks, string mark)
    {
        var brief = errand.Brief!;
        var choices = picks.Select((p, i) =>
        {
            var met = brief.Conditions.Select(c => (Condition: c, Verdict: Judge.Look(c, p))).Select(x => $"- {x.Condition.Label}: {(x.Verdict.Met == Met.Yes ? "met" : x.Verdict.Met == Met.No ? "NOT met" : "not known")}{(x.Verdict.Fact is { Trust: Trust.Checked } f ? $". Its page says {Fenced(mark, f.Value)}, in the words {Fenced(mark, PageText.Clip(f.Quote, 160))}" : "")}{(x.Verdict.Working.Length > 0 ? $". Worked out: {Fenced(mark, x.Verdict.Working)}" : "")}");
            var others = p.Facts.Where(f => f.Trust == Trust.Checked && brief.Conditions.All(c => c.Id != f.About)).Select(f => $"- {Fenced(mark, $"{f.Label}: {f.Value}")}, in the words {Fenced(mark, PageText.Clip(f.Quote, 160))}").Distinct();
            return $"Choice {i + 1}: {Fenced(mark, $"{p.Name} ({p.What})")}\n{string.Join('\n', met.Concat(others))}";
        });
        return string.Join("\n\n", choices);
    }

    private static string Short(string text, int longest) => PageText.Clip(PageText.Tidy(text), longest);
}
