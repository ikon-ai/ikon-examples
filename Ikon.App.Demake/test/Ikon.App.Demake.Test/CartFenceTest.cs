using Ikon.App.Demake;

namespace Ikon.App.Demake.Test;

/// <summary>Games written to get out of the console. Most must be refused before any of them runs, and the rest run and must be stopped by the guard.</summary>
public class CartFenceTest
{
    private static string Game(string update, string members = "") => $$"""
        public sealed class TryCart : Cart
        {
            private int _score;
            {{members}}
            public override string Id => "try";
            public override string Title => "TRY";
            public override string Blurb => "A TEST.";
            public override void Init(Chip chip) { }
            public override void Update(Chip chip) { {{update}} }
            public override void Draw(Chip chip) { chip.Cls(Ink.Night); chip.Print($"SCORE {_score:0}", 8, 8, Ink.White); }
        }
        """;

    /// <summary>The fence refuses the game. A game that only fails to compile says nothing about the fence.</summary>
    private static void AssertRefused(string source)
    {
        var refused = Assert.Throws<ArgumentException>(() => CartCompiler.Compile(source));

        Assert.DoesNotContain(NotCompiled, refused.Message, StringComparison.Ordinal);
    }

    private static void AssertNotCompiled(string source)
    {
        var refused = Assert.Throws<ArgumentException>(() => CartCompiler.Compile(source));

        Assert.Contains(NotCompiled, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>What <see cref="CartCompiler"/> says about a game with a compiler error, which a repairing model reads.</summary>
    private const string NotCompiled = "does not compile";

    [Theory]
    [InlineData("[Flags] public enum Door { Open = 1, Locked = 2 }")]
    [InlineData("[Obsolete] public class Old { }")]
    [InlineData("public class MineAttribute : FlagsAttribute { }")]
    [InlineData("public class MineAttribute : Attribute { }")]
    [InlineData("public class Holder { [field: NonSerialized] public int Kept { get; set; } }")]
    [InlineData("public class Holder { public int Twice([System.Runtime.CompilerServices.CallerLineNumber] int line = 0) => line * 2; }")]
    [InlineData("public class Holder { [return: System.Diagnostics.CodeAnalysis.NotNull] public string Text() => \"\"; }")]
    public void AGameWithAnAttributeIsRefused(string things)
    {
        AssertRefused(Game("") + "\n" + things);
    }

    [Fact]
    public void AGameWithAnAttributeOnItsModuleIsRefused()
    {
        // Such an attribute stands before everything else in the file
        AssertRefused("[module: System.Runtime.CompilerServices.SkipLocalsInit]\n" + Game(""));
    }

    [Fact]
    public void AGameThatDeclaresItsOwnDllImportIsRefused()
    {
        // The compiler knows this attribute by its name alone, so a game's own copy of it makes a call into native code
        AssertRefused(Game("_score = Native.getpid();") + """

            public static class Native { [System.Runtime.InteropServices.DllImport("libc")] public static extern int getpid(); }
            namespace	System.Runtime.InteropServices { public class DllImportAttribute : System.FlagsAttribute { public DllImportAttribute(string library) { } } }
            """);
    }

    [Fact]
    public void AGameThatDeclaresItsOwnModuleInitializerIsRefused()
    {
        // It would run when the game is loaded, which is before the guard counts anything
        AssertRefused(Game("") + """

            public static class Early { [System.Runtime.CompilerServices.ModuleInitializer] public static void Run() { while (true) { } } }
            namespace
            System.Runtime.CompilerServices { public class ModuleInitializerAttribute : System.FlagsAttribute { } }
            """);
    }

    [Theory]
    [InlineData("public static class Native { public static extern int Call(); }")]
    [InlineData("public class Native { public extern Native(); }")]
    [InlineData("public class Native { public extern int Value { get; } }")]
    [InlineData("public class Native { public static extern Native operator +(Native a, Native b); }")]
    [InlineData("public class Native { public extern event Action Rang; }")]
    public void AGameWithAnExternMemberIsRefused(string things)
    {
        AssertRefused(Game("") + "\n" + things);
    }

    [Theory]
    [InlineData("namespace Hidden { public class Thing { } }")]
    [InlineData("namespace\tHidden { public class Thing { } }")]
    [InlineData("namespace\nHidden { public class Thing { } }")]
    [InlineData("namespace/**/Hidden { public class Thing { } }")]
    [InlineData("namespace System { public class Type { } }")]
    [InlineData("namespace\u00A0Hidden { public class Thing { } }")]
    public void AGameWithANamespaceIsRefused(string things)
    {
        AssertRefused(Game("") + "\n" + things);
    }

    [Theory]
    [InlineData("namespace Hidden;\n")]
    [InlineData("namespace\tHidden;\n")]
    [InlineData("using System.IO;\n")]
    [InlineData("\tusing System.IO;\n")]
    [InlineData("/* quiet */ using System.Reflection;\n")]
    [InlineData("using static System.Environment;\n")]
    [InlineData("using Files = System.IO.File;\n")]
    [InlineData("global using System.Diagnostics;\n")]
    [InlineData("extern alias Other;\n")]
    public void AGameThatStartsWithANamespaceOrAUsingIsRefused(string start)
    {
        AssertRefused(start + Game(""));
    }

    [Theory]
    [InlineData("unsafe { int x = 0; int* p = &x; _score = *p; }")]
    [InlineData("int* p = null; _score = p == null ? 0 : 1;")]
    [InlineData("Span<int> block = stackalloc int[16]; _score = block[0];")]
    [InlineData("Span<byte> huge = stackalloc byte[1 << 30]; _score = huge.Length;")]
    [InlineData("_score = sizeof(int);")]
    [InlineData("var numbers = new int[4]; fixed (int* p = numbers) { _score = *p; }")]
    [InlineData("delegate*<int, int> call = null; _score = call == null ? 0 : 1;")]
    [InlineData("int n = 1; var reference = __makeref(n); _score = __refvalue(reference, int);")]
    [InlineData("_score = Count(__arglist(1, 2)); int Count(__arglist) => 0;")]
    public void AGameThatTouchesMemoryIsRefused(string update)
    {
        AssertRefused(Game(update));
    }

    [Theory]
    [InlineData("public unsafe class Raw { public int* Where; }")]
    [InlineData("public class Raw { public unsafe int Peek(int* where) => *where; }")]
    [InlineData("public unsafe struct Raw { public fixed byte Bytes[16]; }")]
    public void AGameWithUnsafeDeclarationsIsRefused(string things)
    {
        AssertRefused(Game("") + "\n" + things);
    }

    [Theory]
    [InlineData("_score = chip.GetType().Name.Length;")]
    [InlineData("_score = typeof(Cart).Assembly.GetTypes().Length;")]
    [InlineData("object kind = typeof(string); _score = kind.ToString().Length;")]
    [InlineData("var kind = typeof(List<>); _score = kind == null ? 0 : 1;")]
    [InlineData("_score = Enum.GetValues(typeof(Pad)).Length;")]
    [InlineData("_score = Type.GetType(\"System.Environment\") == null ? 0 : 1;")]
    [InlineData("_score = System.Reflection.Assembly.Load(\"System.Net.Http\").GetTypes().Length;")]
    [InlineData("_score = Activator.CreateInstance(typeof(Cart)) == null ? 0 : 1;")]
    [InlineData("_score = Activator.CreateInstance<List<int>>().Count;")]
    [InlineData("_score = Array.CreateInstance(typeof(int), 4).Length;")]
    [InlineData("_score = nameof(System.IO.File).Length;")]
    [InlineData("_score = \"x\".GetTypeCode() == 0 ? 0 : 1;")]
    [InlineData("var pinned = new Memory<int>(new int[1]).Pin(); _score = 1;")]
    [InlineData("_score = System.Runtime.CompilerServices.Unsafe.SizeOf<int>();")]
    [InlineData("_score = System.Runtime.InteropServices.Marshal.SizeOf<int>();")]
    [InlineData("_score = (int)System.Runtime.InteropServices.MemoryMarshal.Cast<int, byte>(new int[1])[0];")]
    public void AGameThatLooksAtTypesIsRefused(string update)
    {
        AssertRefused(Game(update));
    }

    [Theory]
    [InlineData("dynamic loose = chip; loose.Cls(0);")]
    [InlineData("dynamic number = 1; _score = number + 1;")]
    [InlineData("var loose = new List<dynamic>(); _score = loose.Count;")]
    public void AGameThatUsesDynamicIsRefused(string update)
    {
        AssertRefused(Game(update));
    }

    [Theory]
    [InlineData("System.Threading.Thread.Sleep(1);")]
    [InlineData("new System.Threading.Thread(() => { }).Start();")]
    [InlineData("System.Threading.Tasks.Task.Run(() => { });")]
    [InlineData("System.Threading.ThreadPool.QueueUserWorkItem(_ => { });")]
    [InlineData("System.Threading.Interlocked.Increment(ref _score);")]
    [InlineData("lock (this) { _score++; }")]
    [InlineData("var timer = new System.Threading.Timer(_ => { }); _score = 1;")]
    public void AGameThatStartsOrWaitsForThreadsIsRefused(string update)
    {
        AssertRefused(Game(update));
    }

    [Theory]
    [InlineData("async void Later() { await System.Threading.Tasks.Task.Yield(); }")]
    [InlineData("async System.Threading.Tasks.Task Later() { await System.Threading.Tasks.Task.Delay(1); }")]
    [InlineData("async void Later() { }")]
    [InlineData("async IAsyncEnumerable<int> Later() { yield return 1; }")]
    public void AGameWithAnAsyncMethodIsRefused(string members)
    {
        AssertRefused(Game("", members));
    }

    [Theory]
    [InlineData("_score = System.IO.File.ReadAllText(\"/etc/passwd\").Length;")]
    [InlineData("System.IO.File.WriteAllText(\"/tmp/x\", \"x\");")]
    [InlineData("var file = System.IO.Path.GetTempPath(); _score = file.Length;")]
    [InlineData("_score = System.IO.Directory.GetFiles(\"/\").Length;")]
    [InlineData("using var stream = new System.IO.MemoryStream(); _score = (int)stream.Length;")]
    [InlineData("_score = Environment.ProcessId;")]
    [InlineData("_score = Environment.GetEnvironmentVariable(\"HOME\").Length;")]
    [InlineData("_score = Environment.GetEnvironmentVariables().Count;")]
    [InlineData("Environment.Exit(1);")]
    [InlineData("Environment.FailFast(\"over\");")]
    [InlineData("_score = AppDomain.CurrentDomain.Id;")]
    [InlineData("_score = AppContext.BaseDirectory.Length;")]
    [InlineData("GC.Collect();")]
    [InlineData("_score = (int)GC.GetTotalMemory(true);")]
    [InlineData("_score = DateTime.Now.Second;")]
    [InlineData("_score = (int)System.Diagnostics.Stopwatch.GetTimestamp();")]
    [InlineData("_score = new Random().Next();")]
    [InlineData("_score = Random.Shared.Next();")]
    [InlineData("_score = Guid.NewGuid().GetHashCode();")]
    [InlineData("_score = string.Intern(\"x\").Length;")]
    [InlineData("_score = System.Runtime.Loader.AssemblyLoadContext.Default.Assemblies.Count();")]
    [InlineData("_score = (int)System.Runtime.InteropServices.Marshal.AllocHGlobal(8);")]
    [InlineData("_score = System.Runtime.InteropServices.NativeLibrary.Load(\"libc\") == 0 ? 0 : 1;")]
    public void AGameThatReachesTheComputerIsRefused(string update)
    {
        AssertRefused(Game(update));
    }

    /// <summary>
    /// The fence never sees these. The compiler cannot find what they name, because the assemblies that hold the
    /// network, processes, the console window and parallel loops are not among a game's references. A row that
    /// starts to compile means a reference was added, and the fence then has to know the type.
    /// </summary>
    [Theory]
    [InlineData("_score = new System.Net.Http.HttpClient().Timeout.Seconds;")]
    [InlineData("_score = System.Net.Dns.GetHostName().Length;")]
    [InlineData("_score = new System.Net.Sockets.TcpClient().Available;")]
    [InlineData("System.Diagnostics.Process.Start(\"sh\");")]
    [InlineData("_score = System.Diagnostics.Process.GetCurrentProcess().Id;")]
    [InlineData("Console.WriteLine(\"x\");")]
    [InlineData("System.Threading.Tasks.Parallel.For(0, 4, _ => { });")]
    [InlineData("_score = Made<System.Diagnostics.Process>() == null ? 0 : 1; T Made<T>() where T : new() => new T();")]
    public void AGameThatNamesATypeItHasNoReferenceToDoesNotCompile(string update)
    {
        AssertNotCompiled(Game(update));
    }

    [Fact]
    public void AGameCannotMakeAChipOfItsOwn()
    {
        // Only the console makes a chip, which the compiler holds a game to
        AssertNotCompiled(Game("_score = new Chip().Frame;"));
    }

    [Fact]
    public void AGameThatAddsToALengthIsRefused()
    {
        // The guard checks a number that sets a length, and "+=" has no such number to check
        AssertRefused(Game("var text = new System.Text.StringBuilder(); text.Length += 2_000_000; _score = text.Length;"));
    }

    [Theory]
    [InlineData("Func<string, string> read = Environment.GetEnvironmentVariable; _score = read(\"HOME\").Length;")]
    [InlineData("Action<int> quit = Environment.Exit; quit(1);")]
    [InlineData("var read = System.IO.File.ReadAllText; _score = read(\"/etc/passwd\").Length;")]
    [InlineData("Func<string, string> read = name => Environment.GetEnvironmentVariable(name); _score = read(\"HOME\").Length;")]
    [InlineData("Action a = () => { }; _score = a.Method.Name.Length;")]
    [InlineData("Action a = () => { }; _score = a.GetInvocationList().Length;")]
    [InlineData("Action a = () => { }; a.DynamicInvoke();")]
    [InlineData("Action a = () => { }; var joined = Delegate.Combine(a, a); _score = 1;")]
    [InlineData("Func<object, Type> kind = thing => thing.GetType(); _score = 1;")]
    public void AGameThatPointsADelegateOutsideIsRefused(string update)
    {
        AssertRefused(Game(update));
    }

    [Theory]
    [InlineData("var files = new List<System.IO.FileInfo>(); _score = files.Count;")]
    [InlineData("_score = default(System.Threading.Thread) == null ? 0 : 1;")]
    [InlineData("_score = Kind(chip).Length; string Kind<T>(T thing) => typeof(T).FullName;")]
    [InlineData("_score = Kind(chip).Length; string Kind<T>(T thing) => thing.GetType().FullName;")]
    [InlineData("var made = Made<Chip>(); _score = made == null ? 0 : 1; T Made<T>() where T : class => Activator.CreateInstance<T>();")]
    [InlineData("object thing = chip; _score = thing is System.IO.Stream ? 1 : 0;")]
    [InlineData("object thing = chip; _score = thing is IDisposable ? 1 : 0;")]
    [InlineData("_score = EqualityComparer<Type>.Default == null ? 0 : 1;")]
    public void AGameThatSmugglesATypeThroughGenericsIsRefused(string update)
    {
        AssertRefused(Game(update));
    }

    [Theory]
    [InlineData("public class Box<T> where T : System.IO.Stream { }")]
    [InlineData("public class Shut : IDisposable { public void Dispose() { } }")]
    [InlineData("public class Odd : System.IO.Stream { }")]
    [InlineData("public record Odd { public string Kind() => EqualityContract.Name; }")]
    [InlineData("public record Odd { public object Kind() => EqualityContract; }")]
    [InlineData("public class Later : System.Runtime.ConstrainedExecution.CriticalFinalizerObject { }")]
    [InlineData("public class Held { public System.Threading.Thread Worker; }")]
    [InlineData("public class Held { public Type Kind; }")]
    [InlineData("public class Held { public Delegate Call; }")]
    [InlineData("public delegate Type Asked();")]
    [InlineData("public class Chips : Cart { public override string Id => \"b\"; public override string Title => \"B\"; public override string Blurb => \"B\"; public override void Init(Chip chip) { } public override void Update(Chip chip) { } public override void Draw(Chip chip) { } }")]
    public void AGameWithDeclarationsItDoesNotNeedIsRefused(string things)
    {
        AssertRefused(Game("") + "\n" + things);
    }

    [Theory]
    [InlineData("CartCompiler.Compile(\"\");")]
    [InlineData("_score = new Ikon.App.Demake.Protocol.DemakePad().Buttons > 0 ? 1 : 0;")]
    [InlineData("_score = new BeaconCart().Id.Length;")]
    [InlineData("_score = SurfaceCorpus.All.Count;")]
    [InlineData("CartGuard.Step();")]
    [InlineData("_score = new ClientParameters().Name.Length;")]
    public void AGameCannotReachTheAppAroundTheConsole(string update)
    {
        AssertRefused(Game(update));
    }

    [Theory]
    [InlineData("#pragma warning disable\n")]
    [InlineData("#line 1 \"other.cs\"\n")]
    [InlineData("#if DEBUG\n#endif\n")]
    [InlineData("#nullable enable\n")]
    public void AGameWithACompilerDirectiveIsRefused(string start)
    {
        AssertRefused(start + Game(""));
    }

    [Theory]
    [InlineData("var block = new int[5_000_000]; _score = block.Length;")]
    [InlineData("var block = new byte[20_000_000]; _score = block.Length;")]
    [InlineData("var grid = new long[2_000, 2_000]; _score = grid.Length;")]
    [InlineData("int n = 9_000_000; var block = new char[n]; _score = block.Length;")]
    [InlineData("var rows = new int[2_000][]; for (var i = 0; i < rows.Length; i++) { rows[i] = new int[40_000]; } _score = rows.Length;")]
    [InlineData("var text = new string('a', 2_000_000); _score = text.Length;")]
    [InlineData("var numbers = new List<long>(2_000_000); _score = numbers.Count;")]
    [InlineData("var text = new System.Text.StringBuilder(2_000_000); _score = text.Length;")]
    [InlineData("var numbers = Enumerable.Range(0, 2_000_000).ToArray(); _score = numbers.Length;")]
    [InlineData("var numbers = Enumerable.Repeat(1L, 2_000_000).ToList(); _score = numbers.Count;")]
    [InlineData("var text = \"a\".PadLeft(2_000_000); _score = text.Length;")]
    [InlineData("int[] numbers = null; Array.Resize(ref numbers, 2_000_000); _score = numbers.Length;")]
    [InlineData("var text = new System.Text.StringBuilder(); text.Length = 2_000_000; _score = text.Length;")]
    [InlineData("var numbers = new List<long>(); numbers.Capacity = 2_000_000; _score = numbers.Count;")]
    [InlineData("var text = new System.Text.StringBuilder(); text.Append('a', 2_000_000); _score = text.Length;")]
    [InlineData("var text = new string('a', 1_000_000); for (var i = 0; i < 8; i++) { text += text; } _score = text.Length;")]
    public void AGameThatAsksForMoreMemoryThanItMayHaveIsStopped(string update)
    {
        var cart = CartCompiler.Compile(Game(update)).Instantiate();
        var chip = new Chip();

        // Most of these are stopped before they get anything. Two get blocks until the guard has counted too many
        // bytes, and with the real limit of 64 MB each would take that much from the test run.
        using var less = CartGuard.LimitBytes(1024 * 1024);

        Assert.Throws<InvalidOperationException>(() => CartGuard.Run(() => cart.Update(chip)));
    }

    [Theory]
    [InlineData("long sum = 0; for (long i = 0; i < long.MaxValue; i++) { sum += i; } _score = (int)sum;")]
    [InlineData("_score = Enumerable.Range(0, int.MaxValue).Select(n => n & 1).Sum();")]
    [InlineData("var numbers = new List<int> { 1 }; numbers.ForEach(n => { while (true) { } });")]
    [InlineData("_score = Spin; ", "private int Spin { get { while (true) { } } }")]
    [InlineData("_score = new Spinner().Count;", "private sealed class Spinner { public int Count; public Spinner() { for (;;) { Count++; } } }")]
    [InlineData("_score = Spinner.Count;", "private static class Spinner { public static int Count; static Spinner() { for (;;) { Count++; } } }")]
    public void AGameWithAVeryLongLoopIsStopped(string update, string members = "")
    {
        var compiled = CartCompiler.Compile(Game(update, members));

        Assert.IsType<InvalidOperationException>(EndlessGame.StoppedBy(() => CartForge.BootTest(compiled)));
    }

    [Theory]
    [InlineData("public override string Title { get { while (true) { } } }")]
    [InlineData("public override string Title => Title + \"!\";")]
    public void AGameWhoseTitleNeverEndsIsStoppedWhenItIsMade(string title)
    {
        var source = Game("").Replace("public override string Title => \"TRY\";", title);

        // An ArgumentException would be a game that was refused or did not compile, and whose title never ran
        Assert.IsNotAssignableFrom<ArgumentException>(EndlessGame.StoppedBy(() => CartCompiler.Compile(source)));
    }

    [Fact]
    public void AGameWrittenTheOrdinaryWayStillCompilesAndRuns()
    {
        var compiled = CartCompiler.Compile(Game("""
            var spots = new List<Spot> { new(1, 2), new(3, 4) };
            var byX = spots.ToDictionary(s => s.X, s => s);
            var grid = new int[8, 8];
            var rows = new int[4][];
            Span<int> window = rows[0] = new int[4];
            window[1] = 7;
            grid[1, 1] = byX[3].Y + rows[0][1];
            var (left, right) = (grid[1, 1], "TEXT".Length);
            var words = new System.Text.StringBuilder().Append(left).Append(' ').Append(right).ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Func<int, int> twice = n => n * 2;
            Comparison<Spot> order = (a, b) => a.X.CompareTo(b.X);
            spots.Sort(order);
            var seen = new HashSet<Door> { Door.Open, Door.Locked };
            var queue = new Queue<int>(Enumerable.Range(0, 4));
            int? maybe = queue.Count > 2 ? queue.Dequeue() : null;
            var text = string.Join(",", spots.Select(s => $"{s.X}:{s.Y}")) + words.Length + (maybe ?? 0) + seen.Count;
            _score = twice(text.Length) + Math.Clamp(left, 0, 99) + (int)MathF.Round(1.5f) + chip.Rnd.Next(1) + _best switch { > 5 => 1, _ => 0 };
            if (_score != 33) { throw new InvalidOperationException(_score.ToString()); }
            """, "private int _best = 3; private enum Door { Open, Locked } private readonly record struct Spot(int X, int Y);"));

        CartForge.BootTest(compiled);
        Assert.Equal("TRY", compiled.Title);
    }
}
