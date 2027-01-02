public class ProgrammeTests
{
    private static Source Long(int passages) => new("A report", "", [.. Enumerable.Range(1, passages).Select(i => new Passage(i, string.Join(' ', Enumerable.Repeat($"Passage {i} says that item {i} matters to the plan.", 9))))]);

    /// <summary>Plays a programme to its end with turns of random lengths, as the app does: the next cue is foreseen from an estimate before the turn is said.</summary>
    private static (Programme Programme, List<Cue> Said) Play(int minutes, int seed, double shortest = 8, double longest = 17, IReadOnlyList<Segment>? order = null)
    {
        var random = new Random(seed);
        var programme = new Programme(order ?? RunningOrder.Fallback(Long(30), minutes));
        var said = new List<Cue>();

        while (programme.Next() is { } cue)
        {
            said.Add(cue);
            programme.Foresee((shortest + longest) / 2);
            programme.Said(cue, shortest + random.NextDouble() * (longest - shortest));
            Assert.True(said.Count < 2000, "the programme never ends");
        }

        return (programme, said);
    }

    /// <summary>Orders that <see cref="RunningOrder.Prove"/> accepts and that are far from even: two long segments, and one long among short ones.</summary>
    private static IReadOnlyList<Segment> Uneven(int minutes, bool isTwo)
    {
        var total = minutes * 60;

        if (isTwo)
        {
            return [new("One", total / 2, [1, 2, 3, 4]), new("Two", total - total / 2, [5, 6, 7, 8])];
        }

        var count = RunningOrder.SegmentsFor(minutes);
        var longOne = total - RunningOrder.ShortestSegment * (count - 1);
        return [.. Enumerable.Range(0, count).Select(i => new Segment($"Part {i}", i == 1 ? longOne : RunningOrder.ShortestSegment, [i + 1]))];
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(10, true)]
    [InlineData(20, true)]
    [InlineData(10, false)]
    [InlineData(20, false)]
    public void A_long_segment_takes_its_time_and_ends_on_a_closing_turn_of_the_explainer(int minutes, bool isTwo)
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var (programme, said) = Play(minutes, seed, order: Uneven(minutes, isTwo));
            Assert.InRange(programme.Elapsed, minutes * 60 * 0.9, minutes * 60 * 1.1);

            foreach (var segment in said.Where(c => c.Kind == CueKind.Talk).GroupBy(c => c.Segment))
            {
                Assert.Equal(Host.Explainer, segment.Last().Who);
                Assert.True(segment.Last().Closes);
            }
        }
    }

    [Fact]
    public void Turns_that_take_no_time_do_not_fill_a_segment_without_end_and_it_still_ends_on_the_explainer()
    {
        var (programme, said) = Play(20, 1, shortest: 0.5, longest: 1, order: Uneven(20, isTwo: true));

        foreach (var segment in said.Where(c => c.Kind == CueKind.Talk).GroupBy(c => c.Segment))
        {
            Assert.InRange(segment.Count(), Programme.FewestTurns, Programme.MostTurns(programme.Order[segment.Key].Seconds * 2));
            Assert.Equal(Host.Explainer, segment.Last().Who);
            Assert.True(segment.Last().Closes);
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(20)]
    public void A_programme_ends_near_its_length_whatever_the_turns_take(int minutes)
    {
        // The seeds are fixed, so the same programmes are played every time
        for (var seed = 0; seed < 300; seed++)
        {
            var (programme, _) = Play(minutes, seed);
            Assert.InRange(programme.Elapsed, minutes * 60 * 0.9, minutes * 60 * 1.1);
        }
    }

    [Fact]
    public void Slow_hosts_do_not_make_a_programme_run_over()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var (programme, _) = Play(10, seed, shortest: 15, longest: 22);
            Assert.InRange(programme.Elapsed, 600 * 0.9, 600 * 1.15);
        }
    }

    [Fact]
    public void Every_segment_opens_with_the_explainer_takes_turns_and_ends_on_the_explainer()
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var (programme, said) = Play(5, seed);
            Assert.Equal(CueKind.Welcome, said[0].Kind);
            Assert.Equal(CueKind.Goodbye, said[^1].Kind);

            foreach (var segment in said.Where(c => c.Kind == CueKind.Talk).GroupBy(c => c.Segment))
            {
                var turns = segment.ToList();
                Assert.True(turns.Count >= Programme.FewestTurns);
                Assert.Equal(Host.Explainer, turns[0].Who);
                Assert.Equal(Host.Explainer, turns[^1].Who);

                for (var i = 1; i < turns.Count; i++)
                {
                    Assert.NotEqual(turns[i - 1].Who, turns[i].Who);
                }
            }

            Assert.Equal(programme.Order.Count, said.Where(c => c.Kind == CueKind.Talk).Select(c => c.Segment).Distinct().Count());
        }
    }

    [Fact]
    public void The_hosts_go_through_a_segments_passages_in_order_and_end_on_the_last()
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var (programme, said) = Play(10, seed);

            foreach (var segment in said.Where(c => c.Kind == CueKind.Talk).GroupBy(c => c.Segment))
            {
                var turns = segment.ToList();
                var passages = programme.Order[segment.Key].Passages.Count;
                Assert.Equal(0, turns[0].Focus);
                Assert.Equal(passages - 1, turns[^1].Focus);
                Assert.True(turns[^1].Closes);

                for (var i = 1; i < turns.Count; i++)
                {
                    Assert.InRange(turns[i].Focus, turns[i - 1].Focus, passages - 1);
                }
            }
        }
    }

    [Fact]
    public void A_cue_stays_due_until_it_is_said()
    {
        var programme = new Programme(RunningOrder.Fallback(Long(8), 5));
        var first = programme.Next();
        Assert.Same(first, programme.Next());
        programme.Said(first!, 3);
        Assert.NotEqual(first!.Number, programme.Next()!.Number);
    }

    [Fact]
    public void A_turn_that_was_cut_short_comes_back_after_the_answer_and_the_other_host_answers()
    {
        var programme = new Programme(RunningOrder.Fallback(Long(8), 5));
        programme.Said(programme.Next()!, 3);
        var talking = programme.Next()!;
        Assert.Equal(Host.Explainer, talking.Who);

        Assert.Equal(Host.Explainer, programme.WouldAnswer());
        programme.Cut(talking);
        Assert.Equal(Host.Doubter, programme.WouldAnswer());
        Assert.True(programme.IsPickedUp(talking));
        var answer = programme.Answer(question: 7)!;
        Assert.Equal(CueKind.Answer, answer.Kind);
        Assert.Equal(Host.Doubter, answer.Who);
        Assert.Equal(7, answer.Question);
        Assert.Same(answer, programme.Next());

        programme.Said(answer, 9);
        var again = programme.Next()!;
        Assert.Equal(talking.Number, again.Number);
        Assert.Equal(0, programme.Elapsed);

        programme.Said(again, 12);
        Assert.Equal(12, programme.Elapsed);
        Assert.Equal(Host.Doubter, programme.Next()!.Who);
    }

    [Fact]
    public void An_answer_takes_none_of_a_segments_time()
    {
        var (plain, _) = Play(5, 3);
        var random = new Random(3);
        var programme = new Programme(RunningOrder.Fallback(Long(30), 5));
        var question = 0;

        while (programme.Next() is { } cue)
        {
            if (cue.Kind == CueKind.Talk && cue.Turn == 1 && programme.Waiting == 0 && question < 3)
            {
                programme.Cut(cue);
                var answer = programme.Answer(++question)!;
                programme.Said(answer, 30);
                continue;
            }

            programme.Said(cue, 8 + random.NextDouble() * 9);
        }

        Assert.Equal(plain.Elapsed, programme.Elapsed, 6);
    }

    [Fact]
    public void Only_so_many_answers_wait_at_once_and_a_question_can_be_taken_back()
    {
        var programme = new Programme(RunningOrder.Fallback(Long(8), 5));

        for (var i = 1; i <= Programme.MostWaiting; i++)
        {
            Assert.NotNull(programme.Answer(i));
        }

        Assert.Null(programme.Answer(99));
        programme.Drop(1);
        Assert.Equal(Programme.MostWaiting - 1, programme.Waiting);
        Assert.Equal(2, programme.Next()!.Question);
    }

    [Fact]
    public void A_scripted_programme_says_every_line_in_order_whatever_the_time()
    {
        var programme = new Programme(Sample.Order, Sample.Script);
        var said = new List<string>();

        while (programme.Next() is { } cue)
        {
            if (cue.Kind == CueKind.Talk)
            {
                Assert.Equal(Sample.Script[cue.Segment][cue.Turn].Who, cue.Who);
                said.Add(cue.Script!);
            }

            programme.Said(cue, 1);
        }

        Assert.Equal(Sample.Script.SelectMany(s => s).Select(l => l.Words), said);
        Assert.True(programme.IsOver);
        Assert.Null(programme.Answer(1));
    }

    [Fact]
    public void A_cue_that_was_foreseen_is_what_comes_next_however_long_the_turn_takes()
    {
        var random = new Random(5);
        var programme = new Programme(RunningOrder.Fallback(Long(30), 5));

        while (programme.Next() is { } cue)
        {
            var foreseen = programme.Foresee(estimate: 4 + random.NextDouble() * 20);
            Assert.Same(foreseen, programme.Foresee(estimate: 1));
            programme.Said(cue, 4 + random.NextDouble() * 20);
            Assert.Same(foreseen, programme.Next());
        }

        Assert.True(programme.IsOver);
    }

    [Fact]
    public void A_cue_of_an_earlier_moment_changes_nothing()
    {
        var programme = new Programme(RunningOrder.Fallback(Long(8), 5));
        var welcome = programme.Next()!;
        programme.Said(welcome, 3);
        var first = programme.Next()!;
        programme.Said(welcome, 3);
        Assert.Same(first, programme.Next());
    }
}

public class RunningOrderTests
{
    private static readonly Source Document = new("Quarter", "", Sample.Source.Passages);

    private static SegmentForm Form(string title, int weight, params int[] passages) => new() { Title = title, Weight = weight, Passages = [.. passages] };

    [Fact]
    public void Budgets_add_up_to_the_length_exactly_and_none_is_too_short()
    {
        var random = new Random(11);

        for (var round = 0; round < 500; round++)
        {
            var count = random.Next(1, 11);
            var total = RunningOrder.Lengths[random.Next(3)] * 60;
            var budgets = RunningOrder.Budgets([.. Enumerable.Range(0, count).Select(_ => random.NextDouble() * 3)], total);
            Assert.Equal(total, budgets.Sum());
            Assert.All(budgets, b => Assert.True(b >= Math.Min(RunningOrder.ShortestSegment, total / count)));
        }
    }

    [Fact]
    public void A_heavier_segment_and_a_longer_one_get_more_time()
    {
        int First(int weight) => RunningOrder.Prove(new OrderForm { Segments = [Form("Fuel and pay", weight, 3), Form("Net debt", 1, 6), Form("Outlook", 1, 7)] }, Document, 5).Order[0].Seconds;
        Assert.True(First(3) > First(1) + 30);

        // With the same weight, two passages get more time than one of them
        var (order, isRepaired) = RunningOrder.Prove(new OrderForm { Segments = [Form("Fuel and pay", 2, 3), Form("Net debt", 2, 6, 7)] }, Document, 5);
        Assert.False(isRepaired);
        Assert.Equal(300, order.Sum(s => s.Seconds));
        Assert.True(order[1].Seconds > order[0].Seconds);
    }

    [Fact]
    public void Passages_that_do_not_exist_or_are_taken_are_dropped()
    {
        var (order, isRepaired) = RunningOrder.Prove(new OrderForm { Segments = [Form("Sales", 2, 1, 2, 99, -4), Form("Costs", 2, 2, 3), Form("Nothing", 2, 500)] }, Document, 5);
        Assert.True(isRepaired);
        Assert.Equal(2, order.Count);
        Assert.Equal([1, 2], order[0].Passages);
        Assert.Equal([3], order[1].Passages);
    }

    [Fact]
    public void A_segment_has_four_passages_at_most_and_a_programme_no_more_segments_than_its_length_allows()
    {
        var (order, _) = RunningOrder.Prove(new OrderForm { Segments = [Form("Everything", 2, 1, 2, 3, 4, 5, 6), Form("Rest", 2, 7)] }, Document, 5);
        Assert.Equal(RunningOrder.MostPassagesInSegment, order[0].Passages.Count);

        var many = new OrderForm { Segments = [.. Enumerable.Range(1, 7).Select(i => Form("Costs", 2, i))] };
        Assert.Equal(RunningOrder.SegmentsFor(5), RunningOrder.Prove(many, Document, 5).Order.Count);
    }

    [Theory]
    [InlineData("Profit doubled to 9 million")]
    [InlineData("What Goldman thinks")]
    [InlineData("A title that goes on and on for far too many words")]
    [InlineData("")]
    public void A_title_that_is_not_held_by_its_passages_is_replaced(string title)
    {
        var (order, isRepaired) = RunningOrder.Prove(new OrderForm { Segments = [Form(title, 2, 3), Form("Net debt", 2, 6)] }, Document, 5);
        Assert.True(isRepaired);
        Assert.Equal(RunningOrder.PartTitle(0), order[0].Title);
        Assert.Equal("Net debt", order[1].Title);
    }

    [Fact]
    public void Without_a_usable_proposal_the_document_is_shared_out_in_its_order()
    {
        foreach (var form in new OrderForm?[] { null, new OrderForm(), new OrderForm { Segments = [Form("Only one", 2, 1)] } })
        {
            var (order, isRepaired) = RunningOrder.Prove(form, Document, 10);
            Assert.True(isRepaired);
            Assert.Equal(RunningOrder.SecondsFor(10, Document), order.Sum(s => s.Seconds));
            Assert.Equal(Enumerable.Range(1, Document.Passages.Count), order.SelectMany(s => s.Passages));
            Assert.All(order, s => Assert.InRange(s.Passages.Count, 1, RunningOrder.MostPassagesInSegment));
        }
    }

    [Fact]
    public void A_programme_is_no_longer_than_its_document_can_carry()
    {
        Source Of(int letters) => new("Doc", "", [new Passage(1, new string('a', letters / 2)), new Passage(2, new string('b', letters - letters / 2))]);

        // The length that was chosen, when the document has enough
        Assert.Equal(300, RunningOrder.SecondsFor(5, Of(20_000)));
        Assert.Equal(1200, RunningOrder.SecondsFor(20, Of(20_000)));

        // Less for a short document, and never less than the shortest programme
        Assert.Equal(400, RunningOrder.SecondsFor(10, Of(2_000)));
        Assert.Equal(RunningOrder.ShortestProgramme, RunningOrder.SecondsFor(20, Of(300)));
        Assert.Equal(400, RunningOrder.Fallback(Of(2_000), 20).Sum(s => s.Seconds));
        Assert.Equal(400, RunningOrder.Prove(new OrderForm { Segments = [new SegmentForm { Title = "", Passages = [1] }, new SegmentForm { Title = "", Passages = [2] }] }, Of(2_000), 20).Order.Sum(s => s.Seconds));
    }

    [Fact]
    public void A_long_document_is_shared_out_from_its_beginning()
    {
        var source = new Source("Long", "", [.. Enumerable.Range(1, 60).Select(i => new Passage(i, string.Join(' ', Enumerable.Repeat($"Passage {i} goes on.", 8))))]);
        var order = RunningOrder.Fallback(source, 5);
        Assert.Equal(RunningOrder.SegmentsFor(5), order.Count);
        Assert.All(order, s => Assert.Equal(RunningOrder.MostPassagesInSegment, s.Passages.Count));
        Assert.Equal(Enumerable.Range(1, 16), order.SelectMany(s => s.Passages));
    }
}
