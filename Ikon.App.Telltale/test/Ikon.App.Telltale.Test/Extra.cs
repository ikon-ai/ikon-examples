/// <summary>
/// A test of the sweep tier: it simulates far more plant than a per-commit test may, so it runs only where <c>IKON_ENABLE_EXTRA_TESTS</c> is "true" (CI's six-hourly run and a release).
/// The per-commit tests run the same cases over a few seeds.
/// </summary>
public sealed class ExtraTheoryAttribute : TheoryAttribute
{
    public ExtraTheoryAttribute()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("IKON_ENABLE_EXTRA_TESTS"), "true", StringComparison.OrdinalIgnoreCase))
        {
            Skip = "Sweep tier: set IKON_ENABLE_EXTRA_TESTS=true";
        }
    }
}
