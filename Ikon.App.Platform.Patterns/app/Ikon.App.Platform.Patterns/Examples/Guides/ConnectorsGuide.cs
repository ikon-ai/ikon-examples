using Ikon.Connectors;

namespace Ikon.App.Platform.Patterns.Examples;

file sealed class ConnectorsGuideExamples
{
    public async Task ErrorsAsync(Func<Task> connectorCall)
    {
        #region example:connectors-errors
        try
        {
            await connectorCall();   // any connector's call
        }
        catch (ConnectorException ex) when (ex.IsReconnectRequired)
        {
            // Permanent: the token is invalid, revoked or lacks access. Ask the user to reconnect.
        }
        catch (ConnectorException ex) when (ex.IsTransient)
        {
            // Busy or failing service: the call may succeed later, but a write that timed out (504) may already have taken effect.
        }
        catch (ConnectorException)
        {
            // The request itself was refused (a missing channel, an unknown id): retrying will not help.
        }
        #endregion
    }
}

file sealed class ConnectorsGuideOAuthExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private static Task ConnectAccountAsync(string? purpose, string code, string verifier) => Task.CompletedTask;

    #region example:connectors-oauth-flow
    private OAuthFlows OAuth { get; } = new(app);

    // The redirect URI registered at the provider. Public, because the provider's redirect carries no sign-in
    [HttpGet("/oauth/callback", Auth = EndpointAuth.Public)]
    public Task<HttpResult> OAuthCallbackAsync(HttpRequest request) => OAuth.ReturnToAppAsync(request);

    // Call this from Main. When the browser comes back into the app, only the person who started the flow gets the code
    private void FinishOAuthFlowsOnJoin()
    {
        app.OnClientJoined(async client =>
        {
            if (await OAuth.TryCompleteAsync(client) is not { } result)
            {
                return;
            }

            if (!result.Succeeded)
            {
                Log.Instance.Info($"Connecting an account failed: {result.FailureReason}");
                return;
            }

            await ConnectAccountAsync(result.Purpose, result.Code!, result.CodeVerifier!);
        });
    }
    #endregion
}
