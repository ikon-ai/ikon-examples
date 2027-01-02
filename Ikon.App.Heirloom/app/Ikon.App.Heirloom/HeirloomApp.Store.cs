// What the app keeps, all of it in the database and none of it in files that carry a person's id:
//   heirloom_book       one row for a teller: the language of the book, the name on the cover and, while the book is shared, its invitation. Whose: the teller's.
//   heirloom_said       what the teller said in one piece, as the recognizer wrote it down, or typed; the question it answered; whether the safety check passed it. Whose: the teller's.
//   heirloom_sentence   a sentence of the book and where its words are in what was said. Whose: the teller's.
//   heirloom_question   a question a reader left. Whose: the reader's who wrote it (asker_user_id), and it goes with the teller's book too (book_user_id).
//   heirloom_used       how much a person has used today and yesterday of what costs money. Whose: that person's.
//   heirloom_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old, and whether their account itself was erased,
//                       which is kept for 90 days. Every statement that adds something to somebody's book checks it, so something that began before a deletion leaves nothing behind,
//                       and nothing at all is added for an erased account. Whose: nobody's; it holds no id.
public partial class HeirloomApp
{
    // When the database is slow, a page waits at most this long and then says so
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);

    /// <summary>A book takes this many questions that wait to be asked. A reader who leaves one more is told to wait.</summary>
    private const int MostWaiting = 12;

    private readonly Keeping _keeping = new();

    private sealed record BookRow(string Name, string? Invite, string Lang);

    private sealed record SaidRow(string Id, string SittingId, long Seq, string Words, string Asked, string? QuestionId, string Checked, DateOnly Day, bool IsTyped, string? AskedFrom);

    private sealed record SentenceRow(string Id, string SaidId, int N, string Text, int First, int Last, string Chapter, int? Year, string? Place, bool IsQuote, bool IsOut);

    private sealed record QuestionRow(string Id, string FromName, string Text);

    private sealed record SharedRow(string UserId, string Name, string Lang);

    /// <summary>Everything of one book that the database has.</summary>
    /// <param name="Tongue">The book's language, or null when the person has no book yet.</param>
    /// <param name="IsGone">The person's account has been erased.</param>
    private sealed record Shelf(string Name, string? Invite, List<Said> Saids, List<Sentence> Sentences, List<FamilyQuestion> Questions, Tongue? Tongue, bool IsGone = false);

    private enum Left
    {
        Taken,

        /// <summary>The book is not shared with this invitation any more.</summary>
        Gone,

        /// <summary>Enough questions wait already.</summary>
        Full,

        /// <summary>The reader deleted their data after they began to write it.</summary>
        Forgotten,
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>Makes the tables, and tries again for a while when the database does not answer.</summary>
    private async Task PrepareTablesAsync()
    {
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                await using var db = await OpenAsync();
                await db.ExecuteAsync("""
                    CREATE TABLE IF NOT EXISTS heirloom_book (user_id text PRIMARY KEY, name text NOT NULL DEFAULT '', invite text UNIQUE,
                        made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    ALTER TABLE heirloom_book ADD COLUMN IF NOT EXISTS lang text NOT NULL DEFAULT 'en';
                    CREATE TABLE IF NOT EXISTS heirloom_said (id text PRIMARY KEY, user_id text NOT NULL, sitting_id text NOT NULL, seq bigint NOT NULL, words text NOT NULL,
                        asked text NOT NULL DEFAULT '', question_id text, checked text NOT NULL DEFAULT 'Unchecked', is_typed boolean NOT NULL DEFAULT false, day date NOT NULL);
                    CREATE INDEX IF NOT EXISTS heirloom_said_user ON heirloom_said (user_id, seq);
                    CREATE TABLE IF NOT EXISTS heirloom_sentence (id text PRIMARY KEY, user_id text NOT NULL, said_id text NOT NULL, n integer NOT NULL, text text NOT NULL,
                        first_word integer NOT NULL, last_word integer NOT NULL, chapter text NOT NULL, year integer, place text, is_quote boolean NOT NULL DEFAULT false, is_out boolean NOT NULL DEFAULT false);
                    CREATE INDEX IF NOT EXISTS heirloom_sentence_user ON heirloom_sentence (user_id);
                    CREATE TABLE IF NOT EXISTS heirloom_question (id text PRIMARY KEY, book_user_id text NOT NULL, asker_user_id text NOT NULL, from_name text NOT NULL, text text NOT NULL,
                        made_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS heirloom_question_book ON heirloom_question (book_user_id, made_at);
                    CREATE INDEX IF NOT EXISTS heirloom_question_asker ON heirloom_question (asker_user_id);
                    CREATE TABLE IF NOT EXISTS heirloom_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS heirloom_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    ALTER TABLE heirloom_said ADD COLUMN IF NOT EXISTS asked_from text;
                    ALTER TABLE heirloom_forgotten ADD COLUMN IF NOT EXISTS erased boolean NOT NULL DEFAULT false;
                    """);
                return;
            }
            catch (Exception e) when (attempt < 6)
            {
                // Until the tables are there, every count fails, and so nothing that costs money runs
                Log.Instance.Warning($"Attempt {attempt} to prepare the tables failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 5), app.StoppingToken);
            }
        }
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        try
        {
            var used = await CountAsync(userId, what).WaitAsync(LongestCount);
            return DailyLimit.WhyNot(what, used);
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO heirloom_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = heirloom_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    // Whether the person deleted their data after the thing that is being written began, or their account has been erased, whenever the thing began
    private const string IsForgotten = "EXISTS (SELECT 1 FROM heirloom_forgotten f WHERE f.mark = @mark AND (f.at >= @since OR f.erased))";

    // The row of a teller's book, made by whichever statement first needs it. Nothing is made for somebody who deleted their data after the thing that is being written began
    private const string EnsureBook = $"""
        INSERT INTO heirloom_book (user_id, lang) SELECT @userId, @lang
        WHERE NOT {IsForgotten}
        ON CONFLICT (user_id) DO NOTHING
        """;

    private static Said ToSaid(SaidRow row) => new(row.Id, row.SittingId, row.Seq, row.Words, row.Asked, row.QuestionId, Enum.TryParse<Check>(row.Checked, out var check) ? check : Check.Unchecked, row.Day, row.IsTyped, row.AskedFrom);

    private static Sentence ToSentence(SentenceRow row) => new(row.Id, row.SaidId, row.N, row.Text, row.First, row.Last, Chapters.Parse(row.Chapter) ?? Chapter.Other, row.Year, row.Place, row.IsQuote, row.IsOut);

    private const string SaidColumns = "id AS Id, sitting_id AS SittingId, seq AS Seq, words AS Words, asked AS Asked, question_id AS QuestionId, checked AS Checked, day AS Day, is_typed AS IsTyped, asked_from AS AskedFrom";
    private const string SentenceColumns = "id AS Id, said_id AS SaidId, n AS N, text AS Text, first_word AS First, last_word AS Last, chapter AS Chapter, year AS Year, place AS Place, is_quote AS IsQuote, is_out AS IsOut";

    /// <summary>A teller's own book. Reading it keeps it for another 90 days.</summary>
    private async Task<Shelf> ReadBookAsync(string userId)
    {
        await using var db = await OpenAsync();
        var book = await db.QueryFirstOrDefaultAsync<BookRow>("UPDATE heirloom_book SET seen_at = now() WHERE user_id = @userId RETURNING name AS Name, invite AS Invite, lang AS Lang", new { userId });
        var saids = await db.QueryAsync<SaidRow>($"SELECT {SaidColumns} FROM heirloom_said WHERE user_id = @userId ORDER BY seq", new { userId });
        var sentences = await db.QueryAsync<SentenceRow>($"SELECT {SentenceColumns} FROM heirloom_sentence WHERE user_id = @userId", new { userId });
        var isGone = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM heirloom_forgotten WHERE mark = @mark AND erased)", new { mark = Stored.Mark(userId) });
        return new Shelf(book?.Name ?? "", book?.Invite, [.. saids.Select(ToSaid)], [.. sentences.Select(ToSentence)], await ReadQuestionsAsync(db, userId), book == null ? null : Tongues.Parse(book.Lang), isGone);
    }

    /// <summary>When the person last deleted their data and whether their account was erased, or null when the table has no mark of them.</summary>
    private async Task<(DateTimeOffset At, bool IsGone)?> ForgottenAsync(string userId)
    {
        await using var db = await OpenAsync();
        var rows = (await db.QueryAsync<(DateTime At, bool Erased)>("SELECT at, erased FROM heirloom_forgotten WHERE mark = @mark", new { mark = Stored.Mark(userId) })).ToList();
        return rows.Count > 0 ? (new DateTimeOffset(DateTime.SpecifyKind(rows[0].At, DateTimeKind.Utc)), rows[0].Erased) : null;
    }

    private static async Task<List<FamilyQuestion>> ReadQuestionsAsync(DbConnection db, string bookUserId)
    {
        var rows = await db.QueryAsync<QuestionRow>("SELECT id AS Id, from_name AS FromName, text AS Text FROM heirloom_question WHERE book_user_id = @bookUserId ORDER BY made_at", new { bookUserId });
        return [.. rows.Select(r => new FamilyQuestion(r.Id, r.FromName, r.Text))];
    }

    private async Task<List<FamilyQuestion>> ReadQuestionsAsync(string bookUserId)
    {
        await using var db = await OpenAsync();
        return await ReadQuestionsAsync(db, bookUserId);
    }

    /// <summary>
    /// A book as its invitation lets anybody read it: only what the safety check passed, without the words of anything the teller took out (<see cref="Books.ForReaders"/>).
    /// Reading it keeps it for another 90 days.
    /// </summary>
    /// <returns>Whose book it is and what a reader gets, or null when no book has this invitation.</returns>
    private async Task<(string UserId, Shelf Shelf)?> ReadSharedAsync(string invite)
    {
        await using var db = await OpenAsync();
        var book = await db.QueryFirstOrDefaultAsync<SharedRow>("UPDATE heirloom_book SET seen_at = now() WHERE invite = @invite RETURNING user_id AS UserId, name AS Name, lang AS Lang", new { invite });

        if (book == null)
        {
            return null;
        }

        var userId = book.UserId;
        var saids = await db.QueryAsync<SaidRow>($"SELECT {SaidColumns} FROM heirloom_said WHERE user_id = @userId AND checked = 'Passed' ORDER BY seq", new { userId });
        // The sentences that were taken out are read too, only to cut their words from the passages. Nothing of them is kept
        var sentences = await db.QueryAsync<SentenceRow>($"""
            SELECT {SentenceColumns} FROM heirloom_sentence t WHERE t.user_id = @userId AND EXISTS (SELECT 1 FROM heirloom_said s WHERE s.id = t.said_id AND s.checked = 'Passed')
            """, new { userId });
        var read = Books.ForReaders([.. saids.Select(ToSaid)], [.. sentences.Select(ToSentence)], await ReadQuestionsAsync(db, userId));
        return (userId, new Shelf(book.Name, invite, read.Saids, read.Sentences, read.Questions, Tongues.Parse(book.Lang)));
    }

    /// <returns>
    /// Whether what was said is in the database now. False when the person has deleted their data since they began to say it, so that nothing is kept.
    /// An attempt that follows one whose answer was lost finds the rows already there, and that is saved too.
    /// </returns>
    /// <param name="tongue">The language of the book. It is written with the first passage of a book, and never changed by a later one.</param>
    private async Task<bool> SaveSaidAsync(string userId, Said said, IReadOnlyList<Sentence> sentences, DateTimeOffset since, Tongue tongue)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        var lang = Tongues.Code(tongue);
        await db.ExecuteAsync(EnsureBook, new { userId, mark, since, lang }, saving);
        await db.ExecuteAsync("UPDATE heirloom_book SET lang = @lang WHERE user_id = @userId AND NOT EXISTS (SELECT 1 FROM heirloom_said s WHERE s.user_id = @userId)", new { userId, lang }, saving);
        await db.ExecuteAsync($"""
            INSERT INTO heirloom_said (id, user_id, sitting_id, seq, words, asked, question_id, checked, is_typed, day, asked_from)
            SELECT @Id, @userId, @SittingId, @Seq, @Words, @Asked, @QuestionId, @check, @IsTyped, @Day, @AskedFrom
            WHERE NOT {IsForgotten}
            ON CONFLICT (id) DO NOTHING
            """, new { said.Id, userId, said.SittingId, said.Seq, said.Words, said.Asked, said.QuestionId, check = said.Check.ToString(), said.IsTyped, said.Day, said.AskedFrom, mark, since }, saving);
        var isKept = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM heirloom_said WHERE id = @Id AND user_id = @userId)", new { said.Id, userId }, saving);

        if (isKept)
        {
            await db.ExecuteAsync("""
                INSERT INTO heirloom_sentence (id, user_id, said_id, n, text, first_word, last_word, chapter, year, place, is_quote)
                VALUES (@Id, @userId, @SaidId, @N, @Text, @First, @Last, @chapter, @Year, @Place, @IsQuote) ON CONFLICT (id) DO NOTHING
                """, sentences.Select(s => new { s.Id, userId, s.SaidId, s.N, s.Text, s.First, s.Last, chapter = s.Chapter.ToString(), s.Year, s.Place, s.IsQuote }), saving);
            await db.ExecuteAsync("UPDATE heirloom_book SET seen_at = now() WHERE user_id = @userId", new { userId }, saving);
        }

        await saving.CommitAsync();
        return isKept;
    }

    private async Task SetCheckAsync(string userId, string saidId, Check check)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("UPDATE heirloom_said SET checked = @check WHERE id = @saidId AND user_id = @userId", new { userId, saidId, check = check.ToString() });
    }

    private async Task<bool> SetOutAsync(string userId, string sentenceId, bool isOut)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("UPDATE heirloom_sentence SET is_out = @isOut WHERE id = @sentenceId AND user_id = @userId", new { userId, sentenceId, isOut }) > 0;
    }

    /// <returns>False when the person has deleted their data since they pressed.</returns>
    private async Task<bool> SetNameAsync(string userId, string name, DateTimeOffset since, Tongue tongue)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync(EnsureBook, new { userId, mark, since, lang = Tongues.Code(tongue) }, saving);
        var isKept = await db.ExecuteAsync("UPDATE heirloom_book SET name = @name, seen_at = now() WHERE user_id = @userId", new { userId, name }, saving) > 0;
        await saving.CommitAsync();
        return isKept;
    }

    /// <summary>Sets the language of a book that has no passage yet. A book with passages keeps its language.</summary>
    /// <returns>False when the person has deleted their data since they pressed, or the book has passages.</returns>
    private async Task<bool> SetLanguageAsync(string userId, Tongue tongue, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var (mark, lang) = (Stored.Mark(userId), Tongues.Code(tongue));
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync(EnsureBook, new { userId, mark, since, lang }, saving);
        var isKept = await db.ExecuteAsync("""
            UPDATE heirloom_book SET lang = @lang, seen_at = now() WHERE user_id = @userId AND NOT EXISTS (SELECT 1 FROM heirloom_said s WHERE s.user_id = @userId)
            """, new { userId, lang }, saving) > 0;
        await saving.CommitAsync();
        return isKept;
    }

    /// <summary>Gives the book an invitation unless it has one. Two presses of "Make the link" at the same time end with the same link on both pages.</summary>
    /// <param name="invite">The invitation the book gets when it has none.</param>
    /// <returns>The invitation the book has now, or null when there is no book.</returns>
    private async Task<string?> MakeInviteAsync(string userId, string invite)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<string>("UPDATE heirloom_book SET invite = COALESCE(invite, @invite), seen_at = now() WHERE user_id = @userId RETURNING invite", new { userId, invite });
    }

    /// <summary>Takes the book's invitation away.</summary>
    private async Task ClearInviteAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("UPDATE heirloom_book SET invite = NULL, seen_at = now() WHERE user_id = @userId", new { userId });
    }

    /// <summary>A reader leaves a question for the teller of the book that their invitation opens.</summary>
    /// <param name="since">When the reader pressed. Nothing is written for a reader who deleted their data after that.</param>
    private async Task<Left> AddQuestionAsync(string invite, string askerId, FamilyQuestion question, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(askerId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);

        if (await db.QueryFirstAsync<bool>($"SELECT {IsForgotten}", new { mark, since }, saving))
        {
            return Left.Forgotten;
        }

        // The invitation is looked up again here: the teller may have stopped sharing while the question was being checked
        var teller = await db.QueryFirstOrDefaultAsync<string>("SELECT user_id FROM heirloom_book WHERE invite = @invite FOR UPDATE", new { invite }, saving);

        if (teller == null)
        {
            return Left.Gone;
        }

        var waiting = await db.QueryFirstAsync<long>("""
            SELECT count(*) FROM heirloom_question q WHERE q.book_user_id = @teller AND NOT EXISTS (SELECT 1 FROM heirloom_said s WHERE s.question_id = q.id)
            """, new { teller }, saving);

        if (waiting >= MostWaiting)
        {
            return Left.Full;
        }

        await db.ExecuteAsync("INSERT INTO heirloom_question (id, book_user_id, asker_user_id, from_name, text) VALUES (@Id, @teller, @askerId, @From, @Text)", new { question.Id, teller, askerId, question.From, question.Text }, saving);
        await saving.CommitAsync();
        return Left.Taken;
    }

    /// <summary>The teller takes a reader's question off their book.</summary>
    private async Task DeleteQuestionAsync(string userId, string id)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM heirloom_question WHERE id = @id AND book_user_id = @userId", new { userId, id });
    }

    /// <summary>
    /// "Delete my data": the person's book with everything said for it, the questions readers left on it, and the questions the person left on other people's books.
    /// Only the counts of today and yesterday stay, or deleting would lift the limit.
    /// </summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is written after this, by any instance.</param>
    /// <param name="isGone">The account itself was erased, so nothing is written under its id again.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at, bool isGone)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO heirloom_forgotten (mark, at, erased) VALUES (@mark, @at, @isGone)
                ON CONFLICT (mark) DO UPDATE SET at = GREATEST(heirloom_forgotten.at, EXCLUDED.at), erased = heirloom_forgotten.erased OR EXCLUDED.erased;
            DELETE FROM heirloom_sentence WHERE user_id = @userId;
            DELETE FROM heirloom_said WHERE user_id = @userId;
            DELETE FROM heirloom_question WHERE book_user_id = @userId OR asker_user_id = @userId;
            DELETE FROM heirloom_book WHERE user_id = @userId;
            """, new { userId, mark, at, isGone }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>
    /// Deletes the books that neither their teller nor a reader has opened for 90 days, with everything that belongs to them, the questions that their writer left more than 90 days ago
    /// and that were never answered, the counts from before yesterday, and the marks of deletions that are older than a day. Nothing that began before such a deletion can still be running.
    /// The mark of an erased account stays for 90 days, so that a page of it that is still open can save nothing.
    /// </summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM heirloom_used WHERE day < current_date - 1;
            DELETE FROM heirloom_forgotten WHERE at < now() - interval '1 day' AND NOT erased OR at < now() - interval '90 days';
            DELETE FROM heirloom_book WHERE seen_at < now() - interval '90 days';
            DELETE FROM heirloom_sentence s WHERE NOT EXISTS (SELECT 1 FROM heirloom_book b WHERE b.user_id = s.user_id);
            DELETE FROM heirloom_question q WHERE NOT EXISTS (SELECT 1 FROM heirloom_book b WHERE b.user_id = q.book_user_id)
                OR q.made_at < now() - interval '90 days' AND NOT EXISTS (SELECT 1 FROM heirloom_said s WHERE s.question_id = q.id);
            DELETE FROM heirloom_said s WHERE NOT EXISTS (SELECT 1 FROM heirloom_book b WHERE b.user_id = s.user_id);
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
