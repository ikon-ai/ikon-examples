using System.Collections.Immutable;

/// <summary>Decides where the runners go next. It looks only at the errand, so an errand that was cut off goes on from its file.</summary>
public static class Planner
{
    /// <summary>Gives each runner its first jobs.</summary>
    public static Errand SetOut(Errand errand, Brief brief, IEnumerable<string>? pages = null)
    {
        errand = errand with { Brief = brief, Stage = Stage.Running };
        errand = errand.Log(StepKind.SetOut);
        var runner = 0;

        // Pages that the person named, or that were good last time, come first
        foreach (var url in (pages ?? []).Select(p => Address.Clean(p)).OfType<string>().Distinct())
        {
            errand = Add(errand, JobKind.Read, runner++ % brief.Trails.Count, url);
        }

        // Every runner gets a search of its own before anybody gets a second one
        for (var i = 0; brief.Trails.Any(t => i < t.Searches.Count); i++)
        {
            for (var r = 0; r < brief.Trails.Count; r++)
            {
                if (i < brief.Trails[r].Searches.Count)
                {
                    errand = Add(errand, JobKind.Search, r, brief.Trails[r].Searches[i]);
                }
            }
        }

        return errand;
    }

    public static Errand Add(Errand errand, JobKind kind, int runner, string what, string focus = "", string option = "", string title = "") =>
        errand.With(new Job(errand.Jobs.Count == 0 ? 1 : errand.Jobs.Max(j => j.Id) + 1, kind, runner, what, option) { Focus = focus, Title = title });

    /// <summary>What a runner does next, or null when there is nothing for it now.</summary>
    public static Job? NextFor(Errand errand, int runner)
    {
        if (errand.Stage != Stage.Running || errand.Spent >= errand.Until || IsAnswered(errand))
        {
            return null;
        }

        var todo = errand.Jobs.Where(j => j.State == JobState.Todo && !IsTooMuch(errand, j)).ToList();

        // Reading what is found comes before finding more
        return todo.Where(j => j.Runner == runner).OrderBy(j => j.Kind == JobKind.Search && errand.Turn == 0).ThenBy(j => j.Id).FirstOrDefault()
            ?? todo.Where(j => j.Kind != JobKind.Search || errand.Jobs.All(o => o.Runner != j.Runner || o.State != JobState.Doing)).OrderBy(j => j.Id).FirstOrDefault();
    }

    /// <summary>Everything asked for is known of as many choices as are wanted, and enough pages were read to trust it.</summary>
    private static bool IsAnswered(Errand errand)
    {
        var brief = errand.Brief!;

        if (errand.Turn > 0 || brief.Conditions.IsEmpty || errand.Pages.Count(p => p.State is PageState.Read or PageState.Thrown) < (brief.Wants == 1 ? 3 : 7))
        {
            return false;
        }

        var picks = Judge.Pick(errand);
        return picks.Count == brief.Wants && picks.All(p => brief.Conditions.All(c => Judge.Look(c, p) is { Met: Met.Yes, Fact.Trust: Trust.Checked }));
    }

    private static bool IsTooMuch(Errand errand, Job job) => job.Kind switch
    {
        JobKind.Read => errand.Pages.Count >= Limits.Pages + errand.Turn * 4 || IsShut(errand, Address.HostOf(job.What)),
        JobKind.Search => errand.Jobs.Count(j => j.Kind == JobKind.Search && j.State != JobState.Todo) >= Limits.Searches + errand.Turn * 2,
        _ => false,
    };

    /// <summary>A site that closed its door twice and never opened it isn't tried again.</summary>
    private static bool IsShut(Errand errand, string host) => errand.Pages.Where(p => p.Host == host).ToList() is { Count: >= 2 } tried && tried.All(p => p.State == PageState.Closed);

    /// <summary>Adds jobs that would tell what is still open about the best options. Returns the same errand when there is nothing to add.</summary>
    public static Errand LookCloser(Errand errand)
    {
        if (errand.Brief is not { } brief || errand.Spent > errand.Until * 0.8 || IsAnswered(errand))
        {
            return errand;
        }

        var best = Judge.Pick(errand with { Brief = brief with { Wants = brief.Wants + 2 } }).Where(o => Judge.Against(brief, o) == null);

        foreach (var (option, runner) in best.Select((o, i) => (o, i % brief.Trails.Count)))
        {
            var open = brief.Conditions.Where(c => Judge.Look(c, option).Met == Met.CantTell).ToList();
            var hasCall = option.Facts.Any(f => f.About is Topic.Phone or Topic.Email);

            if (open.Count > 0 || !hasCall)
            {
                errand = LookCloserAt(errand, option, open, runner);
            }
        }

        return errand;
    }

    /// <summary>Goes to the page of one option, or searches for one when it isn't known.</summary>
    public static Errand LookCloserAt(Errand errand, Option option, IReadOnlyList<Condition> open, int runner, string focus = "")
    {
        focus = string.Join("; ", open.Select(c => c.Ask).Append("phone number, opening hours, address").Append(focus).Where(f => f.Length > 0));

        if (option.Link.Length > 0 && !IsKnown(errand, option.Link))
        {
            return Add(errand, JobKind.Read, runner, option.Link, focus, option.Name, option.Name);
        }

        var words = $"{option.Name} {string.Join(' ', open.Where(c => c.IsMust).Take(1).Select(c => c.Words))}".Trim();
        return errand.Jobs.Any(j => j.Kind == JobKind.Search && j.For == option.Name) ? errand : Add(errand, JobKind.Search, runner, words, focus, option.Name);
    }

    public static bool IsKnown(Errand errand, string url) =>
        errand.Pages.Any(p => p.Is(url)) || errand.Jobs.Any(j => j.Kind == JobKind.Read && Address.IsSame(j.What, url));

    /// <summary>What a restart left half done is done again.</summary>
    public static Errand TakeUp(Errand errand) => errand with
    {
        Jobs = [.. errand.Jobs.Select(j => j.State == JobState.Doing ? j with { State = JobState.Todo } : j)],
        Pages = errand.Pages.RemoveAll(p => p.State == PageState.Visiting),
    };

    /// <summary>The same errand once more, with what it brought this time kept for comparing.</summary>
    public static Errand Again(Errand errand, string id, DateTimeOffset now)
    {
        var picks = Judge.Pick(errand);
        var again = new Errand(id, errand.Owner, errand.Wish, now)
        {
            Answer = errand.Answer,
            Question = errand.Question,
            Earlier = new Earlier(errand.SentAt, picks),
        };
        var pages = picks.SelectMany(p => p.Facts).Select(f => f.Page).Distinct().Select(errand.PageOf).OfType<Page>().Select(p => p.Url).Take(8);
        return SetOut(again, errand.Brief!, pages);
    }
}
