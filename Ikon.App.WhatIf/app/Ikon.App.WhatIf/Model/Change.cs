public enum How
{
    Set,
    Add,
    Times,
}

/// <summary>One thing that is different in a what-if.</summary>
/// <param name="Basis">Whether the person said how much, or it is a guess.</param>
[JsonDerivedType(typeof(Change.OfDial), "dial")]
[JsonDerivedType(typeof(Change.OfDays), "days")]
[JsonDerivedType(typeof(Change.OfHours), "hours")]
[JsonDerivedType(typeof(Change.OfSeason), "season")]
[JsonDerivedType(typeof(Change.OfWeek), "week")]
public abstract record Change(Basis Basis)
{
    public sealed record OfDial(Dial Dial, How How, double Amount, Basis Basis) : Change(Basis);

    public sealed record OfDays(Twist Twist, Basis Basis) : Change(Basis);

    public sealed record OfHours(int Opens, int Closes, Basis Basis) : Change(Basis);

    public sealed record OfSeason(DateOnly From, DateOnly To, Basis Basis) : Change(Basis);

    public sealed record OfWeek(IReadOnlyList<bool> OpenOn, Basis Basis) : Change(Basis);

    private Assumption Decided => new(0, 0, 0, Basis == Basis.Guess ? Basis.Guess : Basis.Chosen);

    public Business Apply(Business b)
    {
        switch (this)
        {
            case OfDial c:
                var before = b[c.Dial];
                var known = b.Dials.GetValueOrDefault(c.Dial);

                // A quarter fewer of a guessed number is still a guess, and just as unsure
                var isStillGuess = known?.Basis == Basis.Guess && c.How != How.Set;
                var value = Moved(before);
                var changed = isStillGuess ? Assumption.Guess(value, Moved(known!.Low), Moved(known.High)) : new Assumption(value, value, value, Basis == Basis.Guess ? Basis.Guess : Basis.Chosen);
                var after = b.With(c.Dial, changed);

                // A person who is added gets a wage. When fewer people work than there are owners, the number of owners goes down with them
                return c.Dial == Dial.Staff && after[Dial.Owners] > after[Dial.Staff] ? after.With(Dial.Owners, new Assumption(value, value, value, Basis.Chosen)) : after;

                double Moved(double from) => Dials.Allowed(c.Dial, b.Mode, c.How switch { How.Add => from + c.Amount, How.Times => from * c.Amount, _ => c.Amount }) ?? from;
            case OfDays c:
                return b with { Twists = [.. b.Twists, c.Twist with { IsGuess = Basis == Basis.Guess }] };
            case OfHours c:
                return b with { Opens = c.Opens, Closes = c.Closes, Hours = Decided };
            case OfSeason c:
                return b with { From = c.From, To = c.To, Season = Decided };
            case OfWeek c:
                return b with { OpenOn = c.OpenOn };
            default:
                return b;
        }
    }

    /// <summary>The change in a few words, such as "Price €3.50 → €5".</summary>
    public string Say(Business before)
    {
        var after = Apply(before);

        switch (this)
        {
            case OfDial { Dial: Dial.Staff } when after[Dial.Staff] - before[Dial.Staff] is 1 or -1:
                return after[Dial.Staff] > before[Dial.Staff] ? "One more person" : "One person fewer";
            case OfDial { Dial: Dial.Visitors, How: How.Times } c:
                return $"{Words.Number(Math.Round(Math.Abs(c.Amount - 1) * 100))}% {(c.Amount < 1 ? "fewer" : "more")} {(before.Mode == Mode.Orders ? "orders" : "people")}";
            case OfDial c:
                return $"{Words.ShortName(c.Dial, before)} {Words.Of(c.Dial, before)} → {Words.Of(c.Dial, after)}";
            case OfDays { Twist: var t }:
                var when = Words.Span(t, before.From, before.To);
                var isSnow = t.Kind is TwistKind.Rain or TwistKind.Dry && before.Climate.IsSnowy(t.From, t.To);
                return t.Kind switch
                {
                    TwistKind.Rain => $"{(isSnow ? "Snow" : "Rain")} {when}",
                    TwistKind.Dry => $"No {(isSnow ? "snow" : "rain")} {when}",
                    TwistKind.Warm => $"{Words.Number(t.Factor)}° warmer {when}",
                    TwistKind.Cold => $"{Words.Number(t.Factor)}° colder {when}",
                    TwistKind.Closed => $"Closed {when}",
                    _ => $"{Words.Number(Math.Abs(t.Factor - 1) * 100)}% {(t.Factor < 1 ? "fewer" : "more")} people {when}",
                };
            case OfHours:
                return $"Open {Words.Clock(after.Opens)} to {Words.Clock(after.Closes)}";
            case OfSeason:
                return $"Open {Words.Date(after.From)} to {Words.Date(after.To)}";
            default:
                return $"Open {Words.Days(after.OpenOn)}";
        }
    }
}

/// <summary>A question, turned into changes.</summary>
public sealed record WhatIf(IReadOnlyList<Change> Changes)
{
    public const int MostChanges = 5;

    public Business Apply(Business now) => Changes.Aggregate(now, (b, change) => change.Apply(b));

    public string Say(Business now)
    {
        var parts = new List<string>();

        foreach (var change in Changes)
        {
            parts.Add(change.Basis == Basis.Guess ? $"{change.Say(now)} (guess)" : change.Say(now));
            now = change.Apply(now);
        }

        return string.Join(", ", parts);
    }

    /// <summary>Puts a dial somewhere, in place of what the question did to it before.</summary>
    public WhatIf Turn(Dial dial, double value) => this with { Changes = [.. Changes.Where(c => c is not Change.OfDial d || d.Dial != dial), new Change.OfDial(dial, How.Set, value, Basis.Said)] };
}
