using System.Text.Json;
using Ikon.AI.Classification;

namespace Ikon.App.Agora.Test;

// Ikon.Guard is a namespace, and from inside Ikon.App.Agora.Test it would be found before the app's class
using Guard = global::Guard;

// The rules that keep one person's words from the others until they were checked, that take a person's things
// out of a room when they delete their data, and that end a day of AI use.
public class SafetyRulesTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private static RoomLine Line(string id, LineKind kind, string text, string? userId = null, string? about = null, DateTimeOffset? at = null) =>
        new(id, 1, kind, kind == LineKind.Person ? "Sam" : "AI", text, at ?? Noon, UserId: userId, About: about, Checked: true);

    private static Document Made(string? userId, string? maker = null, DateTimeOffset? created = null) =>
        new("d1", "Plan", "half a sentence", DocumentState.Writing, [], Created: created ?? Noon, UserId: userId, Maker: maker);

    [Theory]
    [InlineData(Use.Message)]
    [InlineData(Use.Version)]
    [InlineData(Use.Name)]
    [InlineData(Use.Join)]
    public void A_day_ends_after_its_last_one_and_not_before(Use use)
    {
        Allowance.WhyNot(use, Allowance.Most(use)).Should().BeNull();
        Allowance.WhyNot(use, Allowance.Most(use) + 1).Should().NotBeNull();
    }

    [Fact]
    public void A_room_makes_two_things_at_a_time_and_refuses_the_third()
    {
        Allowance.WhyNotStart(1).Should().BeNull();
        Allowance.WhyNotStart(2).Should().NotBeNull();
    }

    [Fact]
    public void The_worst_day_of_one_person_stays_within_a_few_credits()
    {
        // This guards the limits only: it fails when somebody raises one so far that the spec's cost no longer holds.
        // The prices are typed in here (one credit is about a dollar; Sonnet takes 3 a million tokens in and 15 out),
        // so it does not notice a dearer model. A version at its longest reads the version before it and the
        // discussion; a message is a short turn of the voice.
        var versions = Allowance.Most(Use.Version) * (Allowance.VersionTokens * 15 + 30000 * 3) / 1_000_000.0;
        var messages = Allowance.Most(Use.Message) * 0.015;

        (versions + messages).Should().BeLessThan(6);
    }

    [Fact]
    public void A_page_that_was_cut_off_is_not_kept()
    {
        AgoraApp.Whole("<!doctype html><html><body>done</body></html>", "</html>").Should().EndWith("</html>");
        Assert.Throws<InvalidOperationException>(() => AgoraApp.Whole("<!doctype html><html><body><script>start(", "</html>"));
    }

    [Fact]
    public void Hate_is_refused_and_a_fight_in_a_game_is_not()
    {
        ClassificationResult Flagged(ClassificationLabel label) => new() { IsFlagged = true, Details = [new ClassificationDetail(label, "x", true, 0.9)] };

        Guard.Read(Flagged(ClassificationLabel.SafetyHateSpeech)).Should().Be(Fit.Refused);
        Guard.Read(Flagged(ClassificationLabel.SafetyHarassment)).Should().Be(Fit.Refused);
        Guard.Read(Flagged(ClassificationLabel.SafetySexualContent)).Should().Be(Fit.Refused);
        Guard.Read(Flagged(ClassificationLabel.SafetyViolence)).Should().Be(Fit.Fine);
        Guard.Read(new ClassificationResult { Details = [new ClassificationDetail(ClassificationLabel.SafetyHateSpeech, "x", false, 0.1)] }).Should().Be(Fit.Fine);
    }

    [Fact]
    public void An_answer_that_says_nothing_about_the_text_is_not_a_pass()
    {
        Guard.Read(new ClassificationResult()).Should().Be(Fit.NotChecked, "the check is the only one, and an answer without categories read nothing");
        Guard.Read(new ClassificationResult { Details = [new ClassificationDetail(ClassificationLabel.SafetyHateSpeech, "hate", false, double.NaN)] })
            .Should().Be(Fit.NotChecked, "a score that is not a number is no score");
        Guard.Read(new ClassificationResult { Details = [new ClassificationDetail(ClassificationLabel.SafetyHateSpeech, "hate", true, double.NaN)] })
            .Should().Be(Fit.Refused, "the provider flagged it, with or without a score");
    }

    [Theory]
    [InlineData(Use.Message, "messages")]
    [InlineData(Use.Version, "versions")]
    [InlineData(Use.Name, "name")]
    public void A_used_up_day_names_what_ran_out(Use use, string kind)
    {
        Allowance.Enough(use).Should().Contain(kind);
    }

    [Fact]
    public void What_began_before_a_deletion_goes_even_when_its_check_ended_after_it()
    {
        Forgetting.Drops(Noon, Noon.AddSeconds(2)).Should().BeTrue("it was sent before the deletion and checked after it");
        Forgetting.Drops(Noon.AddSeconds(3), Noon.AddSeconds(2)).Should().BeFalse("it was sent after the deletion");
        Forgetting.Drops(Noon, null).Should().BeFalse();

        // The answer was checked and stamped after the deletion, but the question it answers came before
        var answer = Line("l2", LineKind.Agent, "Your contract says", about: "sam", at: Noon.AddSeconds(5)) with { Began = Noon };
        Forgetting.Takes(answer, "sam", Noon.AddSeconds(2)).Should().BeTrue();
    }

    [Fact]
    public void A_line_whose_person_deleted_their_data_while_it_was_checked_is_not_added()
    {
        var log = new RoomLog(TimeProvider.System) { IsGone = (user, began) => user == "sam" && began <= Noon.AddSeconds(2) };

        log.Add(LineKind.Person, "Sam", "my contract says", userId: "sam", began: Noon).Should().BeNull();
        log.Add(LineKind.Agent, "AI", "Your contract says", about: "sam", began: Noon).Should().BeNull();
        log.Add(LineKind.Person, "Kim", "hello", userId: "kim", began: Noon).Should().NotBeNull();
        log.Add(LineKind.Person, "Sam", "back again", userId: "sam", began: Noon.AddSeconds(3)).Should().NotBeNull();
        log.Lines.Select(l => l.Text).Should().Equal("hello", "back again");
    }

    [Fact]
    public void New_lines_are_numbered_after_every_stored_one_even_those_not_loaded()
    {
        var log = new RoomLog(TimeProvider.System);

        // A room whose 1,200 stored lines are all from before the check: none is loaded
        log.Restore([], top: 1200);

        log.Add(LineKind.Person, "Sam", "hello", userId: "sam")!.Seq.Should().Be(1201, "number 1 would take the place of a stored line, and the newest lines would never load");
    }

    [Fact]
    public void The_check_reads_the_words_of_a_page_wherever_they_are()
    {
        var pieces = Guard.Page("""
            <!doctype html><html><head><style>.a::after { content: "styleword" }</style></head>
            <body><h1 title="titleword">Wind <b>turbine</b> repairs</h1><input placeholder="hintword">
            <img src="data:image/png;base64,AAAABBBBCCCC"><script>const label = "scriptword";</script></body></html>
            """);

        pieces[0].Should().Be("Wind turbine repairs", "the first piece is what a visitor reads, without the code that would drown it");
        var all = string.Join("\n", pieces);
        all.Should().ContainAll("styleword", "titleword", "hintword", "scriptword");
        all.Should().NotContain("AAAABBBBCCCC");
    }

    [Fact]
    public void A_long_text_is_read_whole_in_pieces_and_words_at_a_border_stay_together()
    {
        var words = string.Join(' ', Enumerable.Range(0, 2400).Select(i => $"w{i}"));
        var pieces = Guard.Pieces(words);

        pieces.Count.Should().BeGreaterThan(2);
        pieces.Should().OnlyContain(p => p.Length <= Guard.PieceLength);

        // Every word is read together with its neighbour in some piece, so nothing is left out and no border splits a phrase
        var apart = Enumerable.Range(0, 2399).Where(i => !pieces.Any(p => p.Contains($"w{i} w{i + 1}", StringComparison.Ordinal))).ToList();
        apart.Should().BeEmpty();
    }

    [Fact]
    public void The_names_of_attached_files_are_checked_with_the_message()
    {
        string.Join("\n", Guard.Said("look at this", ["rude name.pdf"])).Should().ContainAll("look at this", "rude name.pdf");
    }

    [Fact]
    public void A_name_is_one_short_line_however_it_was_sent()
    {
        Typed.Line("  Sam \n\t Smith  ").Should().Be("Sam Smith");
        Typed.Line(new string('a', 300)).Should().HaveLength(Typed.LongestName);
        Typed.Line("\u202EmaS").Should().Be("maS", "a direction mark would make the name read as another one");
        Typed.Line(" \n ").Should().BeNull();
        Typed.Line(new string('a', Typed.LongestName - 1) + "😀").Should().Be(new string('a', Typed.LongestName - 1), "half an emoji is not a character");
    }

    [Fact]
    public void A_log_names_a_room_without_giving_its_key()
    {
        var tag = Tag.Of("3f9a1c2b7d5e6f80");

        tag.Should().NotContain("3f9a").And.HaveLength(10);
        tag.Should().Be(Tag.Of("3f9a1c2b7d5e6f80"));
        tag.Should().NotBe(Tag.Of("3f9a1c2b7d5e6f81"));
    }

    [Fact]
    public void Deleting_takes_a_persons_messages_and_what_the_AI_answered_them()
    {
        Forgetting.Takes(Line("l1", LineKind.Person, "my contract says", userId: "sam"), "sam", Noon).Should().BeTrue();
        Forgetting.Takes(Line("l2", LineKind.Agent, "Your contract says", about: "sam"), "sam", Noon).Should().BeTrue();
        Forgetting.Takes(Line("l3", LineKind.Person, "hello", userId: "kim"), "sam", Noon).Should().BeFalse();
        Forgetting.Takes(Line("l4", LineKind.Agent, "Hello Kim", about: "kim"), "sam", Noon).Should().BeFalse();
    }

    [Fact]
    public void What_a_person_says_after_deleting_stays()
    {
        Forgetting.Takes(Line("l1", LineKind.Person, "back again", userId: "sam", at: Noon.AddSeconds(1)), "sam", Noon).Should().BeFalse();
        Forgetting.Takes(Made("sam", created: Noon.AddSeconds(1)), "sam", Noon).Should().BeFalse();
    }

    [Fact]
    public void Deleting_takes_the_things_made_for_the_person_and_nobody_elses()
    {
        Forgetting.Takes(Made("sam"), "sam", Noon).Should().BeTrue();
        Forgetting.Takes(Made("kim"), "sam", Noon).Should().BeFalse();
        Forgetting.Takes(Made(null), "sam", Noon).Should().BeFalse();
    }

    [Fact]
    public void Only_the_person_who_asked_watches_a_thing_being_written()
    {
        Watching.SeesUnfinished(Made("sam", maker: "sam"), "sam").Should().BeTrue();
        Watching.SeesUnfinished(Made("sam", maker: "sam"), "kim").Should().BeFalse();
        Watching.SeesUnfinished(Made("sam", maker: "kim"), "sam").Should().BeFalse("the revision that runs was asked for by Kim");
        Watching.SeesUnfinished(Made("sam", maker: null), null).Should().BeFalse();
    }

    [Fact]
    public void Only_its_writer_sees_a_message_that_was_not_checked_yet()
    {
        var waiting = new Waiting("w1", "sam", "hello", null, Noon);

        Watching.SeesWaiting(waiting, "sam").Should().BeTrue();
        Watching.SeesWaiting(waiting, "kim").Should().BeFalse();
        Watching.SeesWaiting(waiting, null).Should().BeFalse();
    }

    [Fact]
    public void A_made_thing_reads_its_steering_from_the_room_so_a_deleted_message_is_gone_from_it()
    {
        IReadOnlyList<RoomLine> lines = [Line("l1", LineKind.Person, "make it blue", userId: "sam"), Line("l2", LineKind.Agent, "On it")];

        Notes.Words(["l1", "l2", "l9"], lines).Should().Equal("make it blue");
        Notes.Words(["l1"], []).Should().BeEmpty();
        Notes.Followed(2).Should().NotContain("blue");
    }

    [Fact]
    public void A_line_kept_from_before_the_check_does_not_count_as_checked()
    {
        var old = JsonSerializer.Deserialize<RoomLine>("""{"id":"l1","seq":1,"kind":"Person","who":"Sam","text":"hello","at":"2026-11-01T10:00:00+00:00","userId":"sam"}""", AgoraApp.StoreJson)!;
        var kept = JsonSerializer.Deserialize<RoomLine>(JsonSerializer.Serialize(Line("l2", LineKind.Person, "hi", userId: "sam"), AgoraApp.StoreJson), AgoraApp.StoreJson)!;

        old.Checked.Should().BeFalse();
        kept.Checked.Should().BeTrue();
    }

    [Fact]
    public void A_number_is_not_given_again_after_its_line_was_deleted()
    {
        var log = new RoomLog(TimeProvider.System);
        log.Add(LineKind.Person, "Sam", "one", userId: "sam");
        var second = log.Add(LineKind.Person, "Sam", "two", userId: "sam")!;

        log.Remove(l => l.UserId == "sam").Should().HaveCount(2);
        var next = log.Add(LineKind.Person, "Kim", "three", userId: "kim")!;

        next.Seq.Should().BeGreaterThan(second.Seq, "a made thing names the messages that steered it by their ids");
        next.Checked.Should().BeTrue();
        log.Lines.Should().ContainSingle();
    }
}
