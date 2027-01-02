/// <summary>
/// Plays made-up hands to the rules, as the page does: puppet.js makes the points a hand finder would give, gestures.js reads them,
/// and lump.js turns them into tools and shapes the lump. No real person's hand is in these tests.
/// </summary>
public sealed class Hands
{
    public const double Wide = 3.2;
    public const double High = 2.4;

    private const string Harness =
        """
        import * as L from 'lump';
        import * as G from 'gestures';
        import * as P from 'puppet';

        export const D = L.D;
        export const fresh = () => L.newLump();
        const shake = (seed) => { let s = seed; return () => { s = (s * 16807) % 2147483647; return (s / 2147483647 - 0.5) * 0.004; }; };

        // Plays a film at 10 pictures a second, as a slow camera would, with the shaking a camera gives. Returns how often each kind of tool was used.
        export function film(lump, name, wide, high) {
          const hands = [G.createHand(), G.createHand()];
          const mems = [L.newHandMemory(0), L.newHandMemory(1)];
          const jitter = shake(7);
          const used = [0, 0, 0, 0, 0, 0, 0];
          for (let t = 0; t < P.FILMS[name].length + 0.3; t += 1 / 10) {
            const now = P.filmAt(name, t);
            const tools = [];
            for (let h = 0; h < 2; h++) {
              const points = now[h] ? P.seen(now[h], wide, high).map((p) => ({ x: p.x + jitter(), y: p.y + jitter(), z: 0 })) : null;
              tools.push(...L.handTools(lump, hands[h].read(points, t, wide, high), mems[h]));
            }
            for (const tool of tools) used[tool.k]++;
            L.apply(lump, L.unpackTools(L.packTools(tools), 0));
            // A fifth as often as the page settles, and not at all while no hand is near and the glass lies still.
            // That is enough to see what the hands did, and keeps the test short
            if (tools.length > 0 || lump.moved > 2e-4) L.settle(lump, 1);
          }
          for (let rest = 0; rest < 16 && (rest < 4 || lump.moved > 2e-4); rest++) L.settle(lump, 1);
          return used;
        }

        // What gestures.js makes of one made-up hand held for a while
        export function hold(hand, seconds, wide, high, from) {
          const reader = from || G.createHand();
          const jitter = shake(11);
          let seen = null;
          reader.t = reader.t || 0;
          for (let t = 0; t < seconds; t += 1 / 30) {
            reader.t += 1 / 30;
            const points = hand ? P.seen(hand, wide, high).map((p) => ({ x: p.x + jitter(), y: p.y + jitter(), z: 0 })) : null;
            seen = reader.read(points, reader.t, wide, high);
          }
          return [reader, JSON.stringify({ seen: seen.seen, x: seen.x, y: seen.y, pinch: seen.pinch, grip: seen.grip, chop: seen.chop, open: seen.open, depth: seen.depth })];
        }

        export const span = (lump) => [Math.min(...lump.x), Math.max(...lump.x), Math.min(...lump.y), Math.max(...lump.y), Math.min(...lump.z), Math.max(...lump.z)];
        // How close grains lie, in rests: the closest two, and for each grain its nearest one, on average and at most
        export const spacing = (lump) => {
          let [closest, sum, most] = [9, 0, 0];
          for (let i = 0; i < lump.n; i++) {
            let nearest = 9;
            for (let j = 0; j < lump.n; j++) if (j !== i) nearest = Math.min(nearest, Math.hypot(lump.x[i] - lump.x[j], lump.y[i] - lump.y[j], lump.z[i] - lump.z[j]));
            closest = Math.min(closest, nearest);
            sum += nearest;
            most = Math.max(most, nearest);
          }
          return [closest / L.D, sum / lump.n / L.D, most / L.D];
        };
        export const apply = (lump, tools) => L.apply(lump, JSON.parse(tools));
        export const settle = (lump, n) => L.settle(lump, n);
        export const at = (lump, i) => [lump.x[i], lump.y[i], lump.z[i]];
        export const pieces = (lump) => [lump.pieces, ...lump.sizes];
        export const front = (lump, x, y) => { const f = L.frontAt(lump, x, y, 0.15); return f ? [f.i, f.z] : [-1, 0]; };
        export const grabSet = (lump, x, y, z, r) => L.grabSet(lump, x, y, z, r);
        // How far a grain stands off the middle of the grains it touches, in rests
        export const sticksOut = (lump, i) => {
          let [cx, cy, cz, near] = [0, 0, 0, 0];
          for (let j = 0; j < lump.n; j++) {
            if (j === i || Math.hypot(lump.x[j] - lump.x[i], lump.y[j] - lump.y[i], lump.z[j] - lump.z[i]) > L.LINK) continue;
            cx += lump.x[j]; cy += lump.y[j]; cz += lump.z[j]; near++;
          }
          return near === 0 ? 9 : Math.hypot(cx / near - lump.x[i], cy / near - lump.y[i], cz / near - lump.z[i]) / L.D;
        };
        const gap = (lump) => {
          let least = 9;
          for (let i = 0; i < lump.n; i++) for (let j = 0; j < lump.n; j++) if (lump.piece[i] === 0 && lump.piece[j] === 1) least = Math.min(least, Math.hypot(lump.x[i] - lump.x[j], lump.y[i] - lump.y[j], lump.z[i] - lump.z[j]));
          return least / L.D;
        };
        // Moves the second piece along x towards the first until they are about `rests` apart at their nearest. Returns how far apart they then are
        export const bring = (lump, rests) => {
          const side = (k) => { let sum = 0; for (let i = 0; i < lump.n; i++) if (lump.piece[i] === k) sum += lump.x[i]; return sum; };
          const way = side(0) > side(1) ? 1 : -1;
          // The nearest grains don't lie exactly along x, so it takes a few goes
          for (let go = 0; go < 4; go++) {
            const by = (gap(lump) - rests) * L.D * way;
            for (let i = 0; i < lump.n; i++) if (lump.piece[i] === 1) lump.x[i] += by;
          }
          return gap(lump);
        };
        export const moved = (lump) => lump.moved;
        export const crumbs = (lump) => lump.piece.filter((p) => p === 2).length;
        export const roundTrip = (tools) => JSON.stringify(L.unpackTools(L.packTools(JSON.parse(tools)), 0));
        export const unpacked = (numbers) => L.unpackTools(numbers, 0).length;
        export const pair = (before, found) => G.pairUp(JSON.parse(before), JSON.parse(found));
        """;

    private readonly Engine _engine = new();
    private readonly JsValue _harness;

    public Hands()
    {
        foreach (var name in new[] { "lump", "gestures", "puppet" })
        {
            using var reader = new StreamReader(typeof(Hands).Assembly.GetManifestResourceStream($"{name}.js")!);
            _engine.Modules.Add(name, reader.ReadToEnd());
        }

        _engine.Modules.Add("harness", Harness);
        _harness = _engine.Modules.Import("harness");
        Glass = Call("fresh");
        Spacing = _harness.Get("D").AsNumber();
    }

    /// <summary>The lump these hands shape.</summary>
    public JsValue Glass { get; }

    public double Spacing { get; }

    public JsValue Call(string name, params JsValue[] with) => _engine.Invoke(_harness.Get(name), with);

    /// <returns>How often each kind of tool was used: grab 1, move 2, end 3, push 4, cut 5, turn 6.</returns>
    public int[] Film(string name) => Numbers(Call("film", Glass, name, Wide, High)).Select(n => (int)n).ToArray();

    public void Do(object tool) => Call("apply", Glass, JsonSerializer.Serialize(new[] { tool }));

    public void Settle(int iterations) => Call("settle", Glass, iterations);

    public (double Low, double High) Across => (Span[0], Span[1]);

    public double[] Span => Numbers(Call("span", Glass));

    public (double X, double Y, double Z) At(int grain)
    {
        var at = Numbers(Call("at", Glass, grain));
        return (at[0], at[1], at[2]);
    }

    public int Pieces => (int)Numbers(Call("pieces", Glass))[0];

    public int Crumbs => (int)Call("crumbs", Glass).AsNumber();

    /// <summary>How close grains lie, in rests: the closest two, and for each grain its nearest one, on average and at most.</summary>
    public (double Closest, double Mean, double Most) Closeness => Numbers(Call("spacing", Glass)) is var s ? (s[0], s[1], s[2]) : default;

    /// <summary>The grain nearest the viewer under a place on the picture, and how near it is.</summary>
    public (int Grain, double Z) Front(double x, double y)
    {
        var front = Numbers(Call("front", Glass, x, y));
        return ((int)front[0], front[1]);
    }

    public int[] GrabSet(double x, double y, double z, double r) => Numbers(Call("grabSet", Glass, x, y, z, r)).Select(n => (int)n).ToArray();

    public static double[] Numbers(JsValue array)
    {
        var values = array.AsArray();
        return [.. Enumerable.Range(0, (int)values.Length).Select(i => values.Get((uint)i).AsNumber())];
    }
}
