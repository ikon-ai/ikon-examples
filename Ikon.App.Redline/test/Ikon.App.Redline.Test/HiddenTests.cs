/// <summary>The app's promise: no real change is hidden. A change is set aside only when code can show that nothing else changed.</summary>
public class HiddenTests
{
    private static IReadOnlyList<Change> Shown(Comparison compared)
    {
        var changes = Sheet.Changes(compared);
        var inChange = changes.SelectMany(c => c.Pairs).ToHashSet();

        // Whatever else a test looks at: a clause that is new or gone is always in a change
        Assert.All(compared.Pairs.Select((pair, index) => (pair, index)).Where(p => p.pair.Kind is PairKind.Added or PairKind.Removed or PairKind.Part), p => Assert.Contains(p.index, inChange));
        return changes;
    }

    private static bool Shows(IEnumerable<Change> changes, string gone, string come) =>
        changes.Any(c => c.Hunks.Any(h => h.Old.Contains(gone, StringComparison.Ordinal) && h.New.Contains(come, StringComparison.Ordinal)));

    private const string Frame = "1. Sale\n\n1.1 The Supplier sells the Goods to the Buyer.\n\n{0}\n\n2. End\n\n2.1 The last clause stays as it is.";

    private static Comparison Framed(string before, string after) => Some.Compared(string.Format(CultureInfo.InvariantCulture, Frame, before), string.Format(CultureInfo.InvariantCulture, Frame, after));

    [Theory]
    [InlineData("1.2 The Buyer pays on delivery.", "1.2 The Buyer pays on delivery.\n\n1.3 No refunds.", "", "No refunds.")]
    [InlineData("1.2 The Buyer pays on delivery.\n\n- Delivery by air freight", "1.2 The Buyer pays on delivery.", "Delivery by air freight", "")]
    [InlineData("Price 100", "Fee 200", "Price 100", "")]
    [InlineData("Exclusive", "", "Exclusive", "")]
    public void AShortClauseThatCameOrWentIsShown(string before, string after, string gone, string come)
    {
        var changes = Shown(Framed(before, after));
        Assert.True(Shows(changes, gone, come));
    }

    [Theory]
    [InlineData("30 Days", "60 Days", "30", "60")]
    [InlineData("24 Months", "12 Months", "24", "12")]
    [InlineData("2.5 million units", "1.5 million units", "2.5", "1.5")]
    [InlineData("2.5 % of the price for each week of delay", "5.0 % of the price for each week of delay", "2.5", "5.0")]
    [InlineData("(30) days after the invoice date the price is due.", "(60) days after the invoice date the price is due.", "30", "60")]
    [InlineData("Clause 8 survives termination.", "Clause 7 survives termination.", "8", "7")]
    [InlineData("1.5 Widgets of type A", "2.5 Widgets of type A", "1.5", "2.5")]
    public void AFigureAtTheBeginningOfAParagraphIsNoClauseNumber(string before, string after, string gone, string come)
    {
        var compared = Framed(before, after);
        Assert.DoesNotContain(compared.Pairs, p => p.Kind == PairKind.Renumbered);
        Assert.True(Shows(Shown(compared), gone, come));
    }

    [Fact]
    public void APriceInATableIsNoClauseNumberAlsoWhenItIsTheLastLine()
    {
        var compared = Framed("Bearing A\n\n10.50\n\nBearing B\n\n12.75", "Bearing A\n\n20.50\n\nBearing B\n\n12.75");
        Assert.DoesNotContain(compared.Pairs, p => p.Kind == PairKind.Renumbered);
        Assert.True(Shows(Shown(compared), "10.50", "20.50"));

        var last = Some.Compared("1. Prices\n\nBearing A\n\n10.50\n\nBearing B\n\n12.75", "1. Prices\n\nBearing A\n\n10.50\n\nBearing B\n\n13.75");
        Assert.True(Shows(Shown(last), "12.75", "13.75"));
    }

    [Fact]
    public void AWordLikePartyIsNoNumberedPart()
    {
        var units = Clauses.Of(["7. Payment", "7.1 Each party pays its own costs.", "Party A shall pay the fee.", "7.2 The fee is due on signing."]);
        Assert.Equal(["7", "7.1", "7.1", "7.2"], units.Select(u => u.Label));
        Assert.Equal("Party A shall pay the fee.", units[2].Text);
    }

    private const string Numbered = """
        1. Term

        1.1 This Agreement runs for three years from the start date.

        2. Delivery

        2.1 The Supplier shall deliver within the agreed time.

        3. Damages

        3.1 If a delivery is late, the Buyer may claim liquidated damages under clause 3.2.

        3.2 Liquidated damages are one per cent of the price for each week.

        3.3 Late payments bear interest of 3.2% a month until they are paid.

        4. Payment

        4.1 As set out in clause 4, the Buyer pays within 5 days.
        """;

    private static string With(string text, params (string Old, string New)[] swaps) => swaps.Aggregate(text, (now, swap) => now.Replace(swap.Old, swap.New, StringComparison.Ordinal));

    [Fact]
    public void ARateThatChangesAsAClauseNumberDidIsStillAChange()
    {
        // 3.2 becomes 3.3, and elsewhere a rate of 3.2% becomes 3.3%
        var after = With(Numbered, ("3.3 Late", "3.4 Late"), ("3.2 Liquidated", "3.3 Liquidated"), ("3.2%", "3.3%"), ("clause 3.2", "clause 3.3"), ("3.1 If", "3.1 A new clause stands here now.\n\n3.2 If"));
        var compared = Some.Compared(Numbered, after);
        Assert.Equal(PairKind.Changed, compared.Old("3.3").Kind);
        Assert.True(Shows(Shown(compared), "3.2", "3.3"));

        // The pointer that was only renumbered is still set aside
        Assert.Equal(PairKind.Reference, compared.Old("3.1").Kind);
    }

    [Fact]
    public void ANumberOfDaysBesideAPointerIsStillAChange()
    {
        // A new part at the top moves every number by one: "clause 4, within 5 days" becomes "clause 5, within 6 days"
        var after = "1. Preamble\n\n1.1 A new opening clause stands here.\n\n" + With(Numbered, ("4.1 As set out in clause 4, the Buyer pays within 5 days", "5.1 As set out in clause 5, the Buyer pays within 6 days"), ("4. Payment", "5. Payment"),
            ("clause 3.2", "clause 4.2"), ("3.3 Late", "4.3 Late"), ("3.2 Liq", "4.2 Liq"), ("3.1 If", "4.1 If"), ("3. Damages", "4. Damages"), ("2.1 The", "3.1 The"), ("2. Delivery", "3. Delivery"), ("1.1 This", "2.1 This"), ("1. Term", "2. Term"));
        var compared = Some.Compared(Numbered, after);
        Assert.Equal(PairKind.Changed, compared.Old("4.1").Kind);
        Assert.True(Shows(Shown(compared), "5", "6"));
        Assert.Equal(PairKind.Reference, compared.Old("3.1").Kind);
    }

    [Fact]
    public void APointerWhoseClauseIsNowAnotherOneIsAChange()
    {
        // 3.2 becomes 3.3, and 3.1 still says "under clause 3.2"
        var compared = Some.Compared(Numbered, With(Numbered, ("3.3 Late", "3.4 Late"), ("3.2 Liquidated", "3.2 A wholly new clause about packaging stands here.\n\n3.3 Liquidated")));
        var change = Shown(compared).Single(c => c.OldLabel == "3.1");
        Assert.Equal(new Signal("pointer", "3.2", "3.3"), change.Signals.Single());
        Assert.False(compared.Old("3.1").IsQuiet);
    }

    [Fact]
    public void APointerIsSetAsideOnlyWhenTheClauseItNamesMovedThere()
    {
        // A paragraph without a number moves from under clause 3 to under clause 4. Clause 3 is still clause 3, so "clause 3" that became "clause 4" points elsewhere
        const string Before = "1. Scope\n\n1.1 Subject to clause 3, the Supplier delivers monthly.\n\n3. Audit\n\nThe Buyer may visit the plant of the Supplier once a year.\n\n4. Fees\n\n4.1 Fees are paid monthly in arrears by the Buyer.";
        const string After = "1. Scope\n\n1.1 Subject to clause 4, the Supplier delivers monthly.\n\n3. Audit\n\n4. Fees\n\nThe Buyer may visit the plant of the Supplier once a year.\n\n4.1 Fees are paid monthly in arrears by the Buyer.";
        var compared = Some.Compared(Before, After);
        Assert.Equal(PairKind.Changed, compared.Old("1.1").Kind);
        Assert.True(Shows(Shown(compared), "3", "4"));
    }

    private const string Lists = "7. Liability\n\n7.1 The Supplier is liable for:\n\n(a) direct loss;\n\n(b) loss of data.\n\n7.2 The Supplier is not liable for:\n\n(a) loss of profit.";

    [Fact]
    public void AnItemThatMovesUnderAnotherIntroductionIsAChange()
    {
        var compared = Some.Compared(Lists, "7. Liability\n\n7.1 The Supplier is liable for:\n\n(a) direct loss.\n\n7.2 The Supplier is not liable for:\n\n(a) loss of profit;\n\n(b) loss of data.");
        var changes = Shown(compared);
        var moved = changes.Single(c => c.Signals.Any(s => s.Kind == "under"));
        Assert.Equal(new Signal("under", "7.1", "7.2"), moved.Signals[0]);
        Assert.True(Shows([moved], "", "not"));
        Assert.DoesNotContain(compared.Pairs, p => p.IsQuiet && compared.Old[p.Old].Text.Contains("loss of data", StringComparison.Ordinal));

        // A list that moves as a whole keeps its introduction, and is set aside
        var whole = Some.Compared(Lists + "\n\n8. End\n\n8.1 The last clause stays.", "7. Liability\n\n7.1 The Supplier is not liable for:\n\n(a) loss of profit.\n\n7.2 The Supplier is liable for:\n\n(a) direct loss;\n\n(b) loss of data.\n\n8. End\n\n8.1 The last clause stays.");
        Assert.Empty(Sheet.Changes(whole));
    }

    [Fact]
    public void ACapitalThatMakesADefinedTermIsAChangeAndAnyOtherIsSetAsideUnderItsName()
    {
        const string Before = "1. Sale\n\n1.1 The Buyer pays for the services on time.\n\n1.2 The second clause moves later.\n\n1.3 The notice goes to the Buyer in writing.\n\n1.4 The fourth clause stays.";
        var defined = Some.Compared(Before, Before.Replace("the services", "the Services", StringComparison.Ordinal) + "\n\n1.5 \"Services\" means the work listed in Schedule 1.");
        Assert.Equal(new Signal("term", "services", "Services"), Shown(defined).Single(c => c.OldLabel == "1.1").Signals[0]);

        // "Notice" is defined nowhere. It moved as well, and the list says both
        var plain = Some.Compared(Before, "1. Sale\n\n1.1 The Buyer pays for the services on time.\n\n1.2 The Notice goes to the Buyer in writing.\n\n1.3 The fourth clause stays.\n\n1.4 The second clause moves later.");
        Assert.Empty(Sheet.Changes(plain));
        using var view = JsonDocument.Parse(Sheet.View(plain, [], "a", "b"));
        var quiet = view.RootElement.GetProperty("quiet").EnumerateArray().Select(q => (q.GetProperty("kind").GetString(), q.GetProperty("moved").GetBoolean(), q.GetProperty("oldLabel").GetString())).ToList();
        Assert.Contains(("capitals", false, "1.3"), quiet);
        Assert.Contains(("renumbered", true, "1.2"), quiet);
        Assert.DoesNotContain(quiet, q => q.Item1 == "moved" && !q.Item2);
    }

    [Fact]
    public void AJoinedClauseThatLostAWordBelongsToTheChange()
    {
        var compared = Some.Compared(
            "5. Work\n\n5.1 The Supplier carries out the work at the plant of the Buyer.\n\n5.2 The Supplier shall not subcontract any of the work.\n\n5.3 The last clause stays.",
            "5. Work\n\n5.1 The Supplier carries out the work at the plant of the Buyer. The Supplier shall subcontract any of the work.\n\n5.2 The last clause stays.");
        var change = Shown(compared).Single();
        var part = compared.Old("5.2");
        Assert.Equal((PairKind.Part, false, false), (part.Kind, part.IsQuiet, part.IsReal));
        Assert.Equal("not", compared.Old[part.Old].Text[part.Diff!.Removed.Single().Start..part.Diff.Removed.Single().End]);
        Assert.Contains(new Signal("notOut", "not", ""), change.Signals);

        // Its line carries the number of the change, and is drawn as a change
        using var view = JsonDocument.Parse(Sheet.View(compared, [change], "a", "b"));
        var row = view.RootElement.GetProperty("rows").EnumerateArray().Single(r => r[0].GetInt32() == part.Old);
        Assert.Equal((change.Id, 4), (row[2].GetInt32(), row[3].GetInt32()));
        Assert.DoesNotContain(view.RootElement.GetProperty("quiet").EnumerateArray(), q => q.GetProperty("oldLabel").GetString() == "5.2");
    }

    [Fact]
    public void TheMarksOfAJoinedClauseCountFromTheBeginningOfTheJoinedText()
    {
        var first = "6.1 " + string.Join(" ", Enumerable.Range(0, 300).Select(i => $"alpha{i}")) + ".";
        var second = "6.2 " + string.Join(" ", Enumerable.Range(0, 200).Select(i => $"beta{i}")) + " within 90 days.";
        var joined = first + " " + second[4..].Replace("within 90", "within 30", StringComparison.Ordinal);
        var compared = Some.Compared($"6. Long\n\n{first}\n\n{second}\n\n6.3 Stays.", $"6. Long\n\n{joined}\n\n6.2 Stays.");
        Assert.True(Shown(compared).Count == 1, string.Join(" | ", compared.Pairs.Select(p => $"{p.Old}:{p.New}:{p.Kind}")));
        var change = Shown(compared).Single();
        var gone = change.Ground.Diff!.Removed.Single();
        Assert.Equal("90", change.Ground.Old[gone.Start..gone.End]);
        Assert.Contains(Topic.Dates, change.Topics);
    }

    [Theory]
    [InlineData("The fee is 10 % of the price.", "The fee is 10% of the price.")]
    [InlineData("The Buyer and / or the Supplier may ask.", "The Buyer and/or the Supplier may ask.")]
    [InlineData("The fee is € 500 a month.", "The fee is €500 a month.")]
    public void WordsThatDifferOnlyInAGapAreTheSameWords(string before, string after)
    {
        var compared = Framed("1.2 " + before, "1.2 " + after);
        Assert.Empty(Sheet.Changes(compared));
        Assert.Equal(PairKind.Formatting, compared.Old("1.2").Kind);
    }

    [Fact]
    public void ANegationIsNeverTheSignThatIsLeftOut()
    {
        var change = Shown(Framed("1.2 The fee is 10 euros, 20 euros, 30 euros, 40 euros and 50 euros, and the Supplier may not assign.", "1.2 The fee is 11 euros, 21 euros, 31 euros, 41 euros and 51 euros, and the Supplier may assign.")).Single();
        Assert.Equal(new Signal("notOut", "not", ""), change.Signals[0]);
        Assert.Equal(new Signal("more", "2", ""), change.Signals[^1]);
        Assert.Equal(Signals.Most + 1, change.Signals.Count);
    }

    // What follows plants one change of each kind into many generated contracts, with clauses renumbered, moved and written differently around it, and asks that the planted change is always among those shown
    private sealed record Planted(string Before, string After, Func<IReadOnlyList<Change>, bool> IsShown);

    private static readonly string[] Nouns = ["bearings", "housings", "pallets", "drawings", "invoices", "samples", "tools", "gauges", "seals", "shafts", "rollers", "labels"];
    private static readonly string[] Verbs = ["deliver", "inspect", "replace", "store", "return", "insure", "pack", "test"];

    private static List<string> Contract(Random random, out int clauses)
    {
        var paragraphs = new List<string> { "1. Definitions", "1.1 \"Goods\" means the products listed in the order.", "1.2 \"Order\" means a written purchase order." };
        clauses = 0;

        for (var part = 2; part <= 5; part++)
        {
            paragraphs.Add($"{part}. {char.ToUpperInvariant(Nouns[part][0])}{Nouns[part][1..]}");

            for (var clause = 1; clause <= 4; clause++)
            {
                var (noun, verb) = (Nouns[random.Next(Nouns.Length)], Verbs[random.Next(Verbs.Length)]);
                paragraphs.Add($"{part}.{clause} The {(random.Next(2) == 0 ? "Supplier" : "Buyer")} shall {verb} the {noun} of lot q{part}x{clause} within {10 + random.Next(80)} days at depot d{random.Next(1000)}.");
                clauses++;
            }
        }

        return paragraphs;
    }

    /// <summary>What a harmless edit does to the new version: a new part at the top that moves every number by one, a clause moved within its part, or other quote marks and dashes.</summary>
    private static List<string> Noise(List<string> paragraphs, int kind)
    {
        var noisy = paragraphs.ToList();

        if (kind == 1)
        {
            // Every "n." and "n.m" at the beginning of a paragraph goes up by one, and a new first part comes
            noisy = [.. noisy.Select(p => Regex.Replace(p, @"^(\d+)(?=\.)", m => (int.Parse(m.Value, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture)))];
            noisy.InsertRange(0, ["1. Preamble", "1.1 The parties have agreed what follows in good faith."]);
        }
        else if (kind == 2)
        {
            var at = noisy.FindIndex(p => p.StartsWith("3.1 ", StringComparison.Ordinal));
            (noisy[at], noisy[at + 2]) = ("3.1 " + noisy[at + 2][4..], "3.3 " + noisy[at][4..]);
        }
        else if (kind == 3)
        {
            noisy = [.. noisy.Select(p => p.Replace("\"Goods\"", "“Goods”", StringComparison.Ordinal).Replace(" at depot", "  at depot", StringComparison.Ordinal))];
        }

        return noisy;
    }

    private static Planted Plant(string kind, int seed)
    {
        var random = new Random(seed);
        var before = Contract(random, out _);
        var noise = seed % 4;
        var after = Noise(before, noise);
        var at = after.FindIndex(p => p.Contains($"q{2 + (seed % 4)}x{1 + (seed / 4 % 4)} ", StringComparison.Ordinal));
        var clause = after[at];
        Func<IReadOnlyList<Change>, bool> shows;

        string Swap(string pattern, string with, out string was)
        {
            var found = Regex.Match(clause, pattern);
            Assert.True(found.Success, $"{kind}: {clause}");
            was = found.Value;
            return clause[..found.Index] + with + clause[(found.Index + found.Length)..];
        }

        switch (kind)
        {
            case "figure":
            {
                // The number of days becomes the number that this very clause now carries, or the next one: a figure is never a clause number because it equals one
                var own = Regex.Match(clause, @"^\d+\.\d+").Value;
                var changed = Swap(@"within \d+ days", $"within {own} days", out var was);
                after[at] = changed;
                shows = changes => changes.Any(c => c.Hunks.Any(h => h.Old.Contains(Regex.Match(was, @"\d+").Value, StringComparison.Ordinal) && h.New.Contains(own, StringComparison.Ordinal)));
                break;
            }

            case "rate":
                (before[at - (noise == 1 ? 2 : 0)], after[at]) = (before[at - (noise == 1 ? 2 : 0)] + " Interest runs at 2.1% a month.", clause + " Interest runs at 3.1% a month.");
                shows = changes => Shows(changes, "2.1", "3.1");
                break;
            case "amount":
                (before[at - (noise == 1 ? 2 : 0)], after[at]) = (before[at - (noise == 1 ? 2 : 0)] + " The cap is EUR 500,000.", clause + " The cap is EUR 900,000.");
                shows = changes => Shows(changes, "500,000", "900,000");
                break;
            case "date":
                (before[at - (noise == 1 ? 2 : 0)], after[at]) = (before[at - (noise == 1 ? 2 : 0)] + " The term ends on 31 March 2026.", clause + " The term ends on 30 June 2026.");
                shows = changes => Shows(changes, "March", "June");
                break;
            case "duration":
                (before[at - (noise == 1 ? 2 : 0)], after[at]) = (before[at - (noise == 1 ? 2 : 0)] + " It runs for three years.", clause + " It runs for two years.");
                shows = changes => Shows(changes, "three", "two");
                break;
            case "party":
            {
                var isSupplier = clause.Contains("The Supplier", StringComparison.Ordinal);
                after[at] = clause.Replace(isSupplier ? "The Supplier" : "The Buyer", isSupplier ? "The Buyer" : "The Supplier", StringComparison.Ordinal);
                shows = changes => Shows(changes, isSupplier ? "Supplier" : "Buyer", isSupplier ? "Buyer" : "Supplier");
                break;
            }

            case "term":
                (before[at - (noise == 1 ? 2 : 0)], after[at]) = (before[at - (noise == 1 ? 2 : 0)] + " The goods stay insured.", clause + " The Goods stay insured.");
                shows = changes => changes.Any(c => c.Signals.Contains(new Signal("term", "goods", "Goods")));
                break;
            case "negation":
                after[at] = clause.Replace(" shall ", " shall not ", StringComparison.Ordinal);
                shows = changes => changes.Any(c => c.Signals.Contains(new Signal("notIn", "", "not")));
                break;
            case "pointer":
            {
                // The words point at the first clause of part 2 as it was numbered before. With every number moved by one, the same words now point at another clause
                (before[at - (noise == 1 ? 2 : 0)], after[at]) = (before[at - (noise == 1 ? 2 : 0)] + " This is subject to clause 2.1.", clause + (noise == 1 ? " This is subject to clause 2.1." : " This is subject to clause 4.1."));
                shows = changes => noise == 1 ? changes.Any(c => c.Signals.Any(s => s is { Kind: "pointer", Old: "2.1" })) : Shows(changes, "2.1", "4.1");
                break;
            }

            case "added":
                after.Insert(at + 1, "No refunds.");
                shows = changes => changes.Any(c => c.Kind == "added" && c.Hunks.Any(h => h.New == "No refunds."));
                break;
            case "removed":
                before.Insert(at - (noise == 1 ? 2 : 0) + 1, "No refunds.");
                shows = changes => changes.Any(c => c.Kind == "removed" && c.Hunks.Any(h => h.Old == "No refunds."));
                break;
            default:
            {
                // "item": an item of the list under "is liable for" stands under "is not liable for" in the new version
                string[] head = ["The Supplier is liable for:", "(a) direct loss;", "(b) loss of data."];
                string[] tail = ["The Supplier is not liable for:", "(a) loss of profit."];
                before.AddRange([.. head, .. tail]);
                after.AddRange([head[0], "(a) direct loss.", tail[0], "(a) loss of profit;", "(b) loss of data."]);
                shows = changes => changes.Any(c => c.Signals.Any(s => s.Kind == "under") && c.Ground.Old.Contains("loss of data", StringComparison.Ordinal));
                break;
            }
        }

        return new Planted(string.Join("\n\n", before), string.Join("\n\n", after), shows);
    }

    [Theory]
    [InlineData("figure")]
    [InlineData("rate")]
    [InlineData("amount")]
    [InlineData("date")]
    [InlineData("duration")]
    [InlineData("party")]
    [InlineData("term")]
    [InlineData("negation")]
    [InlineData("pointer")]
    [InlineData("added")]
    [InlineData("removed")]
    [InlineData("item")]
    public void APlantedChangeOfEachKindIsAlwaysAmongTheShownChanges(string kind)
    {
        for (var seed = 0; seed < 48; seed++)
        {
            var planted = Plant(kind, seed);
            var changes = Shown(Some.Compared(planted.Before, planted.After));
            Assert.True(planted.IsShown(changes), $"{kind}, seed {seed}:\n{planted.After}\n\nshown: {string.Join(" | ", changes.SelectMany(c => c.Hunks).Select(h => $"{h.Old}→{h.New}"))}");
        }
    }
}
