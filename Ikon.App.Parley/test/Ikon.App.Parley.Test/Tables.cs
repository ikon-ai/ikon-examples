/// <summary>Tables for the tests to start from.</summary>
internal static class Tables
{
    /// <summary>A laid table at which these people sit, each under their id as name.</summary>
    public static Table With(params (string Id, string Language)[] people) =>
        people.Aggregate(Table.Laid, (t, p) => Rules.Sit(t, p.Id, p.Id, p.Language, isLow: false));
}
