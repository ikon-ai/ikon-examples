using Dapper;

namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: first-user-becomes-admin — see docs/patterns/first-user-becomes-admin.md.
// The demo draws the admin page as a person who is not an admin sees it; the claim needs a
// running app's database and profiles.
internal sealed class FirstUserBecomesAdmin(IAppBase app) : IPatternDemo
{
    public string Slug => "first-user-becomes-admin";
    public string Title => "Admin-only screens and the first admin";
    public string Category => "Accounts";
    public void RenderDemo(IView view) => RenderAdminPage((UIView)view);

    #region example:pattern-first-user-becomes-admin
    private ClientProfiles Profiles { get; } = new(app);

    private readonly ClientReactive<bool> _isAdmin = new(false);
    // Per user, so a reload keeps the typed address
    private readonly UserReactive<string> _newAdminEmail = new("");
    private readonly ClientReactive<string?> _adminMessage = new((string?)null);

    // Once the app has an owner nobody can claim it again, so later joins skip the database
    private volatile bool _ownerClaimed;

    /// <summary>Call once from Main.</summary>
    private void WireAdminRole()
    {
        app.OnClientJoined(async ctx =>
        {
            // A guest, a local run nobody signed in to, or the deploy's boot-snapshot client never claims the app
            if (ctx.IsAnonymous || ctx.IsSnapshot || await Profiles.GetProfileAsync(ctx) is not { } profile)
            {
                return;
            }

            var isAdmin = profile.HasRole(UserRole.Admin);

            // An admin who arrives first claims the app too, so nobody after them can
            if (!_ownerClaimed && await ClaimOwnershipAsync(ctx.UserId) && !isAdmin)
            {
                await Profiles.AddRoleAsync(ctx, UserRole.Admin);
                isAdmin = true;
            }

            // The join handler runs in the joining client's scope, so this is that client's flag
            _isAdmin.Value = isAdmin;
        });
    }

    // The first signed-in person to open the app claims it. The table holds one row under a fixed
    // key, so a second insert, even one racing the first, conflicts and claims nothing.
    private async Task<bool> ClaimOwnershipAsync(string userId)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await db.ExecuteAsync("CREATE TABLE IF NOT EXISTS app_owner (id int PRIMARY KEY CHECK (id = 1), user_id text NOT NULL, claimed_at timestamptz NOT NULL DEFAULT now())");
        var claimed = await db.ExecuteAsync("INSERT INTO app_owner (id, user_id) VALUES (1, @userId) ON CONFLICT (id) DO NOTHING", new { userId }) == 1;
        _ownerClaimed = true;
        return claimed;
    }

    // Called from the app's UserErased handler when the owner's account is erased. The claim stays
    // taken, without their id: deleting the row would make the next person to sign in the admin
    private async Task ForgetOwnerAsync(string userId)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();
        await db.ExecuteAsync("UPDATE app_owner SET user_id = 'erased' WHERE user_id = @userId", new { userId });
    }

    private const string ChangeAccess = "change who has access";

    // The one place an admin is added: only a person does it, and only an admin. The screen hides the
    // form from everyone else, but this is the check that counts, whoever calls it
    private async Task<string> AddAdminAsync(string? userId, string email)
    {
        OnlyHumansAct.Require(ChangeAccess);

        if (string.IsNullOrEmpty(userId) || await Profiles.GetProfileAsync(userId) is not { } profile || !profile.HasRole(UserRole.Admin))
        {
            throw new UserException("Only an admin can add admins");
        }

        if (email.Trim() is not { Length: > 0 } address)
        {
            throw new UserException("Enter the person's email address");
        }

        // Works before the person has opened the app: they become an admin when they first sign in
        try
        {
            return await Profiles.AddRoleByEmailAsync(address, UserRole.Admin) ? $"{address} is an admin" : $"{address} becomes an admin on first sign-in";
        }
        catch (ArgumentException)
        {
            throw new UserException("That is not an email address");
        }
        catch (InvalidOperationException)
        {
            // Several people share this address, so the role cannot go to one of them by email
            throw new UserException("Several people use that address, so give the role by user id instead");
        }
        catch (BackendRequestException ex)
        {
            // The platform refused the invitation, so nobody was given the role
            throw new UserException($"The invitation was refused, so {address} is not an admin", ex);
        }
    }

    private void RenderAdminPage(UIView view)
    {
        view.Column([Card.Default, "gap-3 p-4 max-w-md"], content: col =>
        {
            col.Text([Text.H3], "Admins");

            if (!_isAdmin.Value)
            {
                col.Text([Text.Body], "Only the app's admins can open this page");
                return;
            }

            col.OnlyHumansCan(what: ChangeAccess, content: form =>
            {
                form.TextField(type: "email", label: "Make someone an admin", placeholder: "name@example.com", bind: _newAdminEmail);
                form.Button([Button.PrimaryMd, "self-start"], text: "Add admin", onClick: async () =>
                {
                    _adminMessage.Value = await AddAdminAsync(app.CurrentClientContext?.UserId, _newAdminEmail.Value);
                    _newAdminEmail.Value = "";
                });
            });

            if (_adminMessage.Value is { } message)
            {
                col.Text([Text.Caption], message);
            }
        });
    }
    #endregion

    // Keeps the erasure step referenced, as the app's UserErased handler calls it
    internal Task ForgetOwnerFor(string userId) => ForgetOwnerAsync(userId);
}
