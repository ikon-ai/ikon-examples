namespace Ikon.App.Platform.Patterns.Examples;

file sealed class ConnectionExamples
{
    private static IReadOnlyList<string> ProjectsOf(string organisationId, string? workspaceId, IReadOnlyList<string> spaceIds) => [];

    #region example:connection-endpoint
    // Only a program an organisation admin connected reaches this: it sends Authorization: Bearer ikon_conn_...
    // The call runs with no signed-in user, so check what it asks for against the grant
    [HttpGet("/projects", Auth = EndpointAuth.Connection)]
    public HttpResult Projects(HttpCallContext context)
    {
        if (context.Connection is not { } connection)
        {
            return HttpResult.Unauthorized();
        }

        // The grant names the organisation and a workspace, some apps, or neither (the whole organisation)
        return HttpResult.Ok(ProjectsOf(connection.OrganisationId, connection.WorkspaceId, connection.SpaceIds));
    }
    #endregion

    #region example:connection-callback
    // The callback an IKON app named when it asked. Public, because the platform posts to it with no
    // credential: accept only a delivery with the id and secret of the ask, and store the key as a secret
    [HttpPost("/connected", Auth = EndpointAuth.Public)]
    public HttpResult Connected(IkonBackend.ConnectionGrant grant)
    {
        if (PendingAsk is not { } ask || !ask.Matches(grant))
        {
            return HttpResult.Unauthorized();
        }

        PendingAsk = null;
        StoreKey(grant.Key, grant.Organisation);
        return HttpResult.Ok();
    }
    #endregion

    // What IkonBackend.AskToConnectAsync returned for the ask that named the callback
    private IkonBackend.ConnectionAsk? PendingAsk { get; set; }

    private static void StoreKey(string key, string organisationId)
    {
    }

    #region example:connection-ask
    // A program outside IKON asks, shows the code to the person who approves, and collects its key once
    public static async Task<IkonBackend.ConnectionGrant?> ConnectAsync(string appId, CancellationToken ct)
    {
        var ask = await IkonBackend.AskToConnectAsync(appId, "Nightly sync", ct: ct);
        Log.Instance.Info($"Approve code {ask.Code} in the Portal under Connections");

        while (ask.PollToken is { } pollToken && !ct.IsCancellationRequested)
        {
            var collected = await IkonBackend.CollectConnectionAsync(ask.Id, pollToken, ct: ct);

            if (collected.State != IkonBackend.ConnectionCollectState.Pending)
            {
                return collected.Grant;
            }

            await Task.Delay(TimeSpan.FromSeconds(3), ct);
        }

        return null;
    }
    #endregion
}
