public class MoveTests
{
    /// <summary>The browser answers a key with move.js before the server has heard of it, so both have to come to the same place.</summary>
    [Fact]
    public void TheBrowserAndTheServerMoveAlike()
    {
        using var file = typeof(MoveTests).Assembly.GetManifestResourceStream("move.js")!;
        var engine = new Engine();
        engine.Modules.Add("move", new StreamReader(file).ReadToEnd());
        engine.Modules.Add("test", """
            import { move } from 'move';
            const body = { x: 3, y: 0, z: 16, vx: 0, vy: 0, vz: 0, dx: 0, dz: 0, mode: 0, t: 0, cool: 0 };
            export const go = (x, z, buttons, bossX, bossZ, pillars) => { move(body, { x, z, buttons }, { x: bossX, z: bossZ, pillars }); return [body.x, body.y, body.z, body.mode, body.cool]; };
            export const fling = (mode) => { body.mode = mode; body.t = 0; body.vx = 9; body.vy = 12; body.vz = -5; body.dx = 0.6; body.dz = 0.8; };
            """);
        var test = engine.Modules.Import("test");
        var body = new Body { X = 3, Z = 16 };
        var luck = new Random(5);
        var seen = new HashSet<Stance>();
        var hands = new Hands();

        for (var step = 0; step < 4000; step++)
        {
            if (step % 25 == 0)
            {
                hands = new Hands(luck.NextDouble() * 2 - 1, luck.NextDouble() * 2 - 1, (Buttons)(luck.Next(4) == 0 ? 1 : 0));
            }

            if (step % 700 == 699)
            {
                var stance = step % 1400 == 699 ? Stance.Flung : Stance.Leap;
                test.Get("fling").Call((int)stance);
                (body.Stance, body.T, body.Vx, body.Vy, body.Vz, body.Dx, body.Dz) = (stance, 0, 9, 12, -5, 0.6, 0.8);
            }

            var (bossX, pillars) = (step > 2000 ? 4.0 : 0, step > 3000 ? 5 : 7);
            var there = test.Get("go").Call(hands.X, hands.Z, (int)hands.Buttons, bossX, 1.5, pillars).AsArray();
            Mover.Move(body, hands, bossX, 1.5, pillars);
            seen.Add(body.Stance);

            Assert.Equal(body.X, there[0].AsNumber(), 6);
            Assert.Equal(body.Y, there[1].AsNumber(), 6);
            Assert.Equal(body.Z, there[2].AsNumber(), 6);
            Assert.Equal((int)body.Stance, (int)there[3].AsNumber());
        }

        Assert.Equal(5, seen.Count);
    }
}
