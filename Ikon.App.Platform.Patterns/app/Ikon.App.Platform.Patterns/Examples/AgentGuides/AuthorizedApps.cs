namespace Ikon.App.Platform.Patterns.Examples;

// The authorized-apps guide sections. Not called by the app: a local run has no organisation that authorized it.

file static class AuthorizedAppsExamples
{
    #region example:act-for-member
    private static async Task<List<string>> CatalogueOfAsync(Context context)
    {
        // The organisation that lets the app act for its members, or null when none does. When several
        // do, take the one the person works in
        var authorization = (await IkonBackend.Instance.GetAppAuthorizationsAsync())
            .FirstOrDefault(granted => granted.Rights.Contains("act-for-members"));

        if (authorization is null)
        {
            return [];
        }

        // IkonBackend.Instance holds the app server's own token. Only a deployed app has one, and
        // DelegationClaims is empty until an organisation authorizes the app with act-for-members
        var userToken = await IkonBackend.Instance.DelegateUserTokenAsync(
            context.UserId, DelegationProof.FromClaims(context.DelegationClaims), authorization.Organisation);

        // The same calls, now made as the person: the catalogue lists only the apps they may see
        var catalogue = await IkonBackend.ForToken(userToken).GetCatalogueAsync(authorization.Organisation);
        return catalogue
            .Where(listing => listing.Available)
            .Select(listing => $"{listing.Name}: {listing.OneLine} {IkonBackend.Instance.AppUrl(listing)}")
            .ToList();
    }
    #endregion
}
