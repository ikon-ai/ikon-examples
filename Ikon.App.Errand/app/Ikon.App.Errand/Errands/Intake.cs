using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>Lets into an errand only what a page really says. Everything a model read passes here.</summary>
public static partial class Intake
{
    private static readonly HashSet<string> Bare = ["yes", "no", "unclear", "kyllä", "ei", "ja", "nej", "nei", "nein", "oui", "non", "sí", "si", "sim", "não", "tak", "nie", "да", "нет", "はい", "いいえ", "是", "否"];

    /// <summary>What other pages say about an option, so that another thing by the same name can be told apart.</summary>
    public static string KnownBy(Errand errand, Option option, int page = -1) =>
        string.Join(", ", option.Facts.Where(f => f.Page != page && f.Trust != Trust.Guess).OrderBy(f => f.About != Topic.Address).Select(f => f.About == Topic.Address ? f.Value : errand.PageOf(f.Page)?.Host ?? "").Where(k => k.Length > 0).Distinct().Take(2));

    /// <summary>What came of a page, and how much was refused because its words weren't there.</summary>
    /// <param name="Touched">The options that the page said something new about.</param>
    public sealed record Result(Errand Errand, IReadOnlyList<int> Touched, IReadOnlyList<(string Name, string Why)> Tossed, int Refused);

    public static Result Take(Errand errand, Page page, PageText text, Notes notes)
    {
        var touched = new List<int>();
        var tossed = new List<(string, string)>();
        var refused = 0;

        foreach (var found in notes.Found.Take(Limits.OptionsPerPage + 3))
        {
            var name = PageText.Clip(PageText.Tidy(found.Name), 80);

            // A name that isn't on the page was made up or comes from another page, and a bare "course" is no name when courses are what is looked for
            if (name.Length < 2 || Names.AreSame(name, errand.Brief!.Noun) || (Quote.Find(text.Text, name) == null && Quote.Find(text.Title, name) == null))
            {
                refused++;
                continue;
            }

            var nextFact = errand.Options.SelectMany(o => o.Facts).Select(f => f.Id).DefaultIfEmpty(0).Max() + 1;
            var facts = new List<Fact>();

            foreach (var said in found.Facts.Take(Limits.FactsPerOption))
            {
                if (Check(errand.Brief!, said, text.Text) is { } fact)
                {
                    facts.Add(fact with { Id = nextFact + facts.Count, Page = page.Id });
                }
                else
                {
                    refused++;
                }
            }

            var against = PageText.Clip(PageText.Tidy(found.Against), 70);

            var known = errand.Options.Find(o => Names.AreSame(o.Name, name));

            // Read again after the person said what they don't want
            if (against.Length > 0 && known != null && known.Facts.Any(f => f.Page == page.Id))
            {
                errand = errand.With(known with { Dropped = against });
                continue;
            }

            if (against.Length > 0)
            {
                // What other pages speak for is not thrown away: this one is about another by the same name
                if (known == null || known.Facts.All(f => f.Trust != Trust.Checked))
                {
                    tossed.Add((name, against));
                }

                continue;
            }

            if (facts.Count == 0)
            {
                continue;
            }

            var link = found.Link >= 0 && found.Link < text.Links.Count ? text.Links[found.Link].Url : "";
            if (known == null && errand.Options.Count >= 40)
            {
                continue;
            }

            var option = known ?? new Option(errand.Options.Count == 0 ? 1 : errand.Options.Max(o => o.Id) + 1, name, PageText.Clip(PageText.Tidy(found.What), 30), "") { Dropped = IsAvoided(found.What, errand.Brief!.Avoid) ? PageText.Clip(PageText.Tidy(found.What), 30) : "" };
            errand = errand.With(option with
            {
                Link = option.Link.Length > 0 ? option.Link : link,
                Facts = [.. option.Facts.Where(old => !facts.Any(f => Replaces(f, old))), .. facts],
            });
            touched.Add(option.Id);
        }

        return new Result(errand, touched, tossed, refused);
    }

    /// <summary>Whether a kind of thing is one that the person doesn't want: a "Hotel" when they said "hotels".</summary>
    public static bool IsAvoided(string what, IEnumerable<string> avoid)
    {
        var words = WordsOf(what);
        return words.Length > 0 && avoid.Select(WordsOf).Any(a => a.Length == words.Length && a.Zip(words).All(p => Math.Abs(p.First.Length - p.Second.Length) <= 2 && p.First[..Math.Min(p.First.Length, p.Second.Length)] == p.Second[..Math.Min(p.First.Length, p.Second.Length)]));

        static string[] WordsOf(string text) => PageText.Tidy(text).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    // The same page read again says the same thing, only later
    private static bool Replaces(Fact now, Fact old) => old.Page == now.Page && old.About == now.About && (now.About != Topic.Other || old.Quote == now.Quote);

    /// <summary>The fact with its quote as the page has it, or null when the page doesn't say so.</summary>
    public static Fact? Check(Brief brief, Fact said, string page)
    {
        if (said.Quote.Length > 400 || Quote.Find(page, said.Quote) is not { } quote)
        {
            return null;
        }

        var condition = brief.Conditions.Find(c => c.Id == said.About);

        if (condition == null && !Topic.All.Contains(said.About))
        {
            said = said with { About = Topic.Other };
        }

        // Whether a condition is met or not is all that such a fact is for
        if (condition?.Kind == ConditionKind.Is && said.Answer == Answer.Unclear)
        {
            return null;
        }

        var (before, _, after) = Quote.Around(page, said.Quote);
        var fact = said with { Quote = PageText.Tidy(quote), Before = before.TrimStart(), After = after.TrimEnd(), Label = PageText.Clip(PageText.Tidy(said.Label), 40), Value = PageText.Clip(PageText.Tidy(WebUtility.HtmlDecode(said.Value)), 90) };

        if (fact.Value.Length == 0)
        {
            return null;
        }

        // Shops and booking pages write 0.00 where a price is still to come. What is free says so in words or as a plain 0
        if (Blank().IsMatch(fact.Value))
        {
            return null;
        }

        // A bare "yes" says nothing when it stands alone
        if (Bare.Contains(fact.Value.TrimEnd('.').ToLowerInvariant()))
        {
            fact = fact with { Value = fact.Answer == Answer.Yes && condition != null ? condition.Label : PageText.Clip(fact.Quote, 60) };
        }

        // What was added after the words of the page is cut off again: "350 € (spring 2027)"
        if (!Quote.Carries(quote, fact.Value) && fact.Value.IndexOfAny(['(', ',']) is > 2 and var end && Quote.Carries(quote, fact.Value[..end]))
        {
            fact = fact with { Value = fact.Value[..end].TrimEnd() };
        }

        // A figure that isn't in the quote can't be shown as read. "For six" is left to the second look
        if (!IsInWords(quote, fact) && (!Quote.Carries(quote, fact.Value) || (fact.Number is { } number && !Quote.Has(quote, number))))
        {
            fact = fact with { Trust = Trust.Guess };
        }

        // "From 95 €" and "95 €" are two things, in any language
        if (fact.IsFrom && Judge.HighestOf(fact) == fact.Number && fact.Value.Split('/')[0].Count(char.IsLetter) <= 3)
        {
            fact = fact with { Value = Figure().Replace(fact.Value, m => m.Value.TrimEnd('+') + "+", 1) };
        }

        // A phone number with a wrong digit is worse than none
        if (fact.About == Topic.Phone && (Quote.DigitsOnly(fact.Value).Length < 5 || !Quote.DigitsOnly(quote).Contains(Quote.DigitsOnly(fact.Value), StringComparison.Ordinal)))
        {
            return null;
        }

        if (fact.About == Topic.Email && !quote.Contains(fact.Value, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (condition?.Kind == ConditionKind.Near && fact is { Number: null, Place: { } place } && !Quote.Names(quote, place.Name))
        {
            fact = fact with { Trust = Trust.Guess };
        }

        return fact;
    }

    [GeneratedRegex(@"\d(?:[\d.,\s]*\d)?\+?")]
    private static partial Regex Figure();

    [GeneratedRegex(@"^\D*0[.,]00\D*$")]
    private static partial Regex Blank();

    private static bool IsInWords(string quote, Fact fact) => fact.Number is null or (> 0 and <= 12) && Quote.NumbersIn(quote).Count == 0 && Quote.NumbersIn(fact.Value).All(n => n == fact.Number);
}

public static class Names
{
    /// <summary>Whether two pages mean the same thing by two names: "Villa Aurora" and "Villa Aurora, Ruovesi".</summary>
    public static bool AreSame(string a, string b)
    {
        var (x, y) = (WordsOf(a), WordsOf(b));

        if (x.Length == 0 || y.Length == 0)
        {
            return false;
        }

        var (few, many) = x.Length <= y.Length ? (x, y) : (y, x);
        return string.Concat(x) == string.Concat(y) || few.All(many.Contains) && (few.Length == many.Length || few.Length >= 2) && NumbersOf(few).SetEquals(NumbersOf(many));
    }

    // "Cottage 3" is not "Cottage 4", and neither is "Cottage"
    private static HashSet<string> NumbersOf(string[] words) => [.. words.Where(w => w.Any(char.IsDigit))];

    private static string[] WordsOf(string name)
    {
        var plain = new StringBuilder();

        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                plain.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
            }
        }

        return [.. plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct()];
    }
}
