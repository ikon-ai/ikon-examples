/// <summary>Which pages people are sent to, and by which name. A link inside a page is only what a stranger says about where something is, so nobody is sent to one before a runner has read what is there.</summary>
public static class Links
{
    /// <summary>The name of a page's site, or nothing while it hasn't been checked and when it didn't pass.</summary>
    public static string NameOf(Page page) => page.State == PageState.Visiting || page.IsBarred ? "" : Address.Shown(page.Host);

    /// <summary>Whether people may be sent to a page: a runner has read it, and it was neither unfit nor giving orders.</summary>
    public static bool CanOpen(Page page) => page.State is PageState.Read or PageState.Thrown && !page.IsBarred && Address.Clean(page.Url) != null;

    /// <summary>The page that "Open" leads to for a choice: its own page once a runner has read facts about it there, and until then the page that says most about it.</summary>
    public static Page? PageOf(Errand errand, Option option)
    {
        var read = option.Facts.Select(f => f.Page).Distinct().Select(errand.PageOf).OfType<Page>().Where(CanOpen).ToList();
        var own = Address.Clean(option.Link) is { } link ? read.Find(p => p.Is(link)) : null;
        return own ?? read.OrderByDescending(p => option.Facts.Count(f => f.Page == p.Id)).FirstOrDefault();
    }
}
