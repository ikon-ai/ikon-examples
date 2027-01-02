namespace Ikon.App.Platform.Patterns.Examples;

// The profiles-and-roles guide sections.

#region example:profiles-attributes-type
public sealed class ReaderAttributes : IProfileAttributes
{
    public bool WeeklyDigest { get; set; }
    public string FavouriteTopic { get; set; } = "";
}
#endregion

file sealed class AppPermissionExamples(IApp<SessionIdentity, ClientParameters> app)
{
    #region example:profiles-permission-check
    public async Task PublishAsync(long postId)
    {
        if (!await app.Permissions.HoldsAsync(ReactiveScope.UserId, "publish"))
        {
            throw new UnauthorizedAccessException($"User {ReactiveScope.UserId} may not publish");
        }

        // ...
    }
    #endregion
}
