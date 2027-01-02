public class WalkTests
{
    private static readonly Walk Empty = new("A new flat", new DateTime(2026, 5, 4, 9, 0, 0, DateTimeKind.Utc));

    private static Walk With(params (string Place, string What, Grade Grade)[] faults) =>
        faults.Aggregate(Empty, (walk, f) => walk.Add(f.Place, f.What, "", f.Grade, null).Walk);

    [Fact]
    public void A_number_is_never_used_again()
    {
        var walk = With(("Hall", "Paint run", Grade.Cosmetic), ("Hall", "Loose board", Grade.Repair));
        walk = walk.Change(2, s => s with { IsRemoved = true }).Walk;

        var added = walk.Add("Hall", "Broken lock", "", Grade.Repair, null).Added;

        Assert.Equal(3, added!.Number);
    }

    [Fact]
    public void A_fault_the_person_took_off_does_not_come_back()
    {
        var walk = With(("Hall", "Paint run", Grade.Cosmetic)).Change(1, s => s with { IsRemoved = true }).Walk;

        var (after, added) = walk.Add("hall", "paint run.", "", Grade.Cosmetic, null);

        Assert.Null(added);
        Assert.Empty(after.Listed);
    }

    [Fact]
    public void The_same_fault_in_another_room_is_another_fault() =>
        Assert.Equal(2, With(("Hall", "Paint run", Grade.Cosmetic), ("Kitchen", "Paint run", Grade.Cosmetic)).Listed.Count());

    [Fact]
    public void A_full_list_takes_no_more()
    {
        var walk = With([.. Enumerable.Range(0, Walk.MostSnags + 5).Select(i => ("Hall", $"Fault {i}", Grade.Repair))]);

        Assert.True(walk.IsFull);
        Assert.Equal(Walk.MostSnags, walk.Snags.Count);
    }

    [Fact]
    public void A_change_cannot_move_a_fault_to_another_number()
    {
        var walk = With(("Hall", "Paint run", Grade.Cosmetic), ("Hall", "Loose board", Grade.Repair));

        var changed = walk.Change(1, s => s with { Number = 2, Grade = Grade.Danger }).Changed;

        Assert.Equal((1, Grade.Danger), (changed!.Number, changed.Grade));
    }

    [Fact]
    public void A_change_to_a_number_that_is_not_there_changes_nothing()
    {
        var walk = With(("Hall", "Paint run", Grade.Cosmetic));

        Assert.Same(walk, walk.Change(7, s => s with { IsRemoved = true }).Walk);
    }

    [Fact]
    public void The_report_follows_the_walk_and_puts_the_worst_first_in_each_place()
    {
        var walk = With(("Living room", "Crack", Grade.Cosmetic), ("Kitchen", "Loose door", Grade.Repair), ("living room", "Bare wires", Grade.Danger));

        var report = walk.ByPlace();

        Assert.Equal(["Living room", "Kitchen"], report.Select(p => p.Place));
        Assert.Equal([3, 1], report[0].Snags.Select(s => s.Number));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(new[] { 10, 20, 30 })]
    [InlineData(new[] { 0, 0, 0, 0 })]
    [InlineData(new[] { 400, 500, 400, 900 })]
    public void A_box_that_marks_nothing_is_no_mark(int[]? box) => Assert.Null(Mark.Read(box));

    [Fact]
    public void A_box_is_read_top_first_and_kept_on_the_picture() =>
        Assert.Equal(new Mark(200, 100, 1000, 300), Mark.Read([300, 200, 100, 1400]));

    [Theory]
    [InlineData(0, 0, 40, 40, 900, 1600)]
    [InlineData(960, 960, 1000, 1000, 900, 1600)]
    [InlineData(400, 450, 600, 550, 900, 1600)]
    [InlineData(400, 450, 600, 550, 1600, 900)]
    [InlineData(100, 100, 300, 400, 1200, 900)]
    public void What_is_kept_of_a_picture_is_the_fault_with_a_margin_and_not_the_picture(int left, int top, int right, int bottom, int width, int height)
    {
        var mark = new Mark(left, top, right, bottom);
        var cut = Cut.Of(mark, width, height);

        Assert.InRange(cut.X, 0, width - cut.Width);
        Assert.InRange(cut.Y, 0, height - cut.Height);
        Assert.Equal(Cut.Aspect, (double)cut.Width / cut.Height, 1);

        // The whole fault is in it
        Assert.True(cut.X <= left / 1000.0 * width + 1 && cut.X + cut.Width >= right / 1000.0 * width - 1);
        Assert.True(cut.Y <= top / 1000.0 * height + 1 && cut.Y + cut.Height >= bottom / 1000.0 * height - 1);

        // Most of the picture is not
        Assert.True((long)cut.Width * cut.Height < (long)width * height * 3 / 4);
    }

    [Fact]
    public void A_small_fault_keeps_under_a_fifth_of_a_phone_picture()
    {
        var cut = Cut.Of(new Mark(480, 480, 520, 520), 900, 1600);

        Assert.True(cut.Width <= 900 * Cut.Closest + 1);
        Assert.True((long)cut.Width * cut.Height < 900L * 1600 / 5);
    }

    [Fact]
    public void The_mark_is_where_the_fault_is_in_the_part_that_is_kept()
    {
        var cut = Cut.Of(new Mark(700, 800, 800, 850), 900, 1600);

        // The same place on the picture, counted from the close-up
        Assert.Equal(700 / 1000.0 * 900, cut.X + cut.Mark!.Left / 1000.0 * cut.Width, 0);
        Assert.Equal(850 / 1000.0 * 1600, cut.Y + cut.Mark.Bottom / 1000.0 * cut.Height, 0);
        Assert.InRange(cut.Mark.X, 100, 900);
    }

    [Fact]
    public void A_fault_without_a_mark_keeps_the_middle_and_has_no_mark()
    {
        var cut = Cut.Of(null, 900, 1600);

        Assert.Null(cut.Mark);
        Assert.Equal((675, 506), (cut.Width, cut.Height));
        Assert.InRange(cut.X + cut.Width / 2.0, 449, 451);
        Assert.InRange(cut.Y + cut.Height / 2.0, 799, 801);
    }

    // A camera that films in the shape of the kept picture is the case where the largest part of that shape is the whole picture
    [Theory]
    [InlineData(null, 1200, 900)]
    [InlineData(new[] { 0, 0, 1000, 1000 }, 1200, 900)]
    [InlineData(new[] { 200, 100, 800, 700 }, 1200, 900)]
    [InlineData(new[] { 100, 450, 900, 550 }, 640, 480)]
    [InlineData(null, 900, 1600)]
    [InlineData(new[] { 0, 0, 1000, 1000 }, 900, 1600)]
    [InlineData(new[] { 0, 0, 1000, 1000 }, 1600, 900)]
    [InlineData(null, 1000, 1000)]
    public void What_is_kept_is_never_the_whole_picture_in_either_direction(int[]? box, int width, int height)
    {
        var cut = Cut.Of(box == null ? null : new Mark(box[0], box[1], box[2], box[3]), width, height);

        Assert.InRange(cut.Width, 1, (int)(width * Cut.Most) + 1);
        Assert.InRange(cut.Height, 1, (int)(height * Cut.Most) + 1);
        Assert.InRange(cut.X, 0, width - cut.Width);
        Assert.InRange(cut.Y, 0, height - cut.Height);
        Assert.Equal(Cut.Aspect, (double)cut.Width / cut.Height, 1);
    }

    [Fact]
    public void The_picture_of_a_fault_that_was_taken_off_is_not_kept()
    {
        var snag = With(("Hall", "Paint run", Grade.Cosmetic)).Snags[0];

        Assert.True(snag.KeepsPicture);
        Assert.False((snag with { IsRemoved = true }).KeepsPicture);
    }

    [Fact]
    public void Others_get_only_what_a_check_has_passed()
    {
        var walk = With(("Hall", "Paint run", Grade.Cosmetic), ("Hall", "Something rude", Grade.Repair), ("Kitchen", "Loose door", Grade.Repair)) with { Summary = "Rude summary" };
        walk = walk.Change(3, s => s with { IsRemoved = true }).Walk;

        var theirs = walk.ForOthers(text => !text.Contains("rude", StringComparison.OrdinalIgnoreCase) && text != walk.Brief);

        Assert.Equal([1], theirs.Snags.Select(s => s.Number));
        Assert.Equal(("", ""), (theirs.Brief, theirs.Summary));
    }

    [Fact]
    public void Nothing_is_shown_to_others_while_no_check_has_run()
    {
        var walk = With(("Hall", "Paint run", Grade.Cosmetic)) with { Summary = "One thing" };

        var theirs = walk.ForOthers(_ => false);

        Assert.Empty(theirs.Snags);
        Assert.Equal(("", ""), (theirs.Brief, theirs.Summary));
    }

    [Fact]
    public void Every_text_that_others_would_read_is_checked()
    {
        var walk = With(("Hall", "Paint run", Grade.Cosmetic)) with { Summary = "One thing" };

        Assert.Equal(["A new flat", "One thing", walk.Snags[0].Text], walk.Texts());
        Assert.Contains("Hall", walk.Snags[0].Text, StringComparison.Ordinal);
        Assert.Contains("Paint run", walk.Snags[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_log_gets_the_kind_of_a_failure_and_not_its_message()
    {
        var kind = Walk.Kind(new InvalidOperationException("the model wrote: a crack by Sam's desk", new TimeoutException("Sam's desk")));

        Assert.Equal("InvalidOperationException from TimeoutException", kind);
        Assert.Equal("ArgumentException", Walk.Kind(new ArgumentException("Sam's desk")));
    }

    [Fact]
    public void The_log_never_has_the_room()
    {
        var tag = Walk.Tag("k7mpq2xw9a");

        Assert.Equal(8, tag.Length);
        Assert.DoesNotContain("k7mp", tag, StringComparison.Ordinal);
        Assert.Equal(tag, Walk.Tag("k7mpq2xw9a"));
        Assert.NotEqual(tag, Walk.Tag("k7mpq2xw9b"));
    }
}
