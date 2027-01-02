using System.Collections.Immutable;
using System.Globalization;

public enum Met
{
    CantTell,
    Yes,
    No,
}

/// <summary>Whether an option meets a condition.</summary>
/// <param name="Fact">The fact that says so, or null when there is none.</param>
/// <param name="Working">How it was worked out, when the fact's number is not the one that counts: "120 € × 2 = 240 €".</param>
public sealed record Verdict(Met Met, Fact? Fact, string Working = "");

/// <summary>Decides from the facts alone what is met and which options are best. No model has a say here.</summary>
public static class Judge
{
    private static readonly string[] RangeMarks = ["-", "–", "—", "~", "～", " to ", " bis ", " à "];

    // Roads are longer than straight lines, and a trip is slow at both ends
    private const double RoadPerLine = 1.25;
    private const double MinutesPerKilometre = 0.75;
    private const double MinutesAtEnds = 6;

    // A distance from the names of two places is only an estimate, so what is close to the limit stays open
    private const double SurelyWithin = 0.9;
    private const double SurelyBeyond = 1.4;

    public static Verdict Look(Condition condition, Option option)
    {
        var facts = option.Facts.Where(f => IsAbout(f, condition) && f.Trust != Trust.Guess).OrderByDescending(f => f.Trust == Trust.Checked).ThenByDescending(f => f.Id).ToList();
        var guess = option.Facts.LastOrDefault(f => IsAbout(f, condition) && f.Trust == Trust.Guess);

        if (facts.Count == 0)
        {
            return new Verdict(Met.CantTell, guess);
        }

        return condition.Kind switch
        {
            ConditionKind.Is => LookAtAnswer(facts),
            ConditionKind.Near => LookAtPlace(condition, facts),
            _ => LookAtNumber(condition, facts),
        };
    }

    // A price that was written down only as a price still counts against a limit
    private static bool IsAbout(Fact fact, Condition condition) => fact.About == condition.Id || (fact is { About: Topic.Price, Number: not null } && condition.Kind == ConditionKind.AtMost && Units.AreSame(fact.Unit, condition.Unit));

    private static Verdict LookAtAnswer(List<Fact> facts)
    {
        var clear = facts.Where(f => f.Answer != Answer.Unclear).ToList();

        if (clear.Count == 0)
        {
            return new Verdict(Met.CantTell, facts[0]);
        }

        // Two pages that say opposite things leave it open
        return clear.Any(f => f.Answer != clear[0].Answer) ? new Verdict(Met.CantTell, clear[0]) : new Verdict(clear[0].Answer == Answer.Yes ? Met.Yes : Met.No, clear[0]);
    }

    private static Verdict LookAtNumber(Condition condition, List<Fact> facts)
    {
        // What is said about the whole errand counts more than a price per night or person
        foreach (var fact in facts.Where(f => f.Number != null).OrderBy(f => f.Per.Length > 0).ThenBy(f => f.IsFrom))
        {
            if (!Units.AreSame(fact.Unit, condition.Unit) || FactorOf(condition, fact) is not { } factor)
            {
                continue;
            }

            // Of "1 to 4 guests" the most counts when it is asked whether there is room enough
            var number = condition.Kind == ConditionKind.AtLeast ? HighestOf(fact) : fact.Number!.Value;
            var total = number * factor;
            var working = factor == 1 ? "" : $"{Say(number)} × {Say(factor)} = {Say(total)} {Units.Sign(condition.Unit)}";
            var isWithin = condition.Kind == ConditionKind.AtMost ? total <= condition.Number : total >= condition.Number;

            // "From 95 €" may be more on the day, unless the highest is known too. That it is too much already is certain
            var isOpen = condition.Kind == ConditionKind.AtMost && isWithin && ((fact.IsFrom && HighestOf(fact) == number) || HighestOf(fact) * factor > condition.Number);
            return new Verdict(isOpen ? Met.CantTell : isWithin ? Met.Yes : Met.No, fact, working);
        }

        return new Verdict(Met.CantTell, facts[0]);
    }

    public static double HighestOf(Fact fact) => RangeMarks.Any(m => fact.Value.Contains(m, StringComparison.Ordinal)) ? Quote.NumbersIn(fact.Value).Append(fact.Number!.Value).Max() : fact.Number!.Value;

    private static double? FactorOf(Condition condition, Fact fact) =>
        fact.Per.Length == 0 ? 1 : (FactorFor(condition, fact.Per) ?? (fact.Per == "Day" ? FactorFor(condition, "Night") : null));

    private static double? FactorFor(Condition condition, string per) => condition.Times.FirstOrDefault(t => string.Equals(t.Per, per, StringComparison.OrdinalIgnoreCase))?.Factor;

    private static Verdict LookAtPlace(Condition condition, List<Fact> facts)
    {
        // What the page itself says about the way is better than an estimate
        foreach (var said in facts.Where(f => f.Number > 0))
        {
            var (unit, wanted, length) = (Units.Plain(said.Unit), Units.Plain(condition.Unit), said.Number!.Value);

            if (unit == wanted || (unit == "h" && wanted == "min"))
            {
                return new Verdict((unit == "h" ? length * 60 : length) <= condition.Number ? Met.Yes : Met.No, said);
            }

            if (unit == "km" && wanted == "min")
            {
                var drive = length * MinutesPerKilometre + MinutesAtEnds;
                return new Verdict(IsWithin(drive, condition.Number), said, $"{Say(length)} km ≈ {SayMinutes(drive)}");
            }
        }

        if (condition.From is not { } from || facts.FirstOrDefault(f => f.Place != null) is not { } fact)
        {
            return new Verdict(Met.CantTell, facts[0]);
        }

        var line = Kilometres(from, fact.Place!);
        var road = line * RoadPerLine;
        var minutes = road * MinutesPerKilometre + MinutesAtEnds;
        var isTime = Units.Plain(condition.Unit) != "km";
        var far = isTime ? minutes : line;
        var working = isTime ? $"≈ {Math.Round(road)} km, {SayMinutes(minutes)}" : $"≈ {Say(Math.Round(line, 1))} km";
        return new Verdict(IsWithin(far, condition.Number), fact, working);
    }

    private static Met IsWithin(double estimate, double limit) => estimate <= limit * SurelyWithin ? Met.Yes : estimate > limit * SurelyBeyond ? Met.No : Met.CantTell;

    public static double Kilometres(Spot a, Spot b)
    {
        const double Radius = 6371;
        var (lat, lon) = (Rad(b.Lat - a.Lat), Rad(b.Lon - a.Lon));
        var h = Math.Pow(Math.Sin(lat / 2), 2) + Math.Cos(Rad(a.Lat)) * Math.Cos(Rad(b.Lat)) * Math.Pow(Math.Sin(lon / 2), 2);
        return 2 * Radius * Math.Asin(Math.Sqrt(h));

        static double Rad(double degrees) => degrees * Math.PI / 180;
    }

    /// <summary>A time of an hour or more is rounded to 15 minutes, as the estimate is no more exact than that. A shorter one is rounded to 5.</summary>
    private static string SayMinutes(double minutes)
    {
        var rounded = minutes < 60 ? (int)Math.Round(minutes / 5) * 5 : (int)Math.Round(minutes / 15) * 15;
        return rounded < 60 ? $"{rounded} min" : rounded % 60 == 0 ? $"{rounded / 60} h" : $"{rounded / 60} h {rounded % 60} min";
    }

    private static string Say(double number) => number.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Why a condition isn't met, in a few words of any language.</summary>
    public static string Say(Condition condition, Verdict verdict) =>
        condition.Kind == ConditionKind.Is ? $"✗ {condition.Label}" : verdict.Working.Length > 0 ? verdict.Working : verdict.Fact?.Value ?? condition.Label;

    // ---------- the best ----------

    /// <summary>The first thing that rules an option out, or null.</summary>
    public static (Condition Condition, Verdict Verdict)? Against(Brief brief, Option option)
    {
        foreach (var condition in brief.Conditions.Where(c => c.IsMust))
        {
            if (Look(condition, option) is { Met: Met.No } verdict)
            {
                return (condition, verdict);
            }
        }

        return null;
    }

    /// <summary>The options that are left, the best first. When too few meet what they must, the closest ones follow.</summary>
    public static ImmutableList<Option> Pick(Errand errand)
    {
        if (errand.Brief is not { } brief)
        {
            return [];
        }

        return
        [
            .. errand.Options
                .Where(o => o.Dropped.Length == 0 && o.Facts.Any(f => f.Trust != Trust.Guess))
                .OrderByDescending(o => ScoreOf(brief, o))
                .ThenBy(o => o.Id)
                .Take(brief.Wants),
        ];
    }

    private static double ScoreOf(Brief brief, Option option)
    {
        var score = Math.Min(1.5, option.Facts.Count(f => f.Trust == Trust.Checked) * 0.15) + (option.Link.Length > 0 ? 0.3 : 0);

        foreach (var condition in brief.Conditions)
        {
            score += Look(condition, option).Met switch
            {
                Met.Yes => condition.IsMust ? 4 : 1.5,
                Met.No => condition.IsMust ? -20 : -1,
                _ => 0,
            };
        }

        return score;
    }
}

/// <summary>Brings the ways to write a unit together.</summary>
public static class Units
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["€"] = "eur", ["euro"] = "eur", ["euros"] = "eur", ["euroa"] = "eur", ["$"] = "usd", ["us$"] = "usd", ["dollar"] = "usd", ["dollars"] = "usd", ["£"] = "gbp", ["pound"] = "gbp", ["pounds"] = "gbp", ["¥"] = "jpy", ["kr"] = "sek",
        ["person"] = "people", ["persons"] = "people", ["guests"] = "people", ["hlö"] = "people", ["henkilöä"] = "people", ["m²"] = "m2", ["sqm"] = "m2", ["neliötä"] = "m2",
        ["minutes"] = "min", ["minute"] = "min", ["mins"] = "min", ["hours"] = "h", ["hour"] = "h", ["tuntia"] = "h", ["kilometres"] = "km", ["kilometers"] = "km", ["star"] = "stars", ["tähteä"] = "stars",
    };

    private static readonly Dictionary<string, string> Signs = new() { ["eur"] = "€", ["usd"] = "$", ["gbp"] = "£", ["people"] = "", ["m2"] = "m²" };

    public static string Plain(string unit) => Known.GetValueOrDefault(unit.Trim(), unit.Trim().ToLowerInvariant());

    public static bool AreSame(string a, string b) => Plain(a) == Plain(b);

    public static string Sign(string unit) => Signs.GetValueOrDefault(Plain(unit), unit);
}
