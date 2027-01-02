// What the app keeps:
//   smallclaims_case     the certificate of a trial that has ended: the case, who won, the sentence and the best line. Whose: the two sides', together.
//   smallclaims_docket   a case that was brought on the front steps and waits for its room to open. Whose: whoever brought it.
//   smallclaims_used     how much a person has used today and yesterday of what costs money. Whose: that person's.
//   smallclaims_name     the name that the court has checked for a person, so that every room knows it. Whose: that person's.
//   smallclaims_forgotten  that somebody deleted their data, and when: a hash of their user id, for a day. It stops a save that began before the deletion, in whatever room it runs. Whose: nobody's any more, so it is not deleted with a person.
// No photo and no sound is ever kept, and nothing that was said in a trial except the best line.
public partial class SmallClaimsApp
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    // When the database is slow, a page waits at most this long
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    private readonly Keeping _keeping = new();

    /// <summary>A verdict as it is kept and shown on its own page.</summary>
    public sealed class Certificate
    {
        public string Id { get; set; } = "";

        public DateTime At { get; set; }

        public string ClaimantId { get; set; } = "";

        public string DefendantId { get; set; } = "";

        public string ClaimantName { get; set; } = "";

        public string DefendantName { get; set; } = "";

        public string Title { get; set; } = "";

        public string Claim { get; set; } = "";

        public string Defence { get; set; } = "";

        public int Winner { get; set; }

        public int ForClaim { get; set; }

        public int ForDefence { get; set; }

        public bool ByJudge { get; set; }

        public string Sentence { get; set; } = "";

        public string BestLine { get; set; } = "";

        public string BestBy { get; set; } = "";

        /// <summary>One of the two sides has deleted their data, and the certificate says nothing any more.</summary>
        public bool IsSealed { get; set; }

        /// <summary>How often each side has won against the other, this trial included.</summary>
        public int ClaimantWins { get; set; }

        public int DefendantWins { get; set; }
    }

    private const string CaseColumns = """
        id AS Id, at AS At, claimant_id AS ClaimantId, defendant_id AS DefendantId, claimant_name AS ClaimantName, defendant_name AS DefendantName, title AS Title, claim AS Claim, defence AS Defence,
        winner AS Winner, for_claim AS ForClaim, for_defence AS ForDefence, by_judge AS ByJudge, sentence AS Sentence, best_line AS BestLine, best_by AS BestBy, is_sealed AS IsSealed
        """;

    private sealed record DocketRow(string UserId, string Filed);

    private sealed record Sides(string ClaimantId, string DefendantId, int Winner);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS smallclaims_case (
                id text PRIMARY KEY, at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now(),
                claimant_id text NOT NULL, defendant_id text NOT NULL, claimant_name text NOT NULL, defendant_name text NOT NULL,
                title text NOT NULL, claim text NOT NULL, defence text NOT NULL, winner integer NOT NULL, for_claim integer NOT NULL, for_defence integer NOT NULL, by_judge boolean NOT NULL,
                sentence text NOT NULL, best_line text NOT NULL, best_by text NOT NULL, is_sealed boolean NOT NULL DEFAULT false);
            CREATE INDEX IF NOT EXISTS smallclaims_case_claimant ON smallclaims_case (claimant_id);
            CREATE INDEX IF NOT EXISTS smallclaims_case_defendant ON smallclaims_case (defendant_id);
            CREATE TABLE IF NOT EXISTS smallclaims_docket (room text PRIMARY KEY, user_id text NOT NULL, filed jsonb NOT NULL, at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS smallclaims_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS smallclaims_name (user_id text PRIMARY KEY, name text NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS smallclaims_forgotten (user_hash text PRIMARY KEY, at timestamptz NOT NULL);
            """);
    }

    // Every save of something that belongs to a person carries this, so that a deletion holds in a room that never heard of it
    private const string UnlessForgotten = "NOT EXISTS (SELECT 1 FROM smallclaims_forgotten WHERE user_hash = ANY(@hashes) AND at >= @began)";

    private static string HashOf(string userId) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId)))[..32].ToLowerInvariant();

    /// <returns>The name that the court has checked for a person, or null. Reading it keeps it for another 90 days.</returns>
    private async Task<string?> ReadNameAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<string>("UPDATE smallclaims_name SET seen_at = now() WHERE user_id = @userId RETURNING name", new { userId });
    }

    /// <param name="began">When the person asked for it. Nothing is written when they have deleted their data since.</param>
    private async Task SaveNameAsync(string userId, string name, DateTimeOffset began)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync($"INSERT INTO smallclaims_name (user_id, name) SELECT @userId, @name WHERE {UnlessForgotten} ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, seen_at = now()",
            new { userId, name, hashes = new[] { HashOf(userId) }, began = began.UtcDateTime });
    }

    /// <param name="began">When the person brought the quarrel. Nothing is written when they have deleted their data since.</param>
    /// <returns>Whether the case waits for its room now.</returns>
    private async Task<bool> SaveDocketAsync(string room, string userId, Case filed, DateTimeOffset began)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<bool>($"""
            WITH put AS (INSERT INTO smallclaims_docket (room, user_id, filed) SELECT @room, @userId, @filed::jsonb WHERE {UnlessForgotten} ON CONFLICT (room) DO NOTHING RETURNING 1)
            SELECT EXISTS (SELECT 1 FROM put) OR EXISTS (SELECT 1 FROM smallclaims_docket WHERE room = @room AND user_id = @userId)
            """, new { room, userId, filed = JsonSerializer.Serialize(filed, Json), hashes = new[] { HashOf(userId) }, began = began.UtcDateTime });
    }

    /// <summary>Takes the case that waits for a room out of the docket.</summary>
    private async Task<(string UserId, Case Filed)?> TakeDocketAsync(string room)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<DocketRow>("DELETE FROM smallclaims_docket WHERE room = @room RETURNING user_id AS UserId, filed::text AS Filed", new { room }).WaitAsync(LongestRead);
        return row != null && JsonSerializer.Deserialize<Case>(row.Filed, Json) is { } filed ? (row.UserId, filed) : null;
    }

    /// <summary>Keeps the certificate of a trial that has ended, and tells the room where it is. Tried a few times, because the trial can't be played again.</summary>
    private async Task KeepAsync(Trial done, CancellationToken stop)
    {
        var verdict = done.Verdict!;
        var best = done.Record.FirstOrDefault(e => e.Id == verdict.BestLine);
        var loser = done.PartyOf(Rules.Other(verdict.Winner))!;
        var certificate = new Certificate
        {
            Id = NewId(),
            ClaimantId = done.Claimant!.UserId,
            DefendantId = done.Defendant!.UserId,
            ClaimantName = done.Claimant.Name,
            DefendantName = done.Defendant.Name,
            Title = done.Case!.Title,
            Claim = done.Case.Claim,
            Defence = done.Case.Defence,
            Winner = (int)verdict.Winner,
            ForClaim = verdict.ForClaim,
            ForDefence = verdict.ForDefence,
            ByJudge = verdict.ByJudge,
            Sentence = $"{loser.Name} {verdict.Chore}",
            BestLine = best?.Words ?? "",
            BestBy = best?.Side is { } side ? Cast.LawyerOf(side).Name : "",
        };

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                // Somebody who has deleted their data since the trial began is no longer on it
                var kept = await _keeping.KeepForBothAsync(certificate.ClaimantId, certificate.DefendantId, done.Began, async () =>
                {
                    await using var db = await OpenAsync();
                    var saved = new DynamicParameters(certificate);
                    saved.Add("hashes", new[] { certificate.ClaimantId, certificate.DefendantId }.Where(id => id.Length > 0).Select(HashOf).ToArray());
                    saved.Add("began", done.Began.UtcDateTime);

                    // A side that deleted their data in another room, whose signal this room may have missed, is caught by the mark in the same statement
                    var isKept = await db.QueryFirstAsync<bool>($"""
                        WITH put AS (
                            INSERT INTO smallclaims_case (id, claimant_id, defendant_id, claimant_name, defendant_name, title, claim, defence, winner, for_claim, for_defence, by_judge, sentence, best_line, best_by)
                            SELECT @Id, @ClaimantId, @DefendantId, @ClaimantName, @DefendantName, @Title, @Claim, @Defence, @Winner, @ForClaim, @ForDefence, @ByJudge, @Sentence, @BestLine, @BestBy
                            WHERE {UnlessForgotten}
                            ON CONFLICT (id) DO NOTHING RETURNING 1)
                        SELECT EXISTS (SELECT 1 FROM put) OR EXISTS (SELECT 1 FROM smallclaims_case WHERE id = @Id)
                        """, saved);
                    return isKept ? certificate : null;
                });

                lock (_gate)
                {
                    if (kept != null && !stop.IsCancellationRequested)
                    {
                        _certificateId.Value = certificate.Id;
                    }
                }

                await CountWinsAsync();

                return;
            }
            catch (Exception e) when (attempt < SaveAttempts)
            {
                Log.Instance.Warning($"Attempt {attempt} to keep the certificate of a trial of user {certificate.ClaimantId} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), CancellationToken.None);
            }
            catch (Exception e)
            {
                Log.Instance.Error($"The certificate of a trial of user {certificate.ClaimantId} could not be kept, so the trial has no page: {e.GetType().Name}");
                return;
            }
        }
    }

    private async Task<Certificate?> FindCertificateAsync(string id)
    {
        await using var db = await OpenAsync();
        var certificate = await db.QueryFirstOrDefaultAsync<Certificate>($"UPDATE smallclaims_case SET seen_at = now() WHERE id = @id RETURNING {CaseColumns}", new { id });

        if (certificate is { IsSealed: false, ClaimantId.Length: > 0, DefendantId.Length: > 0 })
        {
            (certificate.ClaimantWins, certificate.DefendantWins) = await RecordAsync(db, certificate.ClaimantId, certificate.DefendantId);
        }

        return certificate;
    }

    /// <returns>How often the first and the second have won against each other.</returns>
    private static async Task<(int First, int Second)> RecordAsync(DbConnection db, string first, string second)
    {
        var trials = await db.QueryAsync<Sides>("""
            SELECT claimant_id AS ClaimantId, defendant_id AS DefendantId, winner AS Winner FROM smallclaims_case
            WHERE NOT is_sealed AND ((claimant_id = @first AND defendant_id = @second) OR (claimant_id = @second AND defendant_id = @first))
            """, new { first, second });
        return Ledger.Between(trials.Select(t => t.Winner == (int)Side.Claim ? new Kept(t.ClaimantId, t.DefendantId) : new Kept(t.DefendantId, t.ClaimantId)), first, second);
    }

    /// <summary>Looks up how the two sides of this room have done against each other, for the pages to show. Nothing waits for it.</summary>
    private void CountWins() => CountWinsAsync().ObserveInBackground();

    private async Task CountWinsAsync()
    {
        var (first, second) = (_trial.Value.Claimant?.UserId ?? "", _trial.Value.Defendant?.UserId ?? "");

        if (first.Length == 0 || second.Length == 0)
        {
            return;
        }

        try
        {
            await using var db = await OpenAsync();
            var (firstWins, secondWins) = await RecordAsync(db, first, second).WaitAsync(LongestRead);
            _tally.Value = new Tally(first, second, firstWins, secondWins);
        }
        catch (Exception e)
        {
            // The trial goes on without the record between the two
            Log.Instance.Warning($"The record between two sides in {Place} could not be read: {e.GetType().Name}");
        }
    }

    private async Task ShowCertificateAsync(int client, string id)
    {
        try
        {
            if (await FindCertificateAsync(id).WaitAsync(LongestRead) is { } certificate)
            {
                _certificate.SetFor(client, certificate);
                return;
            }
        }
        catch (Exception e)
        {
            // The id of a certificate is the key to its page, so it stays out of the log
            Log.Instance.Error($"A certificate could not be read for client {client}: {e.GetType().Name}");

            // It may well be there, so the page doesn't say that it was deleted
            _isCertificateUnread.SetFor(client, true);
            return;
        }

        _isCertificateUnread.SetFor(client, false);
        _isCertificateGone.SetFor(client, true);
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what) => (await AllowAsync(userId, what)).WhyNot;

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Whether the person gets it, and whether that is because the day's limit is used up.</returns>
    private async Task<Allowance> AllowAsync(string userId, Costly what)
    {
        try
        {
            // Counting twice by mistake costs somebody one of many. Not counting would cost the court
            return DailyLimit.Of(what, await Retry.Async(() => CountAsync(userId, what).WaitAsync(LongestCount)));
        }
        catch (Exception e)
        {
            // When the count can't be saved, they don't get it this time. The court's own cases and lines go on
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.Of(what, null);
        }
    }

    /// <returns>How many of something a person has used today, without counting one more.</returns>
    private async Task<int> UsedAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<int>("SELECT used FROM smallclaims_used WHERE user_id = @userId AND day = @day AND what = @what", new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO smallclaims_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = smallclaims_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
    }

    /// <summary>"Delete my data". A certificate belongs to two people, so it stays for the other one, sealed: it no longer says who they were, what the quarrel was or what was said. Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <param name="at">When the person asked for it. The mark of it stops every save that began before, in any room.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO smallclaims_forgotten (user_hash, at) VALUES (@hash, @at) ON CONFLICT (user_hash) DO UPDATE SET at = GREATEST(smallclaims_forgotten.at, excluded.at);
            DELETE FROM smallclaims_docket WHERE user_id = @userId;
            DELETE FROM smallclaims_name WHERE user_id = @userId;
            DELETE FROM smallclaims_case WHERE (claimant_id = @userId AND defendant_id = '') OR (defendant_id = @userId AND claimant_id = '');
            UPDATE smallclaims_case SET is_sealed = true, title = '', claim = '', defence = '', sentence = '', best_line = '', best_by = '', claimant_name = '', defendant_name = '',
                claimant_id = CASE WHEN claimant_id = @userId THEN '' ELSE claimant_id END, defendant_id = CASE WHEN defendant_id = @userId THEN '' ELSE defendant_id END
            WHERE claimant_id = @userId OR defendant_id = @userId;
            """, new { userId, hash = HashOf(userId), at = at.UtcDateTime });
    }

    /// <summary>Deletes what nobody has opened for 90 days, cases that never reached their room within a day, the counts from before yesterday, and the marks of deletions once no save from before them can still be on its way.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM smallclaims_used WHERE day < current_date - 1;
            DELETE FROM smallclaims_docket WHERE at < now() - interval '1 day';
            DELETE FROM smallclaims_case WHERE seen_at < now() - interval '90 days';
            DELETE FROM smallclaims_name WHERE seen_at < now() - interval '90 days';
            DELETE FROM smallclaims_forgotten WHERE at < now() - interval '1 day';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows that nobody has used for long");
        }
    }
}
