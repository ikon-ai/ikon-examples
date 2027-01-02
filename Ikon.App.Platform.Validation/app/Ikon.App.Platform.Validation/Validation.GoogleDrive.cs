using Ikon.Connectors;
using Ikon.Connectors.Google;

#pragma warning disable IKON019 // the Google Drive tab is one console over the instance's shared Drive sign-in: its folder, selection and status are instance-wide, so its inputs are too
public partial class Validation
{
    private const string GdClientIdSecret = "GOOGLE_CLIENT_ID";
    private const string GdClientSecretSecret = "GOOGLE_CLIENT_SECRET";
    private const string GdDriveScope = "https://www.googleapis.com/auth/drive";
    private const string GdFlowPurpose = "google-drive";

    private static readonly (string Key, string Description)[] GdRequiredSecrets =
    [
        (GdClientIdSecret, "Client ID of the Google OAuth client (Web application) the Drive tab signs in with"),
        (GdClientSecretSecret, "Client secret of that Google OAuth client"),
    ];

    private readonly Reactive<string> _gdSubTab = new("files");
    private readonly Reactive<bool> _gdBusy = new(false);
    private readonly Reactive<string> _gdStatus = new("");
    // Each browser tab gets its own sign-in link, because the OAuth state in a link can be used only once.
    // One link shared by every tab would stop working in all of them as soon as one tab signed in.
    private readonly ClientReactive<string?> _gdSignInUrl = new(null);
    private readonly Reactive<bool> _gdSignedIn = new(false);

    private OAuthFlows OAuth { get; } = new(app);

    private (GoogleTokenProvider Tokens, Drive Drive, GoogleWatches Watches)? _gdClients;

    private void RenderGoogleDriveSection(UIView view)
    {
        if (RenderSectionLocked(view, "Google Drive"))
        {
            return;
        }

        view.Column([Layout.Column.Lg], content: view =>
        {
            view.Text([Text.H2], "Google Drive");
            RenderGoogleDriveAccountCard(view);

            if (!_gdSignedIn.Value)
            {
                return;
            }

            view.Tabs(
                value: _gdSubTab.Value,
                onValueChange: async value => _gdSubTab.Value = value ?? "files",
                listContainerStyle: [Card.Default, "p-2"],
                listStyle: [Tabs.List, "flex-wrap bg-transparent gap-1"],
                triggerStyle: [Tabs.Trigger, "text-xs px-2 py-1"],
                contentStyle: [Tabs.Content, "flex flex-col gap-6"],
                tabs: [
                    new TabItem("files", "Files", view =>
                    {
                        RenderGoogleDriveFilesCard(view);
                        RenderGoogleDrivePreviewCard(view);
                        RenderGoogleDriveBinCard(view);
                    }),
                    new TabItem("changes", "Changes & push", view =>
                    {
                        RenderGoogleDriveChangesCard(view);
                        RenderGoogleDrivePushCard(view);
                    }),
                ]);
        });
    }

    private void RenderGoogleDriveAccountCard(UIView view)
    {
        view.Box([Card.Elevated, "p-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Account");

            var missing = GdRequiredSecrets.Where(secret => !app.Secrets.TryGet(secret.Key, out var value) || string.IsNullOrWhiteSpace(value)).ToList();

            if (missing.Count > 0)
            {
                view.Text([Text.Body, "text-warning-primary mb-2"], $"SKIP: set the secrets {string.Join(", ", missing.Select(s => s.Key))} on this space", props: TestId("gd-setup"));

                foreach (var (key, description) in missing)
                {
                    view.Text([Text.Caption, "font-mono"], $"ikon secret set {key} --description \"{description}\"", key: key);
                }

                return;
            }

            if (GdSignInRedirectUri() is not { } redirect)
            {
                view.Text([Text.Body, "text-warning-primary"], "SKIP: the app has no public URL to send the sign-in back to", props: TestId("gd-setup"));
                return;
            }

            view.Text([Text.Caption, "mb-1"], "Signs in as a Google account with the full Drive scope and acts as that person. Add this authorized redirect URI to the OAuth client:");
            view.Text([Text.Caption, "font-mono mb-3 break-all"], redirect, props: TestId("gd-redirect-uri"));

            view.Row([Layout.Row.Sm, "flex-wrap items-center"], content: view =>
            {
                view.Button([_gdSignedIn.Value ? Button.OutlineMd : Button.PrimaryMd], text: _gdSignedIn.Value ? "Sign in again" : "Sign in with Google",
                    disabled: _gdBusy.Value, props: TestId("gd-sign-in"),
                    onClick: async () => await GdRunAsync("start sign-in", StartGoogleSignInAsync));

                if (_gdSignInUrl.Value is { } signInUrl)
                {
                    view.Link([Button.PrimaryMd], href: signInUrl, text: "Continue to Google", props: TestId("gd-sign-in-link"));
                }

                if (_gdSignedIn.Value)
                {
                    view.Button([Button.OutlineMd], text: "Check sign-in", disabled: _gdBusy.Value, props: TestId("gd-check"),
                        onClick: async () => await GdRunAsync("check sign-in", CheckGoogleSignInAsync));
                    view.Button([Button.GhostMd], text: "Sign out", disabled: _gdBusy.Value, props: TestId("gd-sign-out"),
                        onClick: async () => SignOutOfGoogle());
                }

                if (_gdBusy.Value)
                {
                    view.Spinner();
                }
            });

            if (_gdStatus.Value.Length > 0)
            {
                view.Text([Text.Body, "mt-3", SpStatusColor(_gdStatus.Value)], _gdStatus.Value, props: TestId("gd-status"));
            }
        });
    }

    // Google's redirect carries no sign-in, so the platform sends the browser back into the app, where the
    // person who started the sign-in is the only one who can finish it.
    [HttpGet("/google/signed-in", Auth = EndpointAuth.Public)]
    public Task<HttpResult> GoogleSignInCallbackAsync(HttpRequest request) => OAuth.ReturnToAppAsync(request);

    private void InitGoogleDrive()
    {
        app.OnClientJoined(async (clientContext, clientParams) =>
        {
            if (await OAuth.TryCompleteAsync(clientContext) is not { } result || StartingClientOf(result.Purpose) is not { } startingClient)
            {
                return;
            }

            // The browser comes back as a new client, so the tab that started the sign-in still shows its link
            _gdSignInUrl.SetFor(startingClient, null);

            if (!result.Succeeded)
            {
                _gdStatus.Value = $"FAIL finish sign-in: {result.FailureReason}";
                return;
            }

            // Not through GdRunAsync: it skips while another Drive action is busy, and this code cannot wait.
            try
            {
                _gdStatus.Value = await FinishGoogleSignInAsync(result.Code!, result.CodeVerifier!);
            }
            catch (ConnectorException ex)
            {
                _gdStatus.Value = $"FAIL finish sign-in: {ex.Message}";
            }
        });
    }

    private async Task<string> FinishGoogleSignInAsync(string code, string verifier)
    {
        var credentials = await GoogleAuth.ExchangeCodeAsync(app.Secrets[GdClientIdSecret], app.Secrets[GdClientSecretSecret], code, GdSignInRedirectUri()!, codeVerifier: verifier);
        var tokens = new GoogleTokenProvider(credentials);
        var granted = await tokens.GetGrantedScopesAsync();

        _gdClients = (tokens, new Drive(tokens), new GoogleWatches(tokens));
        _gdSignedIn.Value = true;
        await GdOpenFolderAsync(-1);

        return granted.Contains(GdDriveScope)
            ? $"PASS signed in; granted: {string.Join(", ", granted)}"
            : $"FAIL signed in without the Drive scope, which the consent screen let the person untick; granted: {string.Join(", ", granted)}";
    }

    private string? GdSignInRedirectUri()
    {
        return app.Endpoints.FirstOrDefault(e => e.FunctionName.EndsWith("_" + nameof(GoogleSignInCallbackAsync), StringComparison.Ordinal))?.PublicUrl is { Length: > 0 } url
            ? url
            : null;
    }

    private async Task<string> StartGoogleSignInAsync()
    {
        // The session's own id in the return path brings the browser back to this instance, which shows the Drive tab
        var id = app.SessionIdentity.Id;
        var returnPath = string.IsNullOrEmpty(id) ? "/google-drive" : $"/google-drive?id={Uri.EscapeDataString(id)}";
        var flow = await OAuth.StartAsync(returnPath, $"{GdFlowPurpose}:{ReactiveScope.ClientId}");
        _gdSignInUrl.Value = GoogleAuth.AuthorizeUrl(app.Secrets[GdClientIdSecret], GdSignInRedirectUri()!, [GdDriveScope], flow.State, flow.CodeChallenge);
        return "PASS sign-in ready: press Continue to Google and sign in; Google brings you back here";
    }

    private static int? StartingClientOf(string? purpose)
    {
        return purpose is not null && purpose.StartsWith(GdFlowPurpose + ":", StringComparison.Ordinal)
            && int.TryParse(purpose.AsSpan(GdFlowPurpose.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var clientId)
                ? clientId
                : null;
    }

    // A person can untick scopes on Google's consent screen, so the scopes granted are what decide
    // which actions on the tab can work.
    private async Task<string> CheckGoogleSignInAsync()
    {
        var granted = await GdClients().Tokens.GetGrantedScopesAsync();

        return granted.Contains(GdDriveScope)
            ? $"PASS the token works; granted: {string.Join(", ", granted)}"
            : $"FAIL the token lacks {GdDriveScope}; granted: {string.Join(", ", granted)}";
    }

    private void SignOutOfGoogle()
    {
        _gdClients = null;
        _gdSignedIn.Value = false;
        _gdItems.Clear();
        _gdFolderPath.Clear();
        _gdPreview.Value = null;
        _gdActiveItem.Value = null;
        _gdBin.Clear();
        _gdChanges.Clear();
        _gdChangesSummary.Value = null;
        _gdDeltaToken = null;
        _gdStatus.Value = "Signed out; the refresh token is forgotten, not revoked";
    }

    private (GoogleTokenProvider Tokens, Drive Drive, GoogleWatches Watches) GdClients()
    {
        return _gdClients ?? throw new InvalidOperationException("Sign in with Google first");
    }

    // Every action reports into one status line: PASS with what it did, or FAIL with Google's own
    // answer, whose reason names a missing scope or permission when that is the cause.
    private async Task GdRunAsync(string action, Func<Task<string>> run)
    {
        if (_gdBusy.Value)
        {
            return;
        }

        using var _ = _gdBusy.AsToken();
        _gdStatus.Value = $"Working: {action}…";

        try
        {
            _gdStatus.Value = await run();
        }
        catch (ConnectorException ex) when (ex.IsReconnectRequired)
        {
            _gdStatus.Value = $"FAIL {action}: {ex.Message} — {(ex.StatusCode == 401 ? "Google no longer accepts the sign-in; sign in again" : "the account cannot do this, or the token lacks the scope")}";
        }
        catch (ConnectorException ex)
        {
            _gdStatus.Value = $"FAIL {action}: {ex.Message}";
        }
        catch (Exception ex)
        {
            _gdStatus.Value = $"FAIL {action}: {ex.GetType().Name}: {ex.Message}";
        }
    }
}
