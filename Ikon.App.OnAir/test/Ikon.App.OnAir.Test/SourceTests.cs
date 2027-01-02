public class SampleTests
{
    [Fact]
    public void Every_line_of_the_sample_programme_is_held_by_the_passages_of_its_segment()
    {
        Assert.Equal(Sample.Order.Count, Sample.Script.Count);

        for (var i = 0; i < Sample.Order.Count; i++)
        {
            var facts = Grounding.OfSource(Sample.Source.TextsOf(Sample.Order[i].Passages));
            Assert.Null(RunningOrder.WhyNotTitle(Sample.Order[i].Title, Sample.Source, Sample.Order[i].Passages));

            foreach (var line in Sample.Script[i])
            {
                Assert.True(Lines.WhyNotSay(line.Words, facts) == null, $"\"{line.Words}\": {Lines.WhyNotSay(line.Words, facts)}");
            }
        }
    }

    [Fact]
    public void A_sample_line_with_one_figure_changed_is_refused()
    {
        var facts = Grounding.OfSource(Sample.Source.TextsOf(Sample.Order[0].Passages));
        var line = Sample.Script[0][0].Words;
        Assert.Contains("48.2", line, StringComparison.Ordinal);
        Assert.NotNull(Lines.WhyNotSay(line.Replace("48.2", "48.3", StringComparison.Ordinal), facts));
    }

    [Fact]
    public void A_line_is_held_to_its_own_segment_and_not_to_the_whole_document()
    {
        // The debt is in the last segment's passages, so the first segment may not quote it
        var first = Grounding.OfSource(Sample.Source.TextsOf(Sample.Order[0].Passages));
        var last = Grounding.OfSource(Sample.Source.TextsOf(Sample.Order[3].Passages));
        const string line = "Net debt was 22 million euros.";
        Assert.NotNull(Lines.WhyNotSay(line, first));
        Assert.Null(Lines.WhyNotSay(line, last));
    }

    [Fact]
    public void The_sample_has_one_passage_for_each_paragraph_and_every_segment_names_passages_that_exist()
    {
        Assert.Equal(7, Sample.Source.Passages.Count);
        Assert.All(Sample.Order.SelectMany(s => s.Passages), n => Assert.NotNull(Sample.Source.Find(n)));
    }

    [Fact]
    public void A_line_read_from_the_sample_is_held_by_its_passages()
    {
        foreach (var segment in Sample.Order)
        {
            var facts = Grounding.OfSource(Sample.Source.TextsOf(segment.Passages));

            for (var turn = 0; turn < 12; turn++)
            {
                foreach (var host in new[] { Host.Explainer, Host.Doubter })
                {
                    var (words, passage) = Plain.Read(Sample.Source, segment, host, turn);
                    Assert.True(Lines.WhyNotSay(words, facts) == null, $"\"{words}\": {Lines.WhyNotSay(words, facts)}");
                    Assert.Contains(passage, segment.Passages);
                }
            }
        }
    }

    [Fact]
    public void A_sentence_with_an_address_is_never_read_out_and_a_title_that_is_one_is_not_said()
    {
        var source = new Source("Refunds", "", [new Passage(1, "Refunds are paid within 30 days. Claim yours at evil-site.se today. Write to press@northgate.io for more. See bit.ly/abc as well.")]);
        var segment = new Segment("Refunds", 60, [1]);

        for (var turn = 0; turn < 12; turn++)
        {
            Assert.EndsWith("Refunds are paid within 30 days.", Plain.Read(source, segment, Host.Explainer, turn).Words, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("example.com", Plain.Welcome("example.com: Home"), StringComparison.Ordinal);
        Assert.Contains("Quarterly report", Plain.Welcome("Quarterly report"), StringComparison.Ordinal);

        // A page's own text loses its addresses before it becomes passages
        Assert.Equal("Claim your refund at today, or write to", Sources.CleanLine("Claim your refund at evil-site.com/now today, or write to help@evil-site.com"));
        Assert.Equal("Costs rose. Revenue fell 4.5 percent, i.e. a lot.", Sources.CleanLine("Costs rose.Revenue fell 4.5 percent, i.e. a lot."));
    }

    [Fact]
    public void The_lines_around_a_programme_have_nothing_to_check()
    {
        var nothing = new Facts();
        Assert.Null(Lines.WhyNotSay(Plain.Goodbye, nothing));
        Assert.Null(Lines.WhyNotSay(Plain.CantAnswerNow, nothing));
        Assert.Null(Lines.WhyNotSay(Plain.NoAdvice, nothing));
        Assert.Null(Lines.WhyNotSay(Plain.NotInDocument, nothing));
        Assert.Null(Lines.WhyNotSay(Plain.BackToIt, nothing));

        for (var i = 0; i < 3; i++)
        {
            Assert.Null(Lines.WhyNotSay(Plain.Bridge(i), nothing));
        }
    }

    [Fact]
    public void A_long_sentence_is_read_only_as_far_as_one_breath_goes()
    {
        var sentence = string.Join(' ', Enumerable.Range(1, 90).Select(i => $"word{i}"));
        Assert.True(Lines.WordCount(Plain.Short(sentence)) <= Lines.MostWords);
    }
}

public class SourceTests
{
    [Fact]
    public void Text_is_split_at_blank_lines_and_a_heading_goes_with_what_follows()
    {
        var paragraph = string.Join(' ', Enumerable.Repeat("This sentence is about the plan and its costs.", 5));
        var (passages, isCut) = Sources.Split($"# Costs\n\n{paragraph}\n\n{paragraph}\n\n---\n\n{paragraph}");
        Assert.False(isCut);
        Assert.Equal(3, passages.Count);
        Assert.StartsWith("Costs. This sentence", passages[0].Text, StringComparison.Ordinal);
        Assert.Equal([1, 2, 3], passages.Select(p => p.Number));
    }

    [Fact]
    public void A_long_paragraph_is_split_at_the_end_of_a_sentence()
    {
        var (passages, _) = Sources.Split(string.Join(' ', Enumerable.Range(1, 60).Select(i => $"Sentence number {i} is here.")));
        Assert.True(passages.Count > 1);
        Assert.All(passages, p => Assert.EndsWith(".", p.Text, StringComparison.Ordinal));
        Assert.All(passages, p => Assert.True(p.Text.Length <= 700));
    }

    [Fact]
    public void Marks_addresses_and_the_quoting_marks_are_taken_out()
    {
        var line = Sources.CleanLine("## **Read** [the report](https://evil.example/x) at www.evil.example «now» ![pic](http://x.example/p.png)");
        Assert.Equal("Read the report at \"now\"", line);
    }

    [Fact]
    public void A_heading_or_caption_on_its_own_line_does_not_run_into_the_text_below_it()
    {
        var text = string.Join(' ', Enumerable.Repeat("There are two common approaches to flow measurement.", 4));
        var (passages, _) = Sources.Split($"Types of metering technologies\n{text}\n\nA typical water meter\n{text}");
        Assert.StartsWith("Types of metering technologies. There are two", passages[0].Text, StringComparison.Ordinal);
        Assert.StartsWith("A typical water meter. There are two", passages[1].Text, StringComparison.Ordinal);

        // A sentence that only wraps to the next line stays one sentence
        Assert.Contains("the volume of water used by homes", Sources.Split($"Meters measure the volume of water used by\nhomes and by shops. {text}").Passages[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_marks_of_footnotes_are_taken_out()
    {
        Assert.Equal("Meters are read in litres, as a rule.", Sources.CleanLine("Meters are read in litres,[1] as a rule.[citation needed][edit]"));
        Assert.Equal(12000m, Assert.Single(Grounding.Of(Sources.CleanLine("It cost 12,000[3] euros.")).Figures));
    }

    [Fact]
    public void What_is_too_long_is_cut_and_said_to_be()
    {
        var (passages, isCut) = Sources.Split(string.Join("\n\n", Enumerable.Range(1, 400).Select(i => string.Join(' ', Enumerable.Repeat($"Paragraph {i} goes on.", 8)))));
        Assert.True(isCut);
        Assert.True(passages.Count <= Sources.MostPassages);
        Assert.True(passages.Sum(p => p.Text.Length) <= Sources.Longest);

        // Too many letters in few enough passages
        var sentence = "This sentence is here to fill the page with words. ";
        var (few, isTooLong) = Sources.Split(string.Join("\n\n", Enumerable.Repeat(string.Concat(Enumerable.Repeat(sentence, 22)), 24)));
        Assert.True(isTooLong);
        Assert.True(few.Count < Sources.MostPassages);
        Assert.True(few.Sum(p => p.Text.Length) <= Sources.Longest);
    }

    [Fact]
    public void A_text_that_fills_the_field_is_taken_for_cut()
    {
        // A longer file is cut to the field's limit before anything looks at it, so the limit itself is the sign
        Assert.True(Sources.IsFull(new string('a', Sources.Longest)));
        Assert.False(Sources.IsFull(new string('a', Sources.Longest - 1)));
    }

    [Fact]
    public void Text_without_sentence_ends_is_split_at_words_and_none_of_it_is_lost()
    {
        var words = Enumerable.Range(1, 900).Select(i => $"word{i}").ToList();
        var (passages, isCut) = Sources.Split(string.Join(' ', words));
        Assert.False(isCut);
        Assert.True(passages.Count > 5);
        Assert.All(passages, p => Assert.True(p.Text.Length <= 1300));
        Assert.Equal(words, passages.SelectMany(p => p.Text.Split(' ')));
    }

    [Fact]
    public void Text_that_only_wraps_gets_no_full_stop_in_the_middle_of_a_sentence()
    {
        var rest = string.Join(' ', Enumerable.Repeat("The terms are set out below in full.", 5));
        Assert.Contains("the contract with Northgate Holdings ends in May", Sources.Split($"We note that the contract with\nNorthgate Holdings ends in May.\n{rest}").Passages[0].Text, StringComparison.Ordinal);
        Assert.Contains("came from Tarnholt. Northgate Holdings said so and the terms follow", Sources.Split($"Most of it came from Tarnholt.\nNorthgate Holdings said so and the terms follow\nBelow that the contract is set out in full. {rest}").Passages[0].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("follow. Below", Sources.Split($"Most of it came from Tarnholt.\nNorthgate Holdings said so and the terms follow\nBelow that the contract is set out in full. {rest}").Passages[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_few_words_are_not_a_document()
    {
        Assert.NotNull(Sources.WhyNot(Sources.Split("Hello there.").Passages));
        Assert.Null(Sources.WhyNot(Sample.Source.Passages));
    }

    [Theory]
    [InlineData("https://example.org/report", "example.org")]
    [InlineData("www.Example.org/a?b=c#frag", "example.org")]
    [InlineData("http://news.example.co.uk/x", "news.example.co.uk")]
    public void A_link_to_a_public_page_is_read_over_https_and_named_by_its_site(string typed, string site)
    {
        var (link, name, whyNot) = Sites.Read(typed);
        Assert.Null(whyNot);
        Assert.Equal(site, name);
        Assert.Equal("https", link!.Scheme);
        Assert.Equal("", link.Fragment);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a link")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.org/x")]
    [InlineData("http://127.0.0.1/admin")]
    [InlineData("http://[::1]/")]
    [InlineData("http://localhost/x")]
    [InlineData("http://intranet/x")]
    [InlineData("http://printer.local/x")]
    [InlineData("http://service.internal/x")]
    [InlineData("https://user:pass@example.org/")]
    [InlineData("https://example.org:8443/")]
    [InlineData("https://2130706433/")]
    [InlineData("https://exa mple.org/")]
    public void Anything_else_is_not_read(string typed)
    {
        var (link, _, whyNot) = Sites.Read(typed);
        Assert.Null(link);
        Assert.NotNull(whyNot);
    }

    [Fact]
    public void The_passage_that_a_question_is_about_is_found()
    {
        Assert.Equal(6, Retrieval.Best(Sample.Source, "How much debt does the company have?")[0].Number);
        Assert.Equal(3, Retrieval.Best(Sample.Source, "why did fuel cost more")[0].Number);
        Assert.Empty(Retrieval.Best(Sample.Source, "zebra xylophone"));
        Assert.True(Retrieval.Best(Sample.Source, "costs revenue profit debt fuel drivers").Count <= 3);
    }

    [Fact]
    public void The_passage_of_a_segment_that_a_line_is_about_is_lit()
    {
        Assert.Equal(5, Retrieval.Lit(Sample.Source, [4, 5], "On-time delivery slipped and complaints rose."));
        Assert.Equal(4, Retrieval.Lit(Sample.Source, [4, 5], "The sorting centre opened in August."));
        Assert.Equal(4, Retrieval.Lit(Sample.Source, [4, 5], "Hm."));
    }
}

public class StudioTests
{
    [Fact]
    public void Only_the_host_and_invited_listeners_may_break_in()
    {
        var audience = new Audience();
        audience.Arrive("host", isHost: true);
        audience.Arrive("kim");
        audience.Arrive("lee");
        Assert.Null(audience.Find("host"));
        Assert.Equal(1, audience.Find("kim")!.Number);
        Assert.Null(audience.WhyNotBreakIn("host", "host"));
        Assert.NotNull(audience.WhyNotBreakIn("kim", "host"));
        Assert.NotNull(audience.WhyNotBreakIn("stranger", "host"));
        Assert.NotNull(audience.WhyNotBreakIn("", ""));

        Assert.True(audience.Invite(audience.Find("kim")!.Number, true));
        Assert.Null(audience.WhyNotBreakIn("kim", "host"));
        Assert.NotNull(audience.WhyNotBreakIn("lee", "host"));

        Assert.True(audience.Invite(audience.Find("kim")!.Number, false));
        Assert.NotNull(audience.WhyNotBreakIn("kim", "host"));
        Assert.False(audience.Invite(99, true));
    }

    [Fact]
    public void An_invited_listener_who_reloads_is_still_invited_and_one_who_deleted_their_data_is_not()
    {
        var audience = new Audience();
        audience.Arrive("kim");
        audience.Invite(1, true);
        audience.Leave("kim");
        Assert.Equal(0, audience.Here("host"));
        audience.Arrive("kim");
        Assert.Null(audience.WhyNotBreakIn("kim", "host"));
        Assert.Equal(1, audience.Here("host"));

        audience.Forget("kim");
        audience.Arrive("kim");
        Assert.NotNull(audience.WhyNotBreakIn("kim", "host"));
    }

    [Fact]
    public void A_press_takes_no_more_than_its_longest()
    {
        var press = new Press(rate: 100, channels: 1, TimeSpan.FromSeconds(2));
        press.Add(new float[20]);
        Assert.False(press.IsWorthHearing);
        press.Add(new float[150]);
        Assert.False(press.IsCutOff);
        press.Add(new float[150]);
        Assert.True(press.IsCutOff);
        Assert.Equal(200, press.Sound().Length);
    }

    [Fact]
    public void The_floor_is_free_only_when_every_hold_has_been_given_back()
    {
        var air = new Air();
        air.Put(isOn: true);
        var first = air.Take("kim")!.Value;
        var second = air.Take("lee")!.Value;
        var free = air.FloorFree!;
        Assert.False(air.Give(first));
        Assert.False(free.IsCompleted);
        Assert.False(air.Give(first));
        Assert.True(air.IsFloorTaken);
        Assert.True(air.Give(second));
        Assert.True(free.IsCompleted);
        Assert.False(air.IsFloorTaken);
    }

    [Fact]
    public void A_hold_of_an_earlier_moment_does_not_free_the_floor_under_somebody_else()
    {
        // The programme stopped waiting for a press that never ended, and somebody else took the floor
        var air = new Air();
        air.Put(isOn: true);
        var stale = air.Take("kim")!.Value;
        air.GiveUp();
        Assert.False(air.Holds(stale));
        var held = air.Take("lee")!.Value;
        Assert.False(air.Give(stale));
        Assert.True(air.IsFloorTaken);
        Assert.Null(air.Begin(air.Programme));

        // Another programme was put on while the first person's words were being recognised
        var old = air.Take("kim")!.Value;
        var number = air.Put(isOn: true);
        var theirs = air.Take("sam")!.Value;
        Assert.False(air.Give(old));
        Assert.False(air.Give(held));
        Assert.True(air.Holds(theirs));
        Assert.Null(air.Begin(number));
        Assert.Null(air.BeginFor(old));
        Assert.True(air.Give(theirs));
        Assert.NotNull(air.Begin(number));
    }

    [Fact]
    public void Nothing_plays_after_the_programme_stops_or_changes_and_no_line_of_an_earlier_programme_starts()
    {
        var air = new Air();
        var first = air.Put(isOn: true);
        var line = air.Begin(first)!.Value;
        Assert.True(air.MayPlay(line));

        // A ready line for somebody who has the floor, and then the host presses "Stop"
        var hold = air.Take("kim")!.Value;
        Assert.False(air.MayPlay(line));
        var bridge = air.BeginFor(hold)!.Value;
        air.Stop();
        Assert.False(air.MayPlay(bridge));
        Assert.False(air.IsPlaying);
        Assert.Null(air.Begin(first));
        Assert.Null(air.BeginFor(hold));
        Assert.Null(air.Take("kim"));

        // A turn that was written for the first programme comes back after the second was put on
        var second = air.Put(isOn: true);
        Assert.Null(air.Begin(first));
        Assert.NotNull(air.Begin(second));

        // A programme that waits for its host plays nothing
        var waiting = air.Put(isOn: false);
        Assert.Null(air.Begin(waiting));
    }

    [Fact]
    public void Whoever_breaks_in_ends_the_ready_line_said_to_the_person_before_them()
    {
        var air = new Air();
        air.Put(isOn: true);
        var first = air.Take("kim")!.Value;
        var bridge = air.BeginFor(first)!.Value;
        Assert.True(air.MayPlay(bridge));
        air.Take("lee");
        Assert.False(air.MayPlay(bridge));
    }

    [Fact]
    public void No_hold_of_somebody_who_deleted_their_data_counts()
    {
        var air = new Air();
        air.Put(isOn: true);
        var kim = air.Take("kim")!.Value;
        var lee = air.Take("lee")!.Value;
        Assert.False(air.Forget("kim"));
        Assert.False(air.Holds(kim));
        Assert.Null(air.BeginFor(kim));
        Assert.True(air.Holds(lee));
        Assert.True(air.Forget("lee"));
        Assert.False(air.IsFloorTaken);
    }

    [Fact]
    public void A_line_without_a_voice_stays_for_what_is_left_of_its_reading_time()
    {
        var line = string.Join(' ', Enumerable.Repeat("words", 20));
        var whole = Saying.ReadingTime(line);
        Assert.True(whole > TimeSpan.FromSeconds(5));
        Assert.Equal(whole, Saying.StillToRead(line, TimeSpan.Zero));

        // A voice that failed after two seconds, or a listener who turned the sound off, leaves the rest
        Assert.Equal(whole - TimeSpan.FromSeconds(2), Saying.StillToRead(line, TimeSpan.FromSeconds(2)));
        Assert.Equal(TimeSpan.Zero, Saying.StillToRead(line, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void People_who_left_without_an_invitation_do_not_keep_newcomers_out_of_the_list()
    {
        var audience = new Audience();

        for (var i = 0; i < Audience.MostListed; i++)
        {
            audience.Arrive($"visitor{i}");
        }

        audience.Invite(1, true);
        audience.Leave("visitor0");
        audience.Leave("visitor1");
        audience.Arrive("newcomer");
        Assert.NotNull(audience.Find("newcomer"));
        Assert.True(audience.Invite(audience.Find("newcomer")!.Number, true));

        // Whoever was invited keeps their place, and whoever is still here does too
        Assert.NotNull(audience.Find("visitor0"));
        Assert.Null(audience.Find("visitor1"));
        audience.Arrive("another");
        Assert.Null(audience.Find("another"));
        Assert.Equal(Audience.MostListed, audience.Listeners.Count);
    }

    [Fact]
    public void The_day_has_a_limit_for_everything_that_costs_money()
    {
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
            Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
        }
    }

    [Fact]
    public async Task Nothing_that_began_before_a_deletion_is_written_after_it()
    {
        var keeping = new Keeping();
        var began = DateTimeOffset.UtcNow;
        await keeping.ForgetAsync("sam", began.AddSeconds(5), () => Task.CompletedTask);
        Assert.Null(await keeping.KeepAsync<string>("sam", began, () => Task.FromResult<string?>("written")));
        Assert.Equal("written", await keeping.KeepAsync<string>("sam", began.AddSeconds(6), () => Task.FromResult<string?>("written")));
        Assert.Equal("written", await keeping.KeepAsync<string>("kim", began, () => Task.FromResult<string?>("written")));
    }
}
