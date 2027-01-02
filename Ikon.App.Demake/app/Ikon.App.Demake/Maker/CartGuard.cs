namespace Ikon.App.Demake;

/// <summary>
/// Stops a made game that would never end or that asks for too much memory. <see cref="CartGuardWriter"/> puts a
/// call here into every loop and function of the game, and around every number that sets how long a new array,
/// text or list is. The guard counts steps instead of time, so a game stops at the same place on every computer.
/// </summary>
/// <remarks>
/// What this cannot bound, and why a stranger's game does not run inside the server: one call to the framework is
/// a single step however long it runs (a sum over sequences joined to themselves many times), the framework calls
/// itself as deep as a game's data is nested without checking the stack (the hash of tuples nested a hundred
/// thousand deep ends the whole process), and the memory a game keeps from frame to frame cannot be told apart
/// from the server's own.
/// </remarks>
public static class CartGuard
{
    /// <summary>How many loop turns and calls a game may make in one run, which is one frame. An ordinary frame makes some thousands.</summary>
    internal const int MostSteps = 20_000_000;

    /// <summary>How much memory a game may allocate in one run.</summary>
    internal const long MostBytes = 64L * 1024 * 1024;

    /// <summary>The largest array a game may make.</summary>
    internal const long MostBlockBytes = 16L * 1024 * 1024;

    /// <summary>The longest text, list or sequence a game may ask the framework for with one number.</summary>
    internal const int MostCount = 1_000_000;

    private static readonly AsyncLocal<int?> FewerSteps = new();
    private static readonly AsyncLocal<long?> FewerBytes = new();

    [ThreadStatic] private static bool _isRunning;
    [ThreadStatic] private static int _steps;
    [ThreadStatic] private static int _mostSteps;
    [ThreadStatic] private static long _mostBytes;
    [ThreadStatic] private static long _bytesBefore;
    [ThreadStatic] private static long _block;

    /// <summary>The first field of every class in a game. It is part of a record's equality, so comparing records that hold each other stops too.</summary>
    public readonly struct Mark : IEquatable<Mark>
    {
        public bool Equals(Mark other)
        {
            Enter();
            return true;
        }

        public override bool Equals(object? obj) => obj is Mark other && Equals(other);

        public override int GetHashCode()
        {
            Enter();
            return 0;
        }
    }

    /// <summary>The start of a function. Without this check, a function that calls itself for ever would end the whole server.</summary>
    /// <exception cref="InsufficientExecutionStackException">The functions have called each other too deep.</exception>
    public static Mark Enter()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Step();
        return default;
    }

    /// <summary>One turn of a loop.</summary>
    /// <exception cref="InvalidOperationException">The game has done more in this run than it may.</exception>
    public static void Step()
    {
        if (!_isRunning)
        {
            return;
        }

        if (++_steps > _mostSteps)
        {
            // It stays over the limit, so a game that catches this gets no further
            _steps = _mostSteps;
            throw new InvalidOperationException("The game did not finish its frame. A loop or a function in it never ends.");
        }

        // Read on every step, which costs a few nanoseconds. Read every 16th, a game could make sixteen arrays of
        // MostBlockBytes between two readings, which is more than an instance has.
        if (GC.GetAllocatedBytesForCurrentThread() - _bytesBefore > _mostBytes)
        {
            throw new InvalidOperationException("The game used too much memory in one frame");
        }
    }

    /// <summary>The length of an array the game is about to make, or of its first dimension.</summary>
    /// <exception cref="InvalidOperationException">The array would be too large.</exception>
    public static int Size<T>(int length)
    {
        _block = 1;
        return Times<T>(length);
    }

    /// <inheritdoc cref="Size{T}(int)"/>
    public static long Size<T>(long length)
    {
        _block = 1;
        return Times<T>(length);
    }

    /// <summary>The length of one more dimension of that array.</summary>
    /// <exception cref="InvalidOperationException">The array would be too large.</exception>
    public static int Times<T>(int length) => (int)Times<T>((long)length);

    /// <inheritdoc cref="Times{T}(int)"/>
    public static long Times<T>(long length)
    {
        // Making an array with a length below zero throws by itself, so such a length is not checked here
        if (length > MostBlockBytes || (_block *= Math.Max(length, 0)) > MostBlockBytes / Unsafe.SizeOf<T>())
        {
            throw new InvalidOperationException("The game asked for too large an array");
        }

        return length;
    }

    /// <summary>A number that tells the framework how long to make a text, a list or a sequence.</summary>
    /// <exception cref="InvalidOperationException">It is more than a game may ask for.</exception>
    public static int Count(int count)
    {
        if (count > MostCount)
        {
            throw new InvalidOperationException($"The game asked for {count} of something at once. The most is {MostCount}.");
        }

        return count;
    }

    /// <summary>
    /// Lowers the step limit for the runs that start inside the returned scope. A test of a game that never ends
    /// proves the same with a hundred thousand steps as with twenty million, and takes a hundredth of the time.
    /// </summary>
    internal static IDisposable LimitSteps(int most) => new Lowered<int>(FewerSteps, Math.Min(most, MostSteps));

    /// <summary>The same for the bytes a game may allocate in one run, so that a test of it allocates little.</summary>
    internal static IDisposable LimitBytes(long most) => new Lowered<long>(FewerBytes, Math.Min(most, MostBytes));

    /// <summary>Runs a game's code with the limits on.</summary>
    internal static void Run(Action play) => Run(() =>
    {
        play();
        return true;
    });

    /// <inheritdoc cref="Run(Action)"/>
    internal static T Run<T>(Func<T> play)
    {
        if (_isRunning)
        {
            return play();
        }

        _isRunning = true;
        _steps = 0;
        (_mostSteps, _mostBytes) = (FewerSteps.Value ?? MostSteps, FewerBytes.Value ?? MostBytes);
        _bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        try
        {
            return play();
        }
        finally
        {
            _isRunning = false;
        }
    }

    private sealed class Lowered<T> : IDisposable
        where T : struct
    {
        private readonly AsyncLocal<T?> _limit;
        private readonly T? _before;

        public Lowered(AsyncLocal<T?> limit, T lowered)
        {
            (_limit, _before) = (limit, limit.Value);
            limit.Value = lowered;
        }

        public void Dispose() => _limit.Value = _before;
    }
}
