/// <summary>A team somebody can open again: one they saved, or one they picked their name in.</summary>
public sealed record TeamLink(string Id, string Name, string Url, bool IsMine);

/// <summary>What one page has open. A reload is a new page.</summary>
public sealed class Seat
{
    public required string UserId { get; init; }

    /// <summary>The visitor has not signed in: what they save belongs to this browser.</summary>
    public bool IsGuest { get; init; }

    /// <summary>The page's time zone, for what "today" and "tomorrow" mean to its person.</summary>
    public string Zone { get; init; } = "";

    /// <summary>The cell whose "why me?" is open: a person's place and a day.</summary>
    public (int Person, int Day)? Open { get; set; }

    /// <summary>A manager looks at the plan as one of the team would see it.</summary>
    public string? ViewAs { get; set; }

    public Draft? Draft { get; set; }

    /// <summary>Counts up with each wish this page sends, so that an answer for an earlier one is dropped.</summary>
    public long Asked { get; set; }

    /// <summary>The microphone was pressed and counted, and no recording has come for it yet.</summary>
    public DateTimeOffset? Listening { get; set; }

    /// <summary>Something the person should know that is no refusal, such as that their words were not kept.</summary>
    public string? Notice { get; set; }

    /// <summary>Counts up each time the server has taken this page's team form, so that the form closes then and not before.</summary>
    public int FormDone { get; set; }

    /// <summary>The team form or "Save as my team" of this page is being checked or saved.</summary>
    public bool IsSaving { get; set; }

    /// <summary>The teams this person can open again.</summary>
    public IReadOnlyList<TeamLink> Teams { get; set; } = [];

    /// <summary>The trades offered for the open cell, worked out once for a plan and a cell.</summary>
    public (long Epoch, int Person, int Day, List<(int Person, int Day, double Points)> Trades)? Offers { get; set; }
}

/// <summary>
/// What each page is sent. A page gets only what its reader may see: a manager everything about their team; a team member everybody's shifts, their own wishes, hours and fair shares,
/// and nothing that tells them another person's contract, exemptions or wishes. The page is not trusted to hide anything: what a reader may not see is never sent.
/// </summary>
public static class Views
{
    public const int MostOthersShown = 14;
    public const int MostTradesShown = 40;

    /// <param name="isUnsaved">The team could not be saved after several tries, and saving goes on being tried.</param>
    /// <param name="isLost">Something of the team was given up and is not saved.</param>
    /// <param name="today">The day for this page's person.</param>
    public static object Build(Board board, Seat seat, bool isUnsaved, bool isLost, DateOnly today)
    {
        var (team, model, rows) = (board.Team, board.Model, board.Rows);
        var reader = board.ReaderOf(seat.UserId, seat.ViewAs);
        var isManager = reader.Role == "manager";
        var mine = reader.Me == null ? -1 : model.PlaceOf(reader.Me);
        var terms = model.Cost(rows).Terms;
        var tallies = Enumerable.Range(0, model.People).Select(p => model.Tally(rows[p])).ToList();
        var weeks = model.Days / 7.0;
        var (first, last) = Board.StartRange(today);

        if (seat.Open is { } gone && (gone.Person >= model.People || gone.Day >= model.Days || rows[gone.Person][gone.Day] < 0 || !(isManager || gone.Person == mine)))
        {
            seat.Open = null;
        }

        return new
        {
            mode = board.IsExample ? "example" : "team",
            role = reader.Role,
            isPreview = reader.IsPreview,
            isGuest = seat.IsGuest,
            me = mine,
            epoch = board.Epoch,
            team = new
            {
                name = team.Name,
                v = board.TeamVersion,
                start = team.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                days = Enumerable.Range(0, team.Days).Select(d => new
                {
                    w = team.Date(d).ToString("ddd", CultureInfo.InvariantCulture),
                    n = team.Date(d).Day,
                    m = team.Date(d).ToString("MMM", CultureInfo.InvariantCulture),
                    isWeekend = team.IsWeekend(d),
                }),
                weekday = new[] { team.Weekday.Early, team.Weekday.Late, team.Weekday.Night },
                weekend = new[] { team.Weekend.Early, team.Weekend.Late, team.Weekend.Night },
                skill = team.Needs.Count > 0 ? team.Needs[0].Skill : Sample.Charge,
                needsSkill = team.Needs.Count > 0,
            },
            people = team.People.Select((person, p) => new
            {
                id = person.Id,
                name = person.Name,
                // Contract hours and fair shares are the manager's and the person's own. A fair share of no nights would tell everybody who must not work nights
                hours = isManager || p == mine ? person.WeeklyHours : (double?)null,
                hasSkill = person.Skills.Length > 0,
                isClaimed = isManager && board.Claims.ContainsKey(person.Id),
                isTaken = board.Claims.ContainsKey(person.Id),
                nights = tallies[p].Nights,
                weekends = tallies[p].Weekends,
                shifts = tallies[p].Shifts,
                perWeek = Math.Round(tallies[p].Hours / weeks, 1),
                fairNights = isManager || p == mine ? Math.Round(model.FairShare(p).Nights, 1) : (double?)null,
                fairWeekends = isManager || p == mine ? Math.Round(model.FairShare(p).Weekends, 1) : (double?)null,
            }),
            rows = rows.Select(r => string.Concat(r.Select(k => k < 0 ? '-' : "ELN"[k]))),
            need = model.Need,
            changed = board.Recent.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c / model.Days}:{c % model.Days}")),
            // Which cells and which shifts break a rule. What the rule is goes to the manager only: it can name a wish
            marks = board.Breaks.Where(b => b.Person >= 0).Select(b => string.Create(CultureInfo.InvariantCulture, $"{b.Person}:{b.Day}")).Distinct(),
            shorts = board.Breaks.Where(b => b.Rule == Rule.Cover).Select(b => string.Create(CultureInfo.InvariantCulture, $"{b.Day}:{b.Shift}")).Distinct(),
            unled = board.Breaks.Where(b => b.Rule == Rule.Skill).Select(b => string.Create(CultureInfo.InvariantCulture, $"{b.Day}:{b.Shift}")).Distinct(),
            isMoved = board.IsMoved,
            broken = board.Breaks.Count,
            breaks = isManager ? board.Breaks.Select(b => new { text = b.Text, p = b.Person, d = b.Day }) : null,
            made = board.Made is { } made ? new { tries = made.Tries, ms = Math.Round(made.Milliseconds), seed = made.Seed, hitLimit = made.HitTimeLimit } : null,
            points = Math.Round(board.Points, 1),
            isSolving = board.IsSolving,
            isStale = board.IsStale,
            isUnsaved = !board.IsExample && isUnsaved,
            isLost = !board.IsExample && isLost,
            canUndo = isManager && board.Undo.Count > 0,
            conflict = isManager && board.Conflict is { } conflict
                ? new
                {
                    isProven = conflict.IsProven,
                    text = conflict.Text,
                    wishes = conflict.WishIds.Select(id => board.AskOf(id)?.Wish.Say(team)).OfType<string>(),
                    // Written from the wish as it is now, and only while it is still a must
                    fixes = conflict.Fixes.Select(f => board.AskOf(f.WishId)).Where(a => a is { Wish.IsMust: true }).Select(a => new { id = a!.Wish.Id, text = (a.Wish with { IsMust = false }).Say(team) }),
                    advice = conflict.Advice,
                    tried = conflict.Tried,
                    candidates = conflict.Candidates,
                }
                : null,
            notes = isManager ? board.Notes.Where(n => board.AskOf(n.WishId) != null).Select(n => new { text = n.Text, fix = board.AskOf(n.WishId)!.Wish.Say(team) }) : null,
            wishes = board.Asks.Where(a => board.MayRead(reader, a)).OrderBy(a => a.State == "taken").ThenBy(a => a.At).ThenBy(a => model.PlaceOf(a.Wish.Person)).ThenBy(a => a.Wish.Id, StringComparer.Ordinal).Select(a => new
            {
                id = a.Wish.Id,
                p = model.PlaceOf(a.Wish.Person),
                say = a.Wish.Say(team),
                isMust = a.Wish.IsMust,
                canBeMust = a.Wish.Kind != WishKind.Together,
                state = a.State,
                by = a.By == null ? "manager" : "person",
                words = a.Words is { } words && (isManager || (a.By == reader.Me && (board.IsExample || a.ByUser == reader.ReaderUser))) ? words : null,
                paid = Math.Round(terms.Where(t => t.WishId == a.Wish.Id).Sum(t => t.Points), 1),
            }),
            // Only trades that can be made on the plan as it is: one that a move made impossible is not shown, and nobody can agree to it or approve it
            trades = board.Trades.Where(t => (isManager || t.From == reader.Me || t.To == reader.Me) && board.IsPossible(t)).Select(t => new
            {
                id = t.Id,
                text = board.TradeText(t),
                state = t.State,
                isMine = t.From == reader.Me,
                isForMe = t.To == reader.Me,
            }),
            draft = seat.Draft is { } draft
                ? new { state = draft.State, words = draft.Words, rules = draft.Wishes.Select(w => new { sayMust = (w with { IsMust = w.Kind != WishKind.Together }).Say(team), sayWish = (w with { IsMust = false }).Say(team), isMust = w.IsMust, canBeMust = w.Kind != WishKind.Together }), whyNot = draft.WhyNot, isPartly = draft.IsPartly }
                : null,
            open = Open(board, seat, reader),
            isListening = seat.Listening != null,
            notice = seat.Notice,
            formDone = seat.FormDone,
            isSaving = seat.IsSaving,
            teams = seat.Teams.Where(t => t.Id != board.Id).Select(t => new { id = t.Id, name = t.Name, url = t.Url, isMine = t.IsMine }),
            fair = new
            {
                // For the manager, without whoever must not work them. For everybody else, what anybody can count from the plan
                nights = Range(tallies.Where((_, p) => !isManager || model.FairShare(p).Nights > 0).Select(t => (double)t.Nights)),
                weekends = Range(tallies.Where((_, p) => !isManager || model.FairShare(p).Weekends > 0).Select(t => (double)t.Weekends)),
                hours = Range(tallies.Select(t => Math.Round(t.Hours / weeks, 1))),
            },
            labour = new
            {
                rest = Labour.RestHours,
                week = Labour.MostHoursAWeek,
                breakAfter = Labour.BreakAfterHours,
                breakHours = Labour.BreakHours,
                daysInARow = Labour.MostDaysInARow,
                nightsInARow = Labour.MostNightsInARow,
                shifts = Enum.GetValues<Shift>().Select(s => new { name = Words.Of(s), hours = Labour.Hours(s), paid = Labour.PaidHours(s) }),
            },
            limits = new
            {
                people = board.IsExample ? Busy.MostPeopleOnExample : Team.MostPeople,
                name = Team.LongestName,
                words = Heard.LongestWords,
                seconds = Clip.Longest.TotalSeconds,
                startMin = first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                startMax = last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
            csv = Export.Csv(model, rows),
        };
    }

    /// <summary>The answer to "why me?" for the cell a page has open, as its reader may read it.</summary>
    private static object? Open(Board board, Seat seat, Reader reader)
    {
        var (team, model, rows) = (board.Team, board.Model, board.Rows);

        if (seat.Open is not { } cell)
        {
            return null;
        }

        var isManager = reader.Role == "manager";
        var why = Explain.Cell(model, rows, cell.Person, cell.Day);
        var others = why.Others.Where(c => c.IsAllowed).Take(MostOthersShown).Concat(why.Others.Where(c => !c.IsAllowed).Take(MostOthersShown));
        List<(int Person, int Day, double Points)>? trades = null;

        if (!isManager && !reader.IsPreview)
        {
            // Worked out once for a plan and a cell, and only with people who picked their name: nobody else could answer
            if (seat.Offers is not { } offers || offers.Epoch != board.Epoch || offers.Person != cell.Person || offers.Day != cell.Day)
            {
                seat.Offers = offers = (board.Epoch, cell.Person, cell.Day, Explain.Trades(model, rows, cell.Person, cell.Day, q => board.Claims.ContainsKey(team.People[q].Id)));
            }

            trades = offers.Trades;
        }

        return new
        {
            p = cell.Person,
            d = cell.Day,
            k = (int)rows[cell.Person][cell.Day],
            title = $"{team.People[cell.Person].Name}, {Words.Of((Shift)rows[cell.Person][cell.Day])} on {Words.Day(team, cell.Day)}",
            // Two rules the reader may not read are one line with their points together, so that the lines do not count them
            reasons = why.Reasons.Select(r => (Text: ReasonText(board, reader, r), r.Points)).Where(r => r.Text != null).GroupBy(r => r.Text, StringComparer.Ordinal).Select(g => new { text = g.Key, points = Math.Round(g.Sum(r => r.Points), 1) }),
            others = others.Select(c => new
            {
                p = c.Person,
                name = team.People[c.Person].Name,
                ok = c.IsAllowed,
                // What it would cost with somebody else is made of that person's wishes and fair shares, so a team member gets the order only
                points = isManager ? Math.Round(c.Points, 1) : (double?)null,
                why = isManager ? c.Why.Select(r => r.Text).Distinct() : c.IsAllowed ? Enumerable.Empty<string>() : c.Why.Select(r => BlockText(team, c.Person, r)).Distinct(),
            }),
            blocked = why.Others.Count(c => !c.IsAllowed),
            free = why.Others.Count,
            trades = trades?.Take(MostTradesShown).Select(t => new
            {
                p = t.Person,
                d = t.Day,
                text = $"{team.People[t.Person].Name}'s {Words.Of((Shift)rows[t.Person][t.Day])} on {Words.Day(team, t.Day)}",
            }),
            moreTrades = trades == null ? 0 : Math.Max(0, trades.Count - MostTradesShown),
        };
    }

    /// <summary>A reason for the reader's own shift. A wish they may not read is "A rule your manager set" only when the manager set it; a colleague's wish is left out, so that nobody learns it is there.</summary>
    private static string? ReasonText(Board board, Reader reader, Reason reason) =>
        board.AskOf(reason.WishId) is not { } ask || board.MayRead(reader, ask) ? reason.Text
        : ask.By == null ? "A rule your manager set"
        : null;

    /// <summary>Why somebody else can't take a shift, for a team member: a rule anybody can count from the plan, and nothing that tells their contract or their wishes.</summary>
    private static string BlockText(Team team, int person, Reason reason) => reason.Rule switch
    {
        Rule.Wish => "Not available",
        Rule.WeekHours => $"{team.People[person].Name} would go over their hours that week",
        _ => reason.Text,
    };

    private static double[] Range(IEnumerable<double> values)
    {
        var all = values.ToList();
        return all.Count == 0 ? [0, 0] : [all.Min(), all.Max()];
    }
}
