/// <summary>The coach's lines, and what a model's lines must keep to.</summary>
public class LinesTests
{
    [Fact]
    public void Every_fault_of_every_movement_has_lines_a_name_and_a_drill()
    {
        foreach (var spec in MoveRules.All)
        {
            foreach (var fault in spec.Faults)
            {
                var fixes = Lines.Fixes(spec.Movement, fault);
                Assert.True(fixes.Count >= 2);

                // The ready lines keep the limits a model's lines must keep
                Assert.All(fixes, line => Assert.Equal(line, Lines.Checked(line, Lines.LongestCue)));
            }

            // A fault without lines of its own would get another fault's, which name the wrong thing
            var faults = spec.Faults.ToList();
            Assert.Equal(faults.Count, faults.Select(f => Lines.Name(spec.Movement, f)).Distinct().Count());
            Assert.Equal(faults.Count, faults.Select(f => Lines.Fixes(spec.Movement, f)[0]).Distinct().Count());
            Assert.Equal(faults.Count + 1, faults.Select(f => Lines.Drill(spec.Movement, f)).Append(Lines.Drill(spec.Movement, null)).Distinct().Count());
        }
    }

    [Theory]
    [InlineData("Press your knees out over your toes.", true)]
    [InlineData("Do 500 reps now.", false)]
    [InlineData("This will cure your knee pain.", false)]
    [InlineData("See www.example.com for more.", false)]
    [InlineData("<b>Knees out</b>", false)]
    [InlineData("ok", false)]
    [InlineData(null, false)]
    public void A_models_line_is_used_only_within_limits(string? line, bool isUsed)
    {
        Assert.Equal(isUsed, Lines.Checked(line, Lines.LongestCue) != null);
    }

    [Fact]
    public void A_line_longer_than_allowed_is_refused_not_cut()
    {
        Assert.Null(Lines.Checked(new string('a', Lines.LongestCue + 1), Lines.LongestCue));
        Assert.NotNull(Lines.Checked(new string('a', Lines.LongestCue), Lines.LongestCue));
    }

    [Fact]
    public void A_model_may_use_the_numbers_of_the_set_and_no_others()
    {
        var sample = Samples.Find("squat-tiring")!;
        var played = Sets.Play(sample.Movement, Samples.Frames(sample));
        var review = Reviewing.Review(sample.Movement, played.Reps, played.Engine.NotCounted, 0, 0);
        var numbers = Lines.NumbersOf(review);

        Assert.NotNull(Lines.Checked("You did 6 reps and the knees came in from rep 4.", Lines.LongestSentence, numbers));
        Assert.Null(Lines.Checked("You did 9 reps.", Lines.LongestSentence, numbers));
        Assert.Null(Lines.Checked("You burned 350 calories.", Lines.LongestSentence, numbers));

        // A number is a number in words too
        Assert.NotNull(Lines.Checked("You did six reps, and the one thing to work on is your knees.", Lines.LongestSentence, numbers));
        Assert.Null(Lines.Checked("You did twelve clean reps.", Lines.LongestSentence, numbers));
        Assert.Null(Lines.Checked("That is twenty-one better than last time.", Lines.LongestSentence, numbers));
        Assert.Null(Lines.Checked("Do a dozen more tomorrow.", Lines.LongestSentence, numbers));
        Assert.Null(Lines.Checked("Hold for nine seconds.", Lines.LongestCue));
    }

    [Theory]
    [InlineData("the one thing, that one", "")]
    [InlineData("Six reps and 4.5 seconds", "4.5,6")]
    [InlineData("twenty-one, forty two and nineteen", "21,42,19")]
    [InlineData("a hundred, two hundred and five, three hundred twenty", "100,205,320")]
    [InlineData("one hundred and one of them", "101")]
    [InlineData("twenty twelve", "20,12")]
    [InlineData("a thousand thanks", "thousand")]
    public void Numbers_are_read_in_digits_and_in_words(string text, string numbers)
    {
        Assert.Equal(numbers, string.Join(",", Lines.NumbersIn(text)));
    }

    [Fact]
    public void A_models_lines_for_another_movements_fault_or_an_unknown_one_are_dropped()
    {
        var sheet = Lines.Checked(Movement.Squat, "Nice to see you again.", [("KneesIn", "Spread the floor with your feet."), ("HipsSag", "Lift your hips."), ("Nonsense", "Hello there."), ("2", "Chest up now."), ("kneesin", "Do 40 more.")])!;

        Assert.Equal([Fault.KneesIn], sheet.Fixes.Keys);
        Assert.Single(sheet.Fixes[Fault.KneesIn]);
        Assert.Null(Lines.Checked(Movement.Squat, "x", [("HipsSag", "Lift your hips.")]));
    }

    [Fact]
    public void A_models_lines_take_turns_with_the_ready_ones()
    {
        var sheet = new CueSheet("", new Dictionary<Fault, IReadOnlyList<string>> { [Fault.KneesIn] = ["Spread the floor."] });
        var said = Enumerable.Range(0, 3).Select(turn => Lines.For(Movement.Squat, new Cue(CueKind.Fix, Fault.KneesIn, 1), sheet, turn)).ToList();

        Assert.Equal(3, said.Distinct().Count());
        Assert.Contains("Spread the floor.", said);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(21)]
    [InlineData(40)]
    [InlineData(100)]
    [InlineData(117)]
    public void A_count_is_said_in_words(int n)
    {
        // A voice reads digits in its own way, so the line has none
        Assert.DoesNotMatch(@"\d", Lines.For(Movement.Squat, new Cue(CueKind.Count, Number: n), null, 0));
        Assert.DoesNotMatch(@"\d", Lines.For(Movement.Plank, new Cue(CueKind.HoldTime, Number: n), null, 0));
    }

    [Fact]
    public void Counts_are_all_different()
    {
        Assert.Equal(200, Enumerable.Range(1, 200).Select(Lines.Number).Distinct().Count());
    }

    [Fact]
    public void A_check_without_any_score_is_no_check()
    {
        Assert.False(Friendly.MayShow([]));
        Assert.False(Friendly.MayShow([("violence", double.NaN)]));
        Assert.False(Friendly.MayShow([("violence", 0.01), ("hate", 0.6)]));
        Assert.True(Friendly.MayShow([("violence", 0.01), ("hate", 0.02)]));
    }

    [Fact]
    public void The_days_allowance_ends_after_its_last_one()
    {
        Assert.True(Allowance.IsWithin(Costly.Wording, Allowance.Most(Costly.Wording)));
        Assert.False(Allowance.IsWithin(Costly.Wording, Allowance.Most(Costly.Wording) + 1));
    }

    [Fact]
    public void Somebody_who_reads_another_persons_set_is_not_spoken_to_as_its_owner()
    {
        var changes = new[] { new Change(ChangeKind.Steady), new Change(ChangeKind.ScoreFell, From: 100, To: 70), new Change(ChangeKind.CameIn, Fault.KneesIn, Rep: 4), new Change(ChangeKind.Shallower, From: 90, To: 80), new Change(ChangeKind.Slower, From: 2, To: 3) };

        foreach (var movement in new[] { Movement.Squat, Movement.Plank })
        {
            Assert.All(changes, c => Assert.DoesNotMatch(@"(?i)\byou(r)?\b", Lines.Say(movement, c, isOwn: false)));
            Assert.Contains(changes, c => Regex.IsMatch(Lines.Say(movement, c, isOwn: true), @"(?i)\byou(r)?\b"));
        }
    }
}
