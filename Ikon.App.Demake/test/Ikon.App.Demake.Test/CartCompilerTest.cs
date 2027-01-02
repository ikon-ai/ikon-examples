using Ikon.App.Demake;

namespace Ikon.App.Demake.Test;

public class CartCompilerTest
{
    private static string Game(string update) => $$"""
        public sealed class TryCart : Cart
        {
            private readonly List<int> _numbers = [3, 1, 2];
            private int _score;
            public override string Id => "try";
            public override string Title => "TRY";
            public override string Blurb => "A TEST.";
            public override void Init(Chip chip) { }
            public override void Update(Chip chip) { {{update}} }
            public override void Draw(Chip chip) { chip.Cls(Ink.Night); chip.Print($"SCORE {_score:0}", 8, 8, Ink.White); }
        }
        """;

    [Fact]
    public void AnOrdinaryGameCompilesAndRuns()
    {
        var compiled = CartCompiler.Compile(Game("""
            foreach (var number in _numbers.Where(n => n > 1).OrderBy(n => n)) { _score += Math.Max(number, 0); }
            if (chip.BtnP(0, Pad.A)) { _score += (int)MathF.Sin(_score); }
            var (left, right) = (1, "TEXT".Length);
            _score += left + right + chip.Rnd.Next(4);
            """));

        CartForge.BootTest(compiled);
        Assert.Equal("try", compiled.Id);
    }

    [Theory]
    [InlineData("_score = System.IO.File.ReadAllText(\"/etc/passwd\").Length;")]
    [InlineData("_score = chip.GetType().Name.Length;")]
    [InlineData("_score = typeof(Cart).Assembly.GetTypes().Length;")]
    [InlineData("Action a = () => { }; _score = a.Method.Name.Length;")]
    [InlineData("_score = Type.GetType(\"System.Environment\") == null ? 0 : 1;")]
    [InlineData("_score = Environment.ProcessId;")]
    [InlineData("_score = AppDomain.CurrentDomain.Id;")]
    [InlineData("System.Threading.Thread.Sleep(1);")]
    [InlineData("_score = new Random().Next();")]
    [InlineData("_score = Random.Shared.Next();")]
    [InlineData("_score = DateTime.Now.Second;")]
    [InlineData("var file = System.IO.Path.GetTempPath(); _score = file.Length;")]
    public void AGameThatReachesOutsideTheConsoleIsRefused(string update)
    {
        Assert.Throws<ArgumentException>(() => CartCompiler.Compile(Game(update)));
    }

    [Theory]
    [InlineData("CartCompiler.Compile(\"\");")]
    [InlineData("_score = new Ikon.App.Demake.Protocol.DemakePad().Buttons > 0 ? 1 : 0;")]
    public void AGameCannotReachTheAppAroundTheConsole(string update)
    {
        Assert.Throws<ArgumentException>(() => CartCompiler.Compile(Game(update)));
    }

    [Theory]
    [InlineData("while (true) { }")]
    [InlineData("for (;;) ;")]
    [InlineData("again: _score++; goto again;")]
    [InlineData("while (true) { try { while (true) { _score++; } } catch { } }")]
    [InlineData("foreach (var n in Endless()) { _score += n; } IEnumerable<int> Endless() { while (true) { yield return 1; } }")]
    [InlineData("_score = Endless().Count(); IEnumerable<int> Endless() { while (true) { yield return 1; } }")]
    [InlineData("var kept = new List<int[]>(); while (true) { kept.Add(new int[250_000]); }")]
    [InlineData("int Deeper(int n) => Deeper(n + 1) + 1; _score = Deeper(0);")]
    [InlineData("Func<int, int> deeper = null; deeper = n => deeper(n + 1) + 1; _score = deeper(0);")]
    [InlineData("_score = new Mirror().Me;")]
    [InlineData("_score = new Doll().Size;")]
    [InlineData("_score = new Shell().Size;")]
    [InlineData("var ring = new Ring(); ring.Next = ring; _score = ring.GetHashCode();")]
    [InlineData("var ring = new Ring(); ring.Next = ring; _score = ring.ToString().Length;")]
    public void AGameThatNeverEndsIsStopped(string update)
    {
        const string things = """

            public class Mirror { public int Me => Me + 1; }
            public class Doll { private readonly Doll _inside = new(); public int Size = 1; }
            public struct Shell { private object _inside = new Shell(); public int Size = 1; public Shell() { } }
            public record Ring { public Ring Next; }
            """;
        var compiled = CartCompiler.Compile(Game(update) + things);

        Assert.IsType<InvalidOperationException>(EndlessGame.StoppedBy(() => CartForge.BootTest(compiled)));
    }

    [Theory]
    [InlineData("public class Doll { public Doll() : this(new Doll()) { } public Doll(Doll inside) { } }")]
    [InlineData("public class Doll { ~Doll() { while (true) { } } }")]
    public void AGameThatRunsWhereItCannotBeStoppedIsRefused(string things)
    {
        Assert.Throws<ArgumentException>(() => CartCompiler.Compile(Game("") + things));
    }

    [Fact]
    public void TheGuardChangesNothingInAGameThatEnds()
    {
        var compiled = CartCompiler.Compile(Game("""
            var log = new List<string>();
            Action<string> say = text => log.Add(text);
            Action quit = () => throw new InvalidOperationException("over");
            try { quit(); } catch (InvalidOperationException) { say("over"); }
            var spot = new Spot(1, 2) { X = 3 };
            say(spot.ToString());
            say((spot == new Spot(3, 2)).ToString());
            say(new Named("a").ToString());
            say(new Grid()[4].ToString());
            var counter = new Counter { Count = 5 };
            say(counter.Count.ToString());
            say(((int)(counter + counter)).ToString());
            switch (log.Count) { case 7: goto case 8; case 8: say("eight"); break; }
            do { _score++; } while (_score < 3);
            foreach (var (a, b) in new[] { (1, 2) }) _score += a + b;
            say(_score.ToString());
            var told = string.Join("|", log);
            if (told != "over|Spot { X = 3, Y = 2 }|True|a!|8|10|20|eight|6") { throw new InvalidOperationException(told); }
            _score = 0;
            """) + """

            public record Spot(int X, int Y);
            public record Named(string Name) { public override string ToString() => Name + "!"; }
            public class Grid { public int this[int i] => i * 2; }
            public class Counter
            {
                private int _count;
                public int Count { get => _count; set => _count = value * 2; }
                public static Counter operator +(Counter a, Counter b) => new() { _count = a._count + b._count };
                public static explicit operator int(Counter c) => c._count;
            }
            """);

        CartForge.BootTest(compiled);
    }
}
