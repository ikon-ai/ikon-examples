/// <summary>The jobs that the controller hands out, and how they go.</summary>
public sealed partial class Sky
{
    /// <summary>A job that can be done now and that this pilot has not had yet, or any of them after that.</summary>
    public JobKind? SuggestJob(Pilot pilot, DateTimeOffset clock)
    {
        var kinds = Enum.GetValues<JobKind>().Where(k => WhyNotGive(pilot, k, clock) == null).ToList();
        var fresh = kinds.Where(k => !pilot.Had.Contains(k)).ToList();
        return (fresh.Count > 0 ? fresh : kinds).Cast<JobKind?>().FirstOrDefault();
    }

    /// <returns>Why a job cannot be given, or null.</returns>
    public string? WhyNotGive(Pilot pilot, JobKind kind, DateTimeOffset clock)
    {
        var hour = Day.Hour(pilot.Dawn, clock);
        return pilot.Job != null ? "The pilot has a job already"
            : kind == JobKind.Post && Day.MinutesOfLight(hour) < 6 ? "It gets dark before the post is there"
            : kind is JobKind.Whales or JobKind.Balloon or JobKind.Ring && Day.IsDark(hour) ? "It is too dark to see"
            : null;
    }

    private void Offer(Pilot pilot, JobKind kind, double now)
    {
        pilot.Offer = kind;
        pilot.Last["offer"] = now;
        _news.Add(new SkyNews.Changed(pilot));
    }

    public void Decline(Pilot pilot, double now)
    {
        if (pilot.Offer is { } kind)
        {
            pilot.Had.Add(kind);
        }

        (pilot.Offer, pilot.Last["offer"]) = (null, now);
        _news.Add(new SkyNews.Changed(pilot));
    }

    /// <summary>Gives a job. Somebody who flies nearby and has the same one is in it together.</summary>
    public string? Give(Pilot pilot, JobKind kind, double now, DateTimeOffset clock)
    {
        if (WhyNotGive(pilot, kind, clock) is { } reason)
        {
            return reason;
        }

        Begin(pilot, new Job(kind, world, now), now);

        // The doctor is at the airfield where the aeroplane may be standing already
        if (pilot.Fix is { IsOnGround: true, Speed: < 4 } fix && world.Airfields.FirstOrDefault(a => a.IsOnRunway(fix.X, fix.Z, 40)) is { } here)
        {
            Progress(pilot, pilot.Job!, pilot.Job!.Stopped(here), now);
        }

        return null;
    }

    /// <summary>Joins the job of somebody else, and what one of them does counts for all.</summary>
    public string? Share(Pilot pilot, Pilot other, double now)
    {
        if (other.Job is not { } job || other == pilot)
        {
            return "That pilot has no job";
        }

        pilot.Job?.Crew.Remove(pilot.Id);
        Begin(pilot, job, now);
        Say(other, "joined", now, words: [("other", new Word.Name(NameFor(other, pilot.Id)))]);
        return null;
    }

    private void Begin(Pilot pilot, Job job, double now)
    {
        (pilot.Job, pilot.Offer, pilot.Guide) = (job, null, null);
        pilot.Had.Add(job.Kind);
        pilot.Last["offer"] = now;
        job.Crew.Add(pilot.Id);
        _news.Add(new SkyNews.Changed(pilot));
    }

    public void Drop(Pilot pilot, double now)
    {
        pilot.Job?.Crew.Remove(pilot.Id);
        (pilot.Job, pilot.Last["offer"]) = (null, now);
        _news.Add(new SkyNews.Changed(pilot));
    }

    private void WatchJob(Pilot pilot, double now, DateTimeOffset clock)
    {
        if (pilot.Job is { } job && pilot.HasFlown)
        {
            Progress(pilot, job, job.Watch(pilot.Fix, pilot.Trail, Life, Day.Hour(pilot.Dawn, clock)), now);
        }
    }

    /// <summary>Takes a picture of the whales.</summary>
    public void Photograph(Pilot pilot, double now)
    {
        if (pilot.Job is not { Kind: JobKind.Whales } job)
        {
            return;
        }

        if (Job.WhyNotPhoto(pilot.Fix, Life) is { } reason)
        {
            Say(pilot, reason, now, goodFor: 6);
            return;
        }

        Progress(pilot, job, job.Photographed(), now);
    }

    private void Progress(Pilot pilot, Job job, JobNews news, double now)
    {
        if (news == JobNews.None)
        {
            return;
        }

        var kind = job.Kind.ToString().ToLowerInvariant();

        foreach (var member in _pilots.Values.Where(p => p.Job == job).ToList())
        {
            if (news == JobNews.Step)
            {
                Say(member, $"step.{kind}", now, words: [("place", WordFor(member, job.LastPlace)), ("next", WordFor(member, job.Next(member.Fix, Life)!.PlaceId)), ("left", new Word.Number(job.Left.Count))]);
                _news.Add(new SkyNews.Changed(member));
                continue;
            }

            Drop(member, now);
            Say(member, news == JobNews.Done ? $"done.{kind}" : "late", now);

            if (news == JobNews.Done)
            {
                _news.Add(new SkyNews.Finished(member, job.Kind));
            }
        }
    }
}
