using Ikon.App.Platform.Patterns;

return await App.Run(args);

public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters(string Name = "Ikon", string? Checkin = null);

[App]
#region example:personal-data-declaration
// On the app class: one declaration for each column of the app's tables that holds the user id of
// the person a row belongs to
[PersonalData("orders", "customer_id")]
#endregion
[PersonalData("note_changes", "user_id")]
[PersonalData("user_streaks", "user_id")]
[PersonalData("trips", "owner_id")]
[PersonalData("app_roles", "user_id")]
[PersonalData("project_members", "user_id")]
[PersonalData("reminders", "user_id")]
[PersonalData("members", "user_id")]
[PersonalData("guest_links", "user_id")]
[PersonalData("app_roster", "user_id")]
[PersonalData("lessons", "user_id")]
[PersonalData("gate_notes", "user_id")]
// The declared-data-model demo's own rows (its region shows these lines as the app class has them)
[PersonalData("task_comments", "author_id")]
[PersonalData("team_members", "user_id")]
public class PatternsApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; set; } = null!;

    private readonly ClientReactive<string> _selectedSlug = new("");

    #region example:pattern-public-site-staff-area-questions
    public sealed record Question(string Id, string Text);

    // What visitors send and staff read, on the app class, because [RequireRole] keeps a reactive from
    // clients without the role only there. It reaches staff because every client is in the one instance
    // (SessionIdentity()); a real app also keeps it in a database table. Only a client holding either role
    // can subscribe to it through an SDK; the render checks the role itself.
    [RequireRole("moderator", "admin")]
    private readonly ReactiveList<Question> _questions = new();
    #endregion

    #region example:pattern-invite-link-membership-invites
    public sealed record Invite(string Code, DateTime ExpiresAt);

    // Whoever holds a code gets in, and any client can read a shared reactive by its name through an SDK.
    // [ServerOnly] stops that, but only on a field of the app class. The render can still read the list
    [ServerOnly]
    private readonly ReactiveList<Invite> _invites = new();
    #endregion

    #region example:pattern-single-use-guest-link-links
    public sealed record GuestLink(string Code, string Name, DateTime ExpiresAt, string? UserId);

    // Whoever holds an unused code gets in, and any client can read a shared reactive by its name through
    // an SDK. [ServerOnly] stops that, but only on a field of the app class. The render can still read the list
    [ServerOnly]
    private readonly ReactiveList<GuestLink> _links = new();
    #endregion

    #region example:reactive-require-role
    private sealed record RunnerPosition(double Latitude, double Longitude, DateTime MeasuredAt);

    // Organisers can subscribe to every runner's position; a runner's own client cannot
    [RequireRole("organiser")]
    private readonly ReactiveDictionary<string, RunnerPosition> _positions = new();
    #endregion

    #region example:reactive-server-only
    // The provider's sign-in address carries single-use state for one person, so each client keeps its own
    [ServerOnly]
    private readonly ClientReactive<string?> _signInUrl = new((string?)null);

    // Drawn only for the client whose sign-in it is
    private void RenderSignInLink(IView view)
    {
        if (_signInUrl.Value is { } signInUrl)
        {
            view.Link([Button.PrimaryMd], href: signInUrl, text: "Continue to sign in");
        }
    }
    #endregion

    internal int RunnerCount => _positions.Count;

    public async Task Main()
    {
        GalleryMocks.Apply();

        var demos = PatternGallery.Create(app, _questions, _invites, _links)
            .OrderBy(d => d.Category)
            .ThenBy(d => d.Title)
            .ToList();

        // Every UI puts its theme in the process's global styles as the app starts, the last one built
        // winning, and several demos build a UI of their own. Built after them, the shell's theme is the
        // one that applies. The shell is dark and the production patterns it shows were written for a
        // dark page, so the theme pins the platform's dark scheme rather than following the browser.
        UI = new(app, new IkonTheme { Mode = ThemeMode.Fixed, ["background"] = "neutral-950" });

        UI.Root([Page.Default], content: view =>
        {
            view.Row(["h-screen w-full bg-[#0A0A0A] text-[#EDE7DC]"], content: shell =>
            {
                RenderSidebar(shell, demos);
                RenderSelected(shell, demos);
            });
        });
    }

    private void RenderSidebar(IView view, IReadOnlyList<IPatternDemo> demos)
    {
        view.ScrollArea(
            scrollbars: ScrollAreaScrollbars.Vertical,
            type: ScrollAreaType.Auto,
            rootStyle: ["w-[280px] flex-shrink-0 border-r border-white/10 bg-[#0E0E0E]"],
            viewportStyle: ["p-3"],
            content: rail =>
            {
                rail.Text(["text-xs uppercase tracking-wider text-[#7A756E] px-2 py-2"],
                    $"Patterns ({demos.Count})");
                RenderSignInLink(rail);

                string? currentCategory = null;
                foreach (var demo in demos)
                {
                    if (demo.Category != currentCategory)
                    {
                        currentCategory = demo.Category;
                        rail.Text(["text-[11px] font-semibold uppercase tracking-wide text-[#D6A85C] px-2 pt-3 pb-1"],
                            currentCategory);
                    }

                    bool selected = _selectedSlug.Value == demo.Slug;
                    string style = selected
                        ? "w-full text-left text-sm text-[#EDE7DC] bg-white/10 rounded-md px-3 py-2 cursor-pointer transition-colors"
                        : "w-full text-left text-sm text-[#A8A29E] rounded-md px-3 py-2 cursor-pointer hover:text-[#EDE7DC] hover:bg-white/5 transition-colors";
                    string slug = demo.Slug;
                    rail.Button([style, "border-none justify-start"],
                        text: demo.Title,
                        onClick: async () => { _selectedSlug.Value = slug; });
                }
            });
    }

    private void RenderSelected(IView view, IReadOnlyList<IPatternDemo> demos)
    {
        var selected = demos.FirstOrDefault(d => d.Slug == _selectedSlug.Value) ?? demos.FirstOrDefault();

        view.ScrollArea(
            scrollbars: ScrollAreaScrollbars.Vertical,
            type: ScrollAreaType.Auto,
            rootStyle: ["flex-1 min-w-0 bg-background text-primary"],
            viewportStyle: ["p-8"],
            content: pane =>
            {
                if (selected is null)
                {
                    pane.Text(["text-sm text-[#A8A29E]"], "No patterns registered.");
                    return;
                }

                GalleryMocks.Require();

                pane.Column(["gap-1 mb-6"], content: header =>
                {
                    header.Text(["text-2xl font-semibold text-primary"], selected.Title);
                    header.Text(["text-xs font-mono text-tertiary"],
                        $"{selected.Category} · {selected.Slug}");
                });

                selected.RenderDemo(pane);
            });
    }
}
