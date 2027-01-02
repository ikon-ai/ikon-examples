/// <summary>Something the teller said in one piece, as the recognizer wrote it down, or something they typed. It is never changed.</summary>
/// <param name="Seq">Its place in the telling.</param>
/// <param name="Asked">The interviewer's question it answers. Empty when a reader's question was asked: that one is looked up by QuestionId, so that it goes when its writer deletes it.</param>
/// <param name="Check">Whether a safety check has passed it for readers.</param>
/// <param name="Day">The day the teller began to say or sent it, in UTC.</param>
/// <param name="AskedFrom">When a model wrote the question from an earlier passage, the id of that passage. Readers get such a question only while they get all of that passage.</param>
public sealed record Said(string Id, string SittingId, long Seq, string Words, string Asked, string? QuestionId, Check Check, DateOnly Day, bool IsTyped, string? AskedFrom = null);

/// <summary>A sentence of the book. Its words are among the words of what was said, from First to Last.</summary>
/// <param name="N">Its place within what was said.</param>
/// <param name="IsOut">The teller took it out of the book.</param>
public sealed record Sentence(string Id, string SaidId, int N, string Text, int First, int Last, Chapter Chapter, int? Year, string? Place, bool IsQuote, bool IsOut);

/// <summary>A sentence on a page.</summary>
/// <param name="IsHidden">Readers do not get it, because the safety check has not passed what it comes from. Only the teller's own pages have such lines.</param>
public sealed record Line(string Id, string Text, bool IsHidden);

public sealed record ChapterPage(Chapter Chapter, string Title, IReadOnlyList<IReadOnlyList<Line>> Paragraphs, string? Quote);

public sealed record TimelineEntry(int Year, string? Place, string Text, string SentenceId);

/// <summary>The spoken words behind one sentence, for whoever taps it.</summary>
/// <param name="Before">The spoken words before the stretch the sentence came from, then the stretch, then the words after it.</param>
/// <param name="Asked">The question it answered, or nothing.</param>
public sealed record Source(string SentenceId, string Sentence, string Before, string Used, string After, string Asked, DateOnly Day, bool IsTyped, bool IsHidden);

/// <summary>A book as one reader gets it.</summary>
/// <param name="Hidden">How many sentences readers do not get. Always 0 in a reader's copy.</param>
public sealed record BookView(string Name, IReadOnlyList<ChapterPage> Chapters, IReadOnlyList<TimelineEntry> Timeline, int Sentences, int Sittings, DateOnly? First, DateOnly? Last, int Hidden, Tongue Tongue = Tongue.English)
{
    public static readonly BookView Empty = new("", [], [], 0, 0, null, null, 0);

    /// <summary>The sentences the teller took out, which they can put back. Always empty in a reader's copy.</summary>
    public IReadOnlyList<Line> Out { get; init; } = [];

    /// <summary>How many of the hidden sentences come from a passage that no safety check has read yet. The others were refused, and reading them again changes nothing.</summary>
    public int Unread { get; init; }

    public bool IsEmpty => Sentences == 0;

    public string Title => Name.Length > 0 ? Name : Texts.Of(Tongue, "my.story");
}

/// <summary>Makes the book from what was said. Nothing here writes a sentence: it only orders the teller's own.</summary>
public static class Books
{
    /// <param name="forReader">A reader gets only sentences from what the safety check has passed. The teller gets all of their own.</param>
    public static BookView Compose(string name, IReadOnlyList<Said> saids, IReadOnlyList<Sentence> sentences, bool forReader, Tongue tongue = Tongue.English)
    {
        var from = saids.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var kept = sentences
            .Where(s => !s.IsOut && from.ContainsKey(s.SaidId))
            .Select(s => (Sentence: s, Said: from[s.SaidId]))
            .Where(x => !forReader || x.Said.Check == Check.Passed)
            .OrderBy(x => x.Said.Seq)
            .ThenBy(x => x.Sentence.N)
            .ToList();

        var chapters = new List<ChapterPage>();

        foreach (var chapter in Chapters.All)
        {
            var own = kept.Where(x => x.Sentence.Chapter == chapter).ToList();

            if (own.Count == 0)
            {
                continue;
            }

            // What was said in one piece stays together as a paragraph
            var paragraphs = own
                .GroupBy(x => x.Said.Id, StringComparer.Ordinal)
                .Select(g => (IReadOnlyList<Line>)[.. g.Select(x => new Line(x.Sentence.Id, x.Sentence.Text, x.Said.Check != Check.Passed))])
                .ToList();
            var quote = own.FirstOrDefault(x => x.Sentence.IsQuote && Quotes.MayStandAlone(x.Sentence.Text) && x.Said.Check == Check.Passed).Sentence?.Text;
            chapters.Add(new ChapterPage(chapter, Chapters.Title(chapter, tongue), paragraphs, quote));
        }

        var timeline = kept
            .Where(x => x.Sentence.Year != null)
            .OrderBy(x => x.Sentence.Year)
            .ThenBy(x => x.Said.Seq)
            .ThenBy(x => x.Sentence.N)
            .Select(x => new TimelineEntry(x.Sentence.Year!.Value, x.Sentence.Place, x.Sentence.Text, x.Sentence.Id))
            .ToList();

        var days = kept.Select(x => x.Said.Day).ToList();
        var hidden = forReader ? 0 : kept.Count(x => x.Said.Check != Check.Passed);
        return new BookView(name, chapters, timeline, kept.Count, kept.Select(x => x.Said.SittingId).Distinct(StringComparer.Ordinal).Count(), days.Count > 0 ? days.Min() : null, days.Count > 0 ? days.Max() : null, hidden, tongue)
        {
            Out = forReader ? [] : [.. sentences.Where(s => s.IsOut && from.ContainsKey(s.SaidId)).OrderBy(s => from[s.SaidId].Seq).ThenBy(s => s.N).Select(s => new Line(s.Id, s.Text, from[s.SaidId].Check != Check.Passed))],
            Unread = forReader ? 0 : kept.Count(x => x.Said.Check == Check.Unchecked),
        };
    }

    /// <summary>
    /// What of a book a reader's page may hold: the passages the safety check passed, without the words of any sentence the teller took out.
    /// A sentence that was taken out is cut from its passage together with the words between it and the sentence before it, which led up to it,
    /// so no reader finds it by opening a sentence beside it. A question that a model wrote from an earlier passage is left out
    /// unless readers get all of that passage, and a reader's question is there only once it has been answered.
    /// </summary>
    /// <param name="saids">Every passage of the book.</param>
    /// <param name="sentences">Every sentence of the book, those taken out too.</param>
    public static (List<Said> Saids, List<Sentence> Sentences, List<FamilyQuestion> Questions) ForReaders(IReadOnlyList<Said> saids, IReadOnlyList<Sentence> sentences, IReadOnlyList<FamilyQuestion> questions)
    {
        var bySaid = sentences.ToLookup(s => s.SaidId, StringComparer.Ordinal);
        var passed = saids.Where(s => s.Check == Check.Passed).ToList();
        var whole = passed.Where(s => bySaid[s.Id].All(x => !x.IsOut)).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var (readSaids, readSentences) = (new List<Said>(), new List<Sentence>());

        foreach (var said in passed)
        {
            var own = bySaid[said.Id].OrderBy(s => s.First).ToList();
            var asked = said.AskedFrom == null || whole.Contains(said.AskedFrom) ? said.Asked : "";

            if (own.All(s => !s.IsOut))
            {
                readSaids.Add(said with { Asked = asked });
                readSentences.AddRange(own);
                continue;
            }

            var tokens = Words.Tokens(said.Words);
            var isGone = new bool[tokens.Count];
            var isSound = own.All(s => s.First >= 0 && s.Last < tokens.Count && s.First <= s.Last);
            var from = 0;

            for (var i = 0; isSound && i < own.Count; i++)
            {
                // A stretch never begins before the one before it has ended
                isSound = own[i].First >= from;

                if (own[i].IsOut)
                {
                    // To the end of the passage when nothing follows: what trails after it belongs to it
                    var to = i == own.Count - 1 ? tokens.Count - 1 : own[i].Last;

                    for (var t = from; isSound && t <= to; t++)
                    {
                        isGone[t] = true;
                    }
                }

                from = own[i].Last + 1;
            }

            var left = own.Where(s => !s.IsOut).ToList();

            // A passage whose sentences do not lie one after another can't be cut safely, so readers get none of it
            if (!isSound || left.Count == 0)
            {
                continue;
            }

            var words = new StringBuilder(tokens.Count > 0 ? said.Words[..tokens[0].Start] : said.Words);
            var moved = new int[tokens.Count];
            var count = 0;

            for (var t = 0; t < tokens.Count; t++)
            {
                moved[t] = count;

                if (!isGone[t])
                {
                    words.Append(said.Words[tokens[t].Start..(t + 1 < tokens.Count ? tokens[t + 1].Start : said.Words.Length)]);
                    count++;
                }
            }

            var cut = words.ToString().TrimEnd();

            // The words that are left must still be read as the same words, or the numbers of the sentences would point at others
            if (!Words.Of(cut).SequenceEqual(tokens.Where((_, t) => !isGone[t]).Select(t => t.Word), StringComparer.Ordinal))
            {
                continue;
            }

            readSaids.Add(said with { Words = cut, Asked = asked });
            readSentences.AddRange(left.Select(s => s with { First = moved[s.First], Last = moved[s.Last] }));
        }

        var answered = readSaids.Where(s => s.QuestionId != null).Select(s => s.QuestionId!).ToHashSet(StringComparer.Ordinal);
        return (readSaids, readSentences, [.. questions.Where(q => answered.Contains(q.Id))]);
    }

    /// <summary>The spoken words that a sentence came from, cut where the sentence's stretch begins and ends.</summary>
    /// <param name="forReader">A reader gets nothing of what the safety check has not passed.</param>
    /// <param name="asked">The question that was answered, when it is still there.</param>
    public static Source? Trace(Sentence sentence, Said said, string asked, bool forReader)
    {
        if (sentence.IsOut || forReader && said.Check != Check.Passed)
        {
            return null;
        }

        var tokens = Words.Tokens(said.Words);

        if (sentence.First < 0 || sentence.Last >= tokens.Count || sentence.First > sentence.Last)
        {
            return null;
        }

        var (start, end) = (tokens[sentence.First].Start, tokens[sentence.Last].End);
        return new Source(sentence.Id, sentence.Text, said.Words[..start], said.Words[start..end], said.Words[end..], asked, said.Day, said.IsTyped, said.Check != Check.Passed);
    }

    public static IReadOnlyDictionary<Chapter, int> Filled(IEnumerable<Sentence> sentences) => sentences.Where(s => !s.IsOut).GroupBy(s => s.Chapter).ToDictionary(g => g.Key, g => g.Count());
}
