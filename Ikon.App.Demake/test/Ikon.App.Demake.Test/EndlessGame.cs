using Ikon.App.Demake;

namespace Ikon.App.Demake.Test;

/// <summary>Runs a game that the guard must stop.</summary>
internal static class EndlessGame
{
    /// <summary>The guard stops a game by counting, so a hundred thousand steps prove what twenty million do.</summary>
    private const int Steps = 100_000;

    /// <summary>Far longer than any of these games takes, and short enough that a guard that fails is seen.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs the game on a thread of its own with a low step limit. If the guard does not stop it, the test fails
    /// here and the test run goes on, where a game on the test's own thread would hang it.
    /// </summary>
    /// <returns>What stopped the game.</returns>
    public static Exception StoppedBy(Action game)
    {
        Exception? thrown = null;

        var thread = new Thread(() =>
        {
            try
            {
                using var fewer = CartGuard.LimitSteps(Steps);
                game();
            }
            catch (Exception e)
            {
                thrown = e;
            }
        })
        {
            IsBackground = true,
        };

        thread.Start();
        Assert.True(thread.Join(Longest), "The game was still running after 30 seconds");

        Assert.True(thrown != null, "The game ended by itself");
        return thrown!;
    }
}
