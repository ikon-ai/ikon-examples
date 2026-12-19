public record IdentityProbe(string Instance, string UserId, string Id, string Tenant, string Hash);

public partial class Validation
{
    // Made once per instance, so two pages (or a page and an endpoint call) that show the same value
    // reached the same instance, which the identity fields alone cannot show: two instances of one
    // identity would show the same fields
    private readonly string _instanceNonce = Guid.NewGuid().ToString("N")[..16];

    private readonly ClientReactive<string> _identityUserToken = new("");

    // The validation battery calls these to check that a request reaches the instance its identity names
    // and no other. {userId} names a field the platform fills, so it stays a plain path segment: a caller
    // who writes another user's id there still reaches the instance that has no user
    [HttpGet("/identity/{id}/probe", Auth = EndpointAuth.Public)]
    public IdentityProbe IdentityProbeByPath() => CurrentIdentityProbe();

    [HttpGet("/identity/{userId}/{id}/probe", Auth = EndpointAuth.Public)]
    public IdentityProbe IdentityProbeNamingUser(string userId) => CurrentIdentityProbe();

    [HttpGet("/identity/{id}/mine", Auth = EndpointAuth.User)]
    public IdentityProbe IdentityProbeForUser() => CurrentIdentityProbe();

    private IdentityProbe CurrentIdentityProbe() => new(_instanceNonce, app.SessionIdentity.UserId ?? "", app.SessionIdentity.Id,
        app.SessionIdentity.Tenant ?? "", app.GlobalState.SessionIdentityHash);

    private async Task MintIdentityUserTokenAsync()
    {
        int clientId = ReactiveScope.ClientId;
        var clientContext = app.GlobalState.GetClientContext(clientId);

        if (clientContext == null || string.IsNullOrEmpty(clientContext.UserId))
        {
            _identityUserToken.SetFor(clientId, "FAIL the client has no user id");
            return;
        }

        try
        {
            var minted = await app.MintUserTokenAsync(nameof(IdentityProbeForUser), clientContext.UserId);
            _identityUserToken.SetFor(clientId, minted.Token);
        }
        catch (Exception ex)
        {
            _identityUserToken.SetFor(clientId, $"FAIL {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void RenderIdentityProbeCard(UIView view)
    {
        view.Box([Card.Default, "p-6"], content: view =>
        {
            view.Text([Text.H3, "mb-4"], "Instance");
            var clientContext = app.GlobalState.GetClientContext(ReactiveScope.ClientId);
            RenderFieldGrid(view,
                ("Instance", v => v.Text([Text.Body], _instanceNonce, props: TestId("identity-instance"))),
                ("UserId", v => v.Text([Text.Body], Displayed(app.SessionIdentity.UserId ?? ""), props: TestId("identity-user-id"))),
                ("Client user", v => v.Text([Text.Body], Displayed(clientContext?.UserId ?? ""), props: TestId("identity-client-user-id"))),
                ("Id", v => v.Text([Text.Body], Displayed(app.SessionIdentity.Id), props: TestId("identity-id"))),
                ("Tenant", v => v.Text([Text.Body], Displayed(app.SessionIdentity.Tenant ?? ""), props: TestId("identity-tenant"))),
                ("Host label", v => v.Text([Text.Body], Displayed(clientContext?.HostLabel ?? ""), props: TestId("identity-host-label"))),
                ("Hash", v => v.Text([Text.Body], Displayed(app.GlobalState.SessionIdentityHash), props: TestId("identity-hash"))));

            view.Row(["flex-wrap gap-3 mt-4"], content: row =>
            {
                row.Button([Button.OutlineMd], text: "Mint user token", onClick: MintIdentityUserTokenAsync, props: TestId("identity-mint-token"));
            });

            if (!string.IsNullOrEmpty(_identityUserToken.Value))
            {
                view.Text([Text.Caption, "mt-2 break-all"], _identityUserToken.Value, props: TestId("identity-user-token"));
            }
        });
    }
}
