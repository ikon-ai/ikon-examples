public class BookTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);

    private static Said Piece(string id, long seq, string words, Check check = Check.Passed, string sitting = "s1") => new(id, sitting, seq, words, "", null, check, Day, false);

    private static Sentence Line(string id, string said, int n, string text, Chapter chapter, int first = 0, int last = 0, int? year = null, bool isQuote = false, bool isOut = false) =>
        new(id, said, n, text, first, last, chapter, year, null, isQuote, isOut);

    [Fact]
    public void A_reader_gets_only_what_the_safety_check_passed_and_the_teller_gets_all_with_a_mark()
    {
        Said[] saids = [Piece("a", 1, "one"), Piece("b", 2, "two", Check.Unchecked), Piece("c", 3, "three", Check.Refused)];
        Sentence[] sentences = [Line("a1", "a", 0, "One.", Chapter.Work), Line("b1", "b", 0, "Two.", Chapter.Work), Line("c1", "c", 0, "Three.", Chapter.Work)];

        var reader = Books.Compose("Ann", saids, sentences, forReader: true);
        var teller = Books.Compose("Ann", saids, sentences, forReader: false);

        Assert.Equal(["a1"], reader.Chapters.SelectMany(c => c.Paragraphs).SelectMany(p => p).Select(l => l.Id));
        Assert.Equal(0, reader.Hidden);
        Assert.Equal(3, teller.Sentences);
        Assert.Equal(2, teller.Hidden);
        Assert.Equal([false, true, true], teller.Chapters.SelectMany(c => c.Paragraphs).SelectMany(p => p).Select(l => l.IsHidden));
    }

    [Fact]
    public void A_reader_cannot_open_the_spoken_words_of_what_was_not_passed()
    {
        var said = Piece("b", 1, "we went home", Check.Unchecked);
        var sentence = Line("b1", "b", 0, "We went home.", Chapter.Work, 0, 2);

        Assert.Null(Books.Trace(sentence, said, "", forReader: true));
        Assert.NotNull(Books.Trace(sentence, said, "", forReader: false));
    }

    [Fact]
    public void A_sentence_taken_out_is_in_nobodys_book_and_a_pull_quote_is_never_one_that_readers_do_not_get()
    {
        Said[] saids = [Piece("a", 1, "x", Check.Unchecked), Piece("b", 2, "y")];
        Sentence[] sentences =
        [
            Line("a1", "a", 0, "This one has not been checked at all.", Chapter.Work, isQuote: true),
            Line("b1", "b", 0, "This one was taken out by the teller.", Chapter.Work, isQuote: true, isOut: true),
            Line("b2", "b", 1, "This one may stand alone on a page.", Chapter.Work, isQuote: true),
        ];

        var teller = Books.Compose("", saids, sentences, forReader: false);

        Assert.Equal(2, teller.Sentences);
        Assert.Equal("This one may stand alone on a page.", teller.Chapters.Single().Quote);
        Assert.Null(Books.Trace(sentences[1], saids[1], "", forReader: false));
    }

    private const string Told = "We lived in Whitby. My son, well, he was in prison for a year. Then we moved to Leeds.";

    // The teller took the middle sentence out
    private static readonly Sentence[] ToldSentences =
    [
        Line("a0", "a", 0, "We lived in Whitby.", Chapter.Moving, 0, 3),
        Line("a1", "a", 1, "He was in prison for a year.", Chapter.Family, 7, 13, isOut: true),
        Line("a2", "a", 2, "Then we moved to Leeds.", Chapter.Moving, 14, 18),
    ];

    [Fact]
    public void A_sentence_the_teller_took_out_is_gone_for_readers_also_from_the_spoken_words_of_its_neighbours()
    {
        var read = Books.ForReaders([Piece("a", 1, Told)], ToldSentences, []);

        var said = Assert.Single(read.Saids);
        Assert.Equal("We lived in Whitby. Then we moved to Leeds.", said.Words);
        Assert.Equal(["a0", "a2"], read.Sentences.Select(s => s.Id));

        // A tap on either neighbour shows its own stretch, and nothing of the sentence between them or of the words that led up to it
        var first = Books.Trace(read.Sentences[0], said, "", forReader: true)!;
        var last = Books.Trace(read.Sentences[1], said, "", forReader: true)!;
        Assert.Equal(("", "We lived in Whitby", ". Then we moved to Leeds."), (first.Before, first.Used, first.After));
        Assert.Equal(("We lived in Whitby. ", "Then we moved to Leeds", "."), (last.Before, last.Used, last.After));
        Assert.All(new[] { first, last }, source => Assert.DoesNotContain("prison", source.Before + source.Used + source.After, StringComparison.Ordinal));
        Assert.All(new[] { first, last }, source => Assert.DoesNotContain("son", source.Before + source.Used + source.After, StringComparison.Ordinal));

        // The teller's own page still has all of it
        Assert.Contains("prison", Books.Trace(ToldSentences[0], Piece("a", 1, Told), "", forReader: false)!.After, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sentence_taken_out_at_the_end_takes_what_trails_after_it_and_a_passage_with_nothing_left_is_gone()
    {
        Sentence[] sentences =
        [
            Line("a0", "a", 0, "We lived in Whitby.", Chapter.Moving, 0, 3),
            Line("a1", "a", 1, "He was in prison.", Chapter.Family, 4, 7, isOut: true),
            Line("b0", "b", 0, "He was in prison.", Chapter.Family, 0, 3, isOut: true),
        ];

        var read = Books.ForReaders([Piece("a", 1, "We lived in Whitby. He was in prison, you know, for theft."), Piece("b", 2, "He was in prison.")], sentences, []);

        Assert.Equal("We lived in Whitby.", Assert.Single(read.Saids).Words);
        Assert.Equal("a0", Assert.Single(read.Sentences).Id);
    }

    [Fact]
    public void A_passage_whose_sentences_overlap_is_not_given_to_readers_once_one_is_taken_out()
    {
        Sentence[] sentences = [Line("a0", "a", 0, "We lived in Whitby.", Chapter.Moving, 0, 3), Line("a1", "a", 1, "In Whitby he was.", Chapter.Family, 2, 5, isOut: true)];

        var read = Books.ForReaders([Piece("a", 1, "We lived in Whitby he was")], sentences, []);

        Assert.Empty(read.Saids);
        Assert.Empty(read.Sentences);
    }

    [Fact]
    public void A_question_written_from_a_passage_is_shown_to_readers_only_while_they_get_all_of_that_passage()
    {
        var source = Piece("a", 1, Told);
        var whole = Piece("w", 2, "We had a dog.");
        var unread = Piece("u", 3, "He drank.", Check.Refused);
        Said[] saids =
        [
            source, whole, unread,
            Piece("b", 4, "A year.") with { Asked = "How long was he in prison?", AskedFrom = "a" },
            Piece("c", 5, "Rex.") with { Asked = "What was the dog called?", AskedFrom = "w" },
            Piece("d", 6, "Whisky.") with { Asked = "What did he drink?", AskedFrom = "u" },
            Piece("e", 7, "In Whitby.") with { Asked = "Where were you born?" },
        ];
        Sentence[] sentences =
        [
            .. ToldSentences, Line("w0", "w", 0, "We had a dog.", Chapter.Family, 0, 3), Line("u0", "u", 0, "He drank.", Chapter.Family, 0, 1),
            Line("b0", "b", 0, "A year.", Chapter.Family, 0, 1), Line("c0", "c", 0, "Rex.", Chapter.Family, 0, 0), Line("d0", "d", 0, "Whisky.", Chapter.Family, 0, 0), Line("e0", "e", 0, "In Whitby.", Chapter.Childhood, 0, 1),
        ];

        var read = Books.ForReaders(saids, sentences, []).Saids.ToDictionary(s => s.Id, s => s.Asked);

        // Written from a passage with a sentence taken out, and from one the safety check refused: readers get the answer without the question
        Assert.Equal("", read["b"]);
        Assert.Equal("", read["d"]);
        Assert.Equal("What was the dog called?", read["c"]);
        Assert.Equal("Where were you born?", read["e"]);
        Assert.DoesNotContain("u", read.Keys);
    }

    [Fact]
    public void A_readers_page_holds_only_the_readers_questions_that_were_answered_in_what_it_shows()
    {
        FamilyQuestion[] questions = [new("q1", "Maya", "What was Grandad like?"), new("q2", "Tom", "Where was the farm?"), new("q3", "Ann", "Who was Rex?")];
        Said[] saids = [Piece("a", 1, "Thin as a rake.") with { QuestionId = "q1" }, Piece("b", 2, "A dog.", Check.Unchecked) with { QuestionId = "q3" }];
        Sentence[] sentences = [Line("a0", "a", 0, "Thin as a rake.", Chapter.Family, 0, 3), Line("b0", "b", 0, "A dog.", Chapter.Family, 0, 1)];

        var read = Books.ForReaders(saids, sentences, questions);

        Assert.Equal("q1", Assert.Single(read.Questions).Id);
    }

    [Fact]
    public void The_teller_finds_what_they_took_out_and_how_much_no_check_has_read_and_a_reader_finds_neither()
    {
        Said[] saids = [Piece("a", 1, Told), Piece("b", 2, "x", Check.Unchecked), Piece("c", 3, "y", Check.Refused)];
        Sentence[] sentences = [.. ToldSentences, Line("b0", "b", 0, "Unread.", Chapter.Work), Line("c0", "c", 0, "Refused.", Chapter.Work), Line("c1", "c", 1, "Refused and out.", Chapter.Work, isOut: true)];

        var teller = Books.Compose("Ann", saids, sentences, forReader: false);
        var reader = Books.Compose("Ann", saids, sentences, forReader: true);

        Assert.Equal(["a1", "c1"], teller.Out.Select(l => l.Id));
        Assert.Equal("He was in prison for a year.", teller.Out[0].Text);
        Assert.Equal(2, teller.Hidden);
        Assert.Equal(1, teller.Unread);
        Assert.Empty(reader.Out);
        Assert.Equal(0, reader.Unread);
    }

    [Fact]
    public void Chapters_come_in_the_order_of_a_life_and_what_was_said_in_one_piece_is_one_paragraph()
    {
        Said[] saids = [Piece("a", 1, "x"), Piece("b", 2, "y", sitting: "s2")];
        Sentence[] sentences =
        [
            Line("a1", "a", 0, "Later one.", Chapter.Later), Line("a2", "a", 1, "Child one.", Chapter.Childhood), Line("a3", "a", 2, "Child two.", Chapter.Childhood),
            Line("b1", "b", 0, "Child three.", Chapter.Childhood, year: 1950), Line("b2", "b", 1, "Later two.", Chapter.Later, year: 1941),
        ];

        var book = Books.Compose("", saids, sentences, forReader: true);

        Assert.Equal([Chapter.Childhood, Chapter.Later], book.Chapters.Select(c => c.Chapter));
        Assert.Equal([2, 1], book.Chapters[0].Paragraphs.Select(p => p.Count));
        Assert.Equal([1941, 1950], book.Timeline.Select(t => t.Year));
        Assert.Equal(2, book.Sittings);
    }

    [Fact]
    public void The_spoken_words_are_shown_whole_with_the_stretch_the_sentence_came_from()
    {
        const string words = "Um, well, we had a dog, er, called Rex. He bit the postman.";
        var held = Faithful.Hold(words, [new Draft("We had a dog called Rex."), new Draft("He bit the postman.")], Chapter.Childhood, 2026)!;
        var said = Piece("a", 1, words);

        var source = Books.Trace(Line("a1", "a", 0, held[0].Text, Chapter.Childhood, held[0].Span.First, held[0].Span.Last), said, "", forReader: true)!;

        Assert.Equal(words, source.Before + source.Used + source.After);
        Assert.Equal("we had a dog, er, called Rex", source.Used);
    }

    [Fact]
    public void A_safety_answer_without_scores_is_not_a_check()
    {
        Assert.Equal(Check.Unchecked, Friendly.Read([]));
        Assert.Equal(Check.Passed, Friendly.Read([("violence", 0.2), ("hate", 0.0)]));
        Assert.Equal(Check.Refused, Friendly.Read([("violence", 0.2), ("hate", Friendly.Limit)]));
        Assert.Equal(Check.Refused, Friendly.Read([("violence", double.NaN)]));
    }

    [Theory]
    [InlineData(Costly.Talk)]
    [InlineData(Costly.Thought)]
    [InlineData(Costly.Line)]
    [InlineData(Costly.Invite)]
    [InlineData(Costly.Note)]
    public void The_last_of_a_days_allowance_is_given_and_the_one_after_is_not(Costly what)
    {
        Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
        Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
    }

    [Fact]
    public async Task Nothing_that_began_before_a_deletion_is_written_after_it()
    {
        var keeping = new Keeping();
        var began = DateTimeOffset.UtcNow;
        var deleted = began.AddSeconds(5);
        await keeping.ForgetAsync("u", deleted, () => Task.CompletedTask);

        Assert.Null(await keeping.KeepAsync<string>("u", began, () => Task.FromResult<string?>("written")));
        Assert.Equal("written", await keeping.KeepAsync<string>("u", deleted.AddSeconds(1), () => Task.FromResult<string?>("written")));
        Assert.Equal("written", await keeping.KeepAsync<string>("someone else", began, () => Task.FromResult<string?>("written")));
    }

    [Fact]
    public async Task Nothing_is_written_for_an_erased_account_whenever_it_began()
    {
        var keeping = new Keeping();
        var erased = DateTimeOffset.UtcNow;
        await keeping.ForgetAsync("u", erased, () => Task.CompletedTask, isGone: true);

        // The page of an erased account may still be open: what it begins after the erasure is not written either
        Assert.Null(await keeping.KeepAsync<string>("u", erased.AddMinutes(5), () => Task.FromResult<string?>("written")));
        Assert.True(keeping.IsGone("u"));
        Assert.False(keeping.IsGone("someone else"));
        Assert.Equal("written", await keeping.KeepAsync<string>("someone else", erased.AddMinutes(5), () => Task.FromResult<string?>("written")));
    }
}

public class PagesTests
{
    private static BookView Long(int seed)
    {
        var random = new Random(seed);
        string[] words = ["we", "walked", "down", "to", "the", "harbour", "every", "morning", "and", "nobody", "minded", "remembering", "grandmother's"];
        var saids = new List<Said>();
        var sentences = new List<Sentence>();

        for (var s = 0; s < 60; s++)
        {
            saids.Add(new Said($"s{s}", "sit", s, "", "", null, Check.Passed, new DateOnly(2026, 12, 1), false));

            for (var n = 0; n < random.Next(1, 9); n++)
            {
                var text = string.Join(' ', Enumerable.Range(0, random.Next(1, Faithful.LongestSentence)).Select(_ => words[random.Next(words.Length)])) + ".";
                sentences.Add(new Sentence($"s{s}-{n}", $"s{s}", n, text, 0, 0, (Chapter)random.Next(Chapters.All.Count), random.Next(5) == 0 ? 1940 + random.Next(60) : null, null, random.Next(6) == 0, false));
            }
        }

        return Books.Compose("Ann", saids, sentences, forReader: true);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void No_page_holds_more_than_its_lines_and_every_sentence_is_printed_once_in_order(int seed)
    {
        var book = Long(seed);

        var pages = Pages.Lay(book, "Told aloud.");

        Assert.All(pages, p => Assert.True(p.Pieces.Sum(x => x.Lines) <= Pages.LinesOnPage));
        var printed = string.Join(' ', pages.SelectMany(p => p.Pieces).Where(p => p.Kind == PieceKind.Text).Select(p => p.Text));
        var told = string.Join(' ', book.Chapters.SelectMany(c => c.Paragraphs).SelectMany(p => p).Select(l => l.Text));
        Assert.Equal(told, printed);
        Assert.Equal(book.Timeline.Select(t => t.Text), pages.SelectMany(p => p.Pieces).Where(p => p.Kind == PieceKind.TimelineRow).Select(p => p.Text));
    }

    [Fact]
    public void A_chapter_begins_a_page_and_the_numbers_run_on()
    {
        var book = Long(4);

        var pages = Pages.Lay(book, "Told aloud.");

        Assert.All(pages, p => Assert.DoesNotContain(p.Pieces.Skip(1), x => x.Kind is PieceKind.ChapterTitle or PieceKind.TimelineTitle));
        Assert.Equal(book.Chapters.Count, pages.Count(p => p.Pieces[0].Kind == PieceKind.ChapterTitle));
        Assert.Equal(PieceKind.Cover, pages[0].Pieces[0].Kind);
        Assert.Equal(PieceKind.Colophon, pages[^1].Pieces[0].Kind);
        var numbers = pages.Where(p => p.Number > 0).Select(p => p.Number).ToList();
        Assert.Equal(Enumerable.Range(3, numbers.Count), numbers);
    }

    [Fact]
    public void A_single_line_is_not_left_alone_at_the_top_of_a_page()
    {
        // The first paragraph nearly fills the page under the title, and the second has two lines for the page and one that would go over.
        // Six of "harbour" or of "morning" fill a line of 48 letters
        var filler = string.Join(' ', Enumerable.Repeat("harbour", (Pages.LinesOnPage - 7 - 1 - 3) * 6)) + ".";
        var saids = new[] { new Said("a", "s", 1, "", "", null, Check.Passed, new DateOnly(2026, 12, 1), false), new Said("b", "s", 2, "", "", null, Check.Passed, new DateOnly(2026, 12, 1), false) };
        var sentences = new[]
        {
            new Sentence("a0", "a", 0, filler, 0, 0, Chapter.Work, null, null, false, false),
            new Sentence("b0", "b", 0, string.Join(' ', Enumerable.Repeat("morning", 12)) + ".", 0, 0, Chapter.Work, null, null, false, false),
            new Sentence("b1", "b", 1, "He laughed.", 0, 0, Chapter.Work, null, null, false, false),
        };
        var book = Books.Compose("Ann", saids, sentences, forReader: true);

        var pages = Pages.Lay(book, "Told aloud.");

        var texts = pages.SelectMany(p => p.Pieces).Where(p => p.Kind == PieceKind.Text).Select(p => p.Text).ToList();
        Assert.DoesNotContain("He laughed.", texts);
        Assert.Contains(texts, t => t.EndsWith("He laughed.", StringComparison.Ordinal) && t.Length > "He laughed.".Length);
    }

    [Fact]
    public void A_paragraph_whose_first_sentence_does_not_fit_goes_to_the_next_page_whole()
    {
        // 25 of the 27 lines are used, and three sentences of two lines each follow: none fits, and all three fit on the next page
        var filler = string.Join(' ', Enumerable.Repeat("harbour", (Pages.LinesOnPage - 7 - 1 - 2) * 6)) + ".";
        var two = string.Join(' ', Enumerable.Repeat("morning", 12)) + ".";
        var saids = new[] { new Said("a", "s", 1, "", "", null, Check.Passed, new DateOnly(2026, 12, 1), false), new Said("b", "s", 2, "", "", null, Check.Passed, new DateOnly(2026, 12, 1), false) };
        var sentences = new[]
        {
            new Sentence("a0", "a", 0, filler, 0, 0, Chapter.Work, null, null, false, false),
            new Sentence("b0", "b", 0, two, 0, 0, Chapter.Work, null, null, false, false),
            new Sentence("b1", "b", 1, two, 0, 0, Chapter.Work, null, null, false, false),
            new Sentence("b2", "b", 2, two, 0, 0, Chapter.Work, null, null, false, false),
        };

        var pages = Pages.Lay(Books.Compose("Ann", saids, sentences, forReader: true), "Told aloud.");

        var texts = pages.SelectMany(p => p.Pieces).Where(p => p.Kind == PieceKind.Text).Select(p => p.Text).ToList();
        Assert.Equal([filler, $"{two} {two} {two}"], texts);
    }

    [Fact]
    public void The_last_year_does_not_stand_alone_on_a_page()
    {
        // Each year takes three lines, and the title seven: six fit under the title with two lines to spare, so a seventh would go over alone
        var saids = new[] { new Said("a", "s", 1, "", "", null, Check.Passed, new DateOnly(2026, 12, 1), false) };
        var sentences = Enumerable.Range(0, 7).Select(n => new Sentence($"a{n}", "a", n, $"Year {n}.", 0, 0, Chapter.Work, 1950 + n, null, false, false)).ToList();

        var pages = Pages.Lay(Books.Compose("Ann", saids, sentences, forReader: true), "Told aloud.");

        var years = pages.Select(p => p.Pieces.Count(x => x.Kind == PieceKind.TimelineRow)).Where(count => count > 0).ToList();
        Assert.Equal([5, 2], years);
    }

    [Fact]
    public void A_line_count_wraps_whole_words()
    {
        Assert.Equal(1, Pages.LinesOf("abcd efgh", 9));
        Assert.Equal(2, Pages.LinesOf("abcd efghi", 9));
        Assert.Equal(3, Pages.LinesOf("abcd efgh ijkl mnop qrst", 9));
    }
}

public class TakeTests
{
    [Fact]
    public void A_piece_takes_no_more_than_its_longest_and_says_what_is_left_for_the_next()
    {
        var take = new Take(16000, 1, TimeSpan.FromSeconds(2));
        var sound = Enumerable.Repeat(0.3f, 16000 * 3).ToArray();

        var taken = take.Add(sound);

        Assert.Equal(16000 * 2, taken);
        Assert.True(take.IsFull);
        Assert.Equal(TimeSpan.FromSeconds(2), take.Length);
        Assert.Equal(0, take.Add(sound));
    }

    [Fact]
    public void Pieces_that_follow_each_other_lose_no_sound()
    {
        var random = new Random(3);
        var pieces = new List<Take> { new(48000, 2, TimeSpan.FromSeconds(1)) };
        var sent = 0;

        for (var frame = 0; frame < 200; frame++)
        {
            ReadOnlySpan<float> samples = Enumerable.Repeat(0.2f, random.Next(1, 40) * 96).ToArray();
            sent += samples.Length;

            while (samples.Length > 0)
            {
                samples = samples[pieces[^1].Add(samples)..];

                if (pieces[^1].IsFull)
                {
                    pieces.Add(new Take(48000, 2, TimeSpan.FromSeconds(1)));
                }
            }
        }

        // 48 kHz in two channels is kept as 16 kHz in one: six samples in for one kept
        Assert.Equal(sent / 6, pieces.Sum(p => p.Sound().Length));
        Assert.All(pieces, p => Assert.True(p.Length <= TimeSpan.FromSeconds(1)));
        Assert.Equal(16000, pieces[0].Rate);
    }

    [Fact]
    public void A_piece_that_is_nearly_full_ends_at_a_pause_and_not_before()
    {
        var loud = Enumerable.Repeat(0.3f, 16000).ToArray();
        var take = new Take(16000, 1, TimeSpan.FromSeconds(10));

        // A pause early in the piece ends nothing
        take.Add(loud);
        take.Add(new float[16000]);
        Assert.False(take.IsFull);

        // Talking without a pause goes on past four fifths
        for (var second = 2; second < 9; second++)
        {
            take.Add(loud);
        }

        Assert.False(take.IsFull);

        // The first pause after that ends the piece, before its longest
        var taken = take.Add(new float[16000]);

        Assert.True(take.IsFull);
        Assert.Equal((int)(16000 * Take.Pause.TotalSeconds), taken);
        Assert.True(take.Length < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_slip_of_the_thumb_is_not_worth_hearing()
    {
        var take = new Take(16000, 1, TimeSpan.FromSeconds(90));
        take.Add(Enumerable.Repeat(0.3f, 16000 / 5).ToArray());
        Assert.False(take.IsWorthHearing);
        take.Add(Enumerable.Repeat(0.3f, 16000 / 4).ToArray());
        Assert.True(take.IsWorthHearing);
    }

    [Fact]
    public void A_piece_without_a_sound_in_it_is_not_worth_hearing_however_long_it_is()
    {
        var silent = new Take(16000, 1, TimeSpan.FromSeconds(90));
        silent.Add(new float[16000 * 30]);
        var spoken = new Take(16000, 1, TimeSpan.FromSeconds(90));
        spoken.Add(new float[16000 * 30]);
        spoken.Add(Enumerable.Repeat(0.3f, 16000 / 5).ToArray());

        Assert.False(silent.HasSound);
        Assert.False(silent.IsWorthHearing);
        Assert.True(spoken.IsWorthHearing);
    }

    [Fact]
    public void How_long_nobody_has_made_a_sound_is_counted_across_pieces_and_begins_again_at_a_sound()
    {
        var before = TimeSpan.FromSeconds(40);
        var silent = new Take(16000, 1, TimeSpan.FromSeconds(90));
        silent.Add(new float[16000 * 25]);
        var spoken = new Take(16000, 1, TimeSpan.FromSeconds(90));
        spoken.Add(new float[16000 * 25]);
        spoken.Add(Enumerable.Repeat(0.3f, 1600).ToArray());
        spoken.Add(new float[16000 * 5]);

        // 40 seconds of quiet before the piece and 25 in it: more than a minute, so the microphone is left open in an empty room
        Assert.Equal(TimeSpan.FromSeconds(65), silent.QuietFor(before));
        // Somebody spoke in this one, so only the quiet since then counts
        Assert.Equal(TimeSpan.FromSeconds(5), spoken.QuietFor(before));
    }

    [Fact]
    public void Sound_is_averaged_over_channels_and_over_the_samples_it_replaces()
    {
        var take = new Take(32000, 2, TimeSpan.FromSeconds(1));

        take.Add([1f, 0f, 0f, 1f, 0.5f, 0.5f, 0.5f, 0.5f]);

        Assert.Equal([0.5f, 0.5f], take.Sound());
    }
}
