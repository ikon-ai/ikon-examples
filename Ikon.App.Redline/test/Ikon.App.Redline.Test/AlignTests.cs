public class AlignTests
{
    private const string Before = """
        1. Term

        1.1 This Agreement runs for three years from the start date.

        1.2 Either party may end it on 90 days' written notice to the other party.

        2. Audit

        2.1 The Buyer may inspect the production site of the Supplier twice a year.

        3. Payment

        3.1 The Buyer shall pay each invoice within 30 days as set out in clause 3.2.

        3.2 Interest on a late payment runs at 8% a year.

        3.3 The Supplier may suspend deliveries while any undisputed invoice is unpaid.
        """;

    private const string After = """
        1. Term

        1.1 This Agreement runs for three years from the start date.

        1.2 Either party may end it on 30 days' written notice to the other party.

        2. Payment

        2.1 The Buyer shall pay each invoice within 30 days as set out in clause 2.2.

        2.2 Interest on a late payment runs at 8% a year.

        2.3 The Supplier may suspend deliveries while any undisputed invoice is unpaid;

        2.4 Invoices are sent by email to the address that the Buyer names.

        3. Audit

        3.1 The Buyer may inspect the production site of the Supplier twice a year.
        """;

    private static readonly Comparison Compared = Some.Compared(Before, After);

    [Fact]
    public void AChangedClauseIsPairedWithItselfAndItsWordsAreCompared()
    {
        var pair = Compared.Old("1.2");
        Assert.Equal((PairKind.Changed, false, "1.2"), (pair.Kind, pair.IsMoved, Compared.New[pair.New].Label));
        Assert.Equal(new Hunk("90", "30"), pair.Diff!.Hunks.Single());
        Assert.True(pair.IsReal);
    }

    [Fact]
    public void AClauseThatMovedWithoutAChangeIsSetAside()
    {
        var pair = Compared.Old("2.1");
        Assert.Equal(("3.1", true), (Compared.New[pair.New].Label, pair.IsMoved));
        Assert.False(pair.IsReal);
        Assert.True(pair.IsQuiet);
        Assert.True(Compared.Old("2").IsMoved);
    }

    [Fact]
    public void ARenumberedClauseIsSetAsideAndStaysInPlace()
    {
        var pair = Compared.Old("3.2");
        Assert.Equal((PairKind.Renumbered, false, "2.2"), (pair.Kind, pair.IsMoved, Compared.New[pair.New].Label));
        Assert.True(pair.IsQuiet);
    }

    [Fact]
    public void AClauseThatOnlyPointsAtARenumberedClauseIsSetAside()
    {
        var pair = Compared.Old("3.1");
        Assert.Equal(PairKind.Reference, pair.Kind);
        Assert.False(pair.IsReal);
    }

    [Fact]
    public void ANumberOfDaysThatChangesAsAClauseNumberDidIsStillAChange()
    {
        // Clause 3 became clause 2, and "3 days" became "2 days": only the first is a reference
        var compared = Some.Compared("1. First\n\n1.1 Deliver within 3 days and see clause 3.\n\n2. Gone\n\n2.1 This whole clause is taken out of it.\n\n3. Last\n\n3.1 The end of the text.", "1. First\n\n1.1 Deliver within 2 days and see clause 2.\n\n2. Last\n\n2.1 The end of the text.");
        Assert.Equal(PairKind.Changed, compared.Old("1.1").Kind);
    }

    [Fact]
    public void ADifferenceOfLayoutIsSetAside()
    {
        var compared = Some.Compared("1. Sale\n\n1.1 The \"Goods\" are sold - as agreed - to the Buyer;\n\n1.2 The same in both.", "1. Sale\n\n1.1 The “Goods” are sold — as agreed — to the Buyer.\n\n1.2 The same in both.");
        Assert.Equal((PairKind.Formatting, true, false), (compared.Old("1.1").Kind, compared.Old("1.1").IsQuiet, compared.Old("1.1").IsReal));
        Assert.Equal((PairKind.Same, false), (compared.Old("1.2").Kind, compared.Old("1.2").IsQuiet));

        // A capital letter makes a defined term. It is set aside under a name of its own, and anything more than capitals is a change
        var capital = Some.Compared("1.1 The Buyer pays for the services on time.", "1.1 The Buyer pays for the Services on time.").Old("1.1");
        Assert.Equal((PairKind.Capitals, true, false), (capital.Kind, capital.IsQuiet, capital.IsReal));
        Assert.Equal(PairKind.Changed, Some.Compared("1.1 The Buyer pays for the services on time.", "1.1 The Buyer pays for all Services on time.").Old("1.1").Kind);
    }

    [Fact]
    public void NewAndGoneClausesAreChanges()
    {
        Assert.Equal(PairKind.Added, Compared.New("2.4").Kind);
        var compared = Some.Compared(After, Before);
        Assert.Equal(PairKind.Removed, compared.Old("2.4").Kind);
    }

    [Fact]
    public void EveryClauseStandsOnceOnItsSideAndInItsOrder()
    {
        foreach (var compared in (Comparison[])[Compared, Some.Sample, Some.Compared(After, Before)])
        {
            Assert.Equal(Enumerable.Range(0, compared.Old.Count), compared.Rows.Where(r => r.Old >= 0).Select(r => r.Old));
            Assert.Equal(Enumerable.Range(0, compared.New.Count), compared.Rows.Where(r => r.New >= 0).Select(r => r.New));
            Assert.All(compared.Rows.Where(r => r.Old >= 0 && r.New >= 0), r => Assert.Equal((r.Old, r.New, false), (compared.Pairs[r.Pair].Old, compared.Pairs[r.Pair].New, compared.Pairs[r.Pair].IsMoved)));
        }
    }

    [Fact]
    public void AHeadingThatStandsInSeveralPlacesIsPairedInOrder()
    {
        var compared = Some.Compared("1. Scope\n\nGeneral\n\nFirst rule of the scope applies here.\n\n2. Price\n\nGeneral\n\nSecond rule about the price applies.", "0. New part\n\nGeneral\n\nA wholly new opening paragraph stands here.\n\n1. Scope\n\nGeneral\n\nFirst rule of the scope applies here.\n\n2. Price\n\nGeneral\n\nSecond rule about the price applies.");
        Assert.DoesNotContain(compared.Pairs, p => p.IsMoved);
        Assert.Equal(3, compared.Pairs.Count(p => p.Kind == PairKind.Added));
    }

    [Fact]
    public void AClauseThatWasRewrittenBeyondRecognitionIsGoneAndAnotherIsNew()
    {
        var compared = Some.Compared("1. A\n\n1.1 The Buyer collects the goods at the plant on Mondays.\n\n1.2 Stays the same in both versions.", "1. A\n\n1.1 Insurance for transport is arranged by whoever holds title.\n\n1.2 Stays the same in both versions.");
        Assert.Equal(PairKind.Removed, compared.Old("1.1").Kind);
        Assert.Equal(PairKind.Added, compared.New("1.1").Kind);
    }

    private const string Apart = "1. Fees\n\n1.1 Fees are billed in advance and are not refundable.\n\n- In order to treat everyone equally, no exceptions will be made.\n\n1.2 Taxes are paid by the customer in every case.";
    private const string Together = "1. Fees\n\n1.1 Fees are billed in advance and are not refundable. In order to treat everyone equally, no exceptions will be made.\n\n1.2 Taxes are paid by the customer in every case.";

    [Fact]
    public void AClauseThatWasJoinedToItsNeighbourIsNoChange()
    {
        var compared = Some.Compared(Apart, Together);
        Assert.Equal([PairKind.Same, PairKind.Joined, PairKind.Joined, PairKind.Same], compared.Pairs.Select(p => p.Kind));
        Assert.Empty(Sheet.Changes(compared));
        Assert.Equal(2, compared.Pairs.Count(p => p.IsQuiet));
    }

    [Fact]
    public void SeveralClausesJoinedIntoOneAreNoChangeAndEachShowsItsOwnMissingWords()
    {
        var compared = Some.Compared(
            "1. Fees\n\nBilling and refunds in general\n\n1.1 Fees are billed in advance and are not refundable at all.\n\n- In order to treat everyone equally, no exceptions will ever be made.\n\n1.2 Taxes are paid by the customer.",
            "1. Fees\n\n1.1 Billing and refunds in general Fees are billed in advance and are not refundable. In order to treat everyone equally, no exceptions will be made.\n\n1.2 Taxes are paid by the customer.");
        var change = Sheet.Changes(compared).Single();
        Assert.Equal([new Hunk("at all", ""), new Hunk("ever", "")], change.Hunks);
        // Whichever of the three the new clause is paired with, each shows the words that only it has lost
        Assert.Equal(2, compared.Pairs.Count(p => p.Kind is PairKind.Joined or PairKind.Part));
        string[] Gone(string start) => [.. compared.Pairs.Where(p => p.Old >= 0 && compared.Old[p.Old].Text.StartsWith(start, StringComparison.Ordinal)).SelectMany(p => p.Diff!.Removed.Select(s => compared.Old[p.Old].Text[s.Start..s.End]))];
        Assert.Empty(Gone("Billing"));
        Assert.Equal(["at all"], Gone("Fees are"));
        Assert.Equal(["ever"], Gone("In order"));
    }

    [Fact]
    public void AClauseThatWasCutInTwoIsNoChangeAndWhatElseChangedInItStillIs()
    {
        Assert.Empty(Sheet.Changes(Some.Compared(Together, Apart)));

        var compared = Some.Compared(Together, Apart.Replace("in advance", "in arrears"));
        var change = Sheet.Changes(compared).Single();
        Assert.Equal(new Hunk("advance", "arrears"), change.Hunks.Single());
        Assert.Contains("no exceptions", change.Ground.New, StringComparison.Ordinal);
        Assert.Contains(compared.Pairs.Single(p => p.Old < 0).Kind, (PairKind[])[PairKind.Joined, PairKind.Part]);
    }

    [Fact]
    public void TheSamplePairHasTheChangesItWasWrittenWith()
    {
        var sample = Some.Sample;
        Assert.Equal(new Hunk("90", "30"), sample.Old("2.2").Diff!.Hunks.Single());
        Assert.Equal(new Hunk("not", ""), sample.Old("4.4").Diff!.Hunks.Single());
        Assert.Equal(new Hunk("2,000,000", "500,000"), sample.Old("7.2").Diff!.Hunks.Single());
        Assert.Equal(("3.4", true, false), (sample.New[sample.Old("5.3").New].Label, sample.Old("5.3").IsMoved, sample.Old("5.3").IsReal));
        Assert.Equal(PairKind.Renumbered, sample.Old("9.1").Kind);
        Assert.Equal(PairKind.Reference, sample.Old("10.3").Kind);
        Assert.Equal(PairKind.Formatting, sample.Pairs[1].Kind);
        Assert.Equal(PairKind.Added, sample.New("1.2").Kind);
        Assert.Equal(PairKind.Removed, sample.Old("6.1").Kind);
    }

    [Fact]
    public void AComparisonThatIsStoppedStops()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => Align.Run(Some.Version(Before), Some.Version(After), stop.Token));
    }

    [Fact]
    public void ManyClausesThatAllChangedAreStillPairedOneToOne()
    {
        var random = new Random(7);
        string Clause(int i, bool isNew) => $"{i + 1}. Clause {i} says that item w{random.Next(1000)}x{i} costs {(isNew ? i + 1 : i)} euros and ships from depot d{i * 7} within the agreed time.";
        var before = string.Join("\n\n", Enumerable.Range(0, 300).Select(i => Clause(i, false)));
        random = new Random(7);
        var after = string.Join("\n\n", Enumerable.Range(0, 300).Select(i => Clause(i, true)));
        var compared = Some.Compared(before, after);
        Assert.All(compared.Pairs, p => Assert.Equal((PairKind.Changed, p.Old, false), (p.Kind, p.New, p.IsMoved)));
    }
}
