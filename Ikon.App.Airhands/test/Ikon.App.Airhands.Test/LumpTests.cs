/// <summary>The rules of the glass, run in the engine the server judges with.</summary>
public class LumpTests
{
    private const int Grab = 1;
    private const int Move = 2;
    private const int End = 3;
    private const int Cut = 5;

    [Fact]
    public void A_new_lump_is_round_and_at_rest()
    {
        var hands = new Hands();
        var before = hands.Span;

        hands.Settle(8);

        // The places of its grains are written down in lump.js. Were they not a rest, the lump would creep on every new page
        Assert.True(hands.Call("moved", hands.Glass).AsNumber() < 5e-4);
        Assert.All(before.Zip(hands.Span), pair => Assert.Equal(pair.First, pair.Second, 2));
        Assert.InRange(hands.Closeness.Closest, 0.85, 1.03);
        Assert.InRange(hands.Closeness.Mean, 0.9, 1.05);
        Assert.Equal(1, hands.Pieces);
        Assert.InRange(before[1] - before[0], 0.85, 1.0);
        Assert.InRange((before[3] - before[2]) / (before[1] - before[0]), 0.9, 1.1);
    }

    [Fact]
    public void Glass_in_the_fingers_is_where_the_fingers_are_in_the_same_tick()
    {
        var hands = new Hands();
        var (grain, z) = hands.Front(0.3, 0.1);
        var before = hands.At(grain);

        hands.Do(new { k = Grab, id = 0, x = before.X, y = before.Y, z, r = 0.24, set = hands.GrabSet(before.X, before.Y, z, 0.24) });
        hands.Do(new { k = Move, id = 0, x = before.X + 0.1, y = before.Y + 0.05, z, roll = 0 });

        // No settling in between: the move alone has carried it
        var after = hands.At(grain);
        Assert.Equal(before.X + 0.1, after.X, 6);
        Assert.Equal(before.Y + 0.05, after.Y, 6);
    }

    [Fact]
    public void A_pinch_draws_a_lobe_out_and_no_glass_is_made_or_lost()
    {
        var hands = new Hands();
        var before = hands.Across;

        hands.Film("pull");

        Assert.True(hands.Across.High > before.High + 0.2, $"The lump reaches {hands.Across.High:0.00}, from {before.High:0.00}");
        Assert.InRange(hands.Across.Low, before.Low - 0.1, before.Low + 0.1);
        AssertSameGlass(hands);
    }

    [Fact]
    public void Two_hands_that_turn_twist_the_lump_and_no_glass_is_made_or_lost()
    {
        var hands = new Hands();
        var (above, _) = hands.Front(0.44, 0.25);
        var (below, _) = hands.Front(0.44, -0.25);
        var (wasAbove, wasBelow) = (hands.At(above), hands.At(below));

        hands.Film("twist");

        // The right hand turns counter-clockwise, so the glass above it goes left and the glass below it goes right
        Assert.True(hands.At(above).X < wasAbove.X - 0.08, $"The grain above the hand went from {wasAbove.X:0.00} to {hands.At(above).X:0.00}");
        Assert.True(hands.At(below).X > wasBelow.X + 0.08, $"The grain below the hand went from {wasBelow.X:0.00} to {hands.At(below).X:0.00}");
        AssertSameGlass(hands);
    }

    /// <summary>The grains are always as many, so glass is made or lost only when they overlap or drift apart. They must do neither.</summary>
    private static void AssertSameGlass(Hands hands)
    {
        var (closest, mean, most) = hands.Closeness;
        Assert.True(closest > 0.8, $"Two grains are {closest:0.00} of their rest apart");
        Assert.InRange(mean, 0.9, 1.12);
        Assert.True(most < 1.45, $"A grain is {most:0.00} rests from the next one");
        Assert.Equal(0, hands.Crumbs);
    }

    [Fact]
    public void A_bit_that_is_torn_off_flies_back()
    {
        var hands = new Hands();
        var (grain, z) = hands.Front(0.4, 0);
        var at = hands.At(grain);
        hands.Do(new { k = Grab, id = 0, x = at.X, y = at.Y, z, r = 0.1, set = new[] { grain } });

        for (var step = 1; step <= 4; step++)
        {
            hands.Do(new { k = Move, id = 0, x = at.X + 0.3 * step, y = at.Y, z, roll = 0 });
            hands.Settle(2);
        }

        Assert.True(hands.At(grain).X > 1.2);

        hands.Do(new { k = End, id = 0 });
        hands.Settle(90);

        Assert.Equal(1, hands.Pieces);
        Assert.Equal(0, hands.Crumbs);
        Assert.True(hands.Across.High < 0.8, $"The lump still reaches {hands.Across.High:0.00}");
    }

    [Fact]
    public void A_cut_makes_two_pieces_and_two_pieces_are_not_cut_again()
    {
        var hands = new Hands();

        hands.Do(new { k = Cut, id = 0, x = 0, y = 0, z = 0, nx = 1, ny = 0, nz = 0 });
        hands.Settle(60);
        var halves = hands.Span;
        hands.Do(new { k = Cut, id = 0, x = 0, y = 0, z = 0, nx = 0, ny = 1, nz = 0 });

        Assert.Equal(2, hands.Pieces);
        Assert.True(halves[1] - halves[0] > 1.15, $"The halves lie {halves[1] - halves[0]:0.00} across");
        Assert.Equal(halves, hands.Span);
    }

    [Fact]
    public void A_cut_that_would_leave_a_crumb_is_not_made()
    {
        var hands = new Hands();
        var before = hands.Span;

        hands.Do(new { k = Cut, id = 0, x = 0.38, y = 0, z = 0, nx = 1, ny = 0, nz = 0 });
        hands.Settle(30);

        Assert.Equal(1, hands.Pieces);
        Assert.Equal(before[1], hands.Span[1], 2);
    }

    [Fact]
    public void A_chop_cuts_the_lump_and_two_pieces_that_are_brought_together_are_one_again()
    {
        var hands = new Hands();

        // A hand on edge chops through the lump once, and then a whole hand carries one half back to the other
        var chopped = hands.Film("cut");
        var halves = hands.Pieces;
        var carried = hands.Film("join");

        Assert.Equal(1, chopped[Cut]);
        Assert.Equal(2, halves);
        Assert.Equal(1, carried[Grab]);
        Assert.Equal(1, hands.Pieces);
    }

    [Fact]
    public void Two_pieces_that_nearly_touch_run_together()
    {
        var hands = new Hands();
        hands.Do(new { k = Cut, id = 0, x = 0, y = 0, z = 0, nx = 1, ny = 0, nz = 0 });
        hands.Settle(8);

        // Close enough for their skins to meet, and still too far to count as one piece
        var near = hands.Call("bring", hands.Glass, 1.7).AsNumber();
        hands.Settle(60);

        Assert.InRange(near, 1.55, 1.85);
        Assert.Equal(1, hands.Pieces);
    }

    [Fact]
    public void A_sharp_tip_sinks_into_a_round_one()
    {
        var hands = new Hands();
        var (grain, z) = hands.Front(0, 0.42);
        var at = hands.At(grain);
        hands.Do(new { k = Grab, id = 0, x = at.X, y = at.Y, z, r = 0.1, set = new[] { grain } });
        hands.Do(new { k = Move, id = 0, x = at.X, y = at.Y + 0.3, z, roll = 0 });
        hands.Do(new { k = End, id = 0 });

        hands.Settle(60);

        // A grain that sits on top of the others, a whole rest away from them, is a point. It sinks until it lies among them
        var sticksOut = hands.Call("sticksOut", hands.Glass, grain).AsNumber();
        Assert.True(sticksOut < 0.86, $"The tip stands {sticksOut:0.00} of a rest off the glass around it");
        Assert.Equal(1, hands.Pieces);
    }

    [Fact]
    public void Nobody_holds_glass_that_is_out_of_their_reach()
    {
        var hands = new Hands();
        var (far, _) = hands.Front(-0.4, 0);
        var before = hands.At(far);

        hands.Do(new { k = Grab, id = 0, x = 0.45, y = 0, z = 0, r = 0.2, set = new[] { far } });
        hands.Do(new { k = Move, id = 0, x = 0.9, y = 0, z = 0, roll = 0 });

        Assert.Equal(before, hands.At(far));
    }

    [Fact]
    public void A_palm_dents_the_glass_and_does_not_only_shove_it_along()
    {
        var hands = new Hands();
        var before = hands.Across;

        var used = hands.Film("dent");

        Assert.True(used[4] > 50);
        Assert.True(hands.Across.Low > before.Low + 0.04, $"The left side is at {hands.Across.Low:0.00}, from {before.Low:0.00}");
        Assert.InRange(hands.Across.High, before.High - 0.05, before.High + 0.06);
    }

    [Fact]
    public void Two_hands_draw_the_lump_out_and_it_gets_thinner()
    {
        var hands = new Hands();
        var before = hands.Span;

        hands.Film("stretch");

        var after = hands.Span;
        Assert.True(after[1] - after[0] > (before[1] - before[0]) * 1.6, $"It is {after[1] - after[0]:0.00} long, from {before[1] - before[0]:0.00}");
        Assert.True(after[3] - after[2] < (before[3] - before[2]) * 0.9, $"It is {after[3] - after[2]:0.00} high, from {before[3] - before[2]:0.00}");
        Assert.Equal(1, hands.Pieces);
        AssertSameGlass(hands);
    }

    [Fact]
    public void A_hand_that_closes_on_air_turns_the_lump()
    {
        var hands = new Hands();
        var (grain, _) = hands.Front(0.3, 0);
        var before = hands.At(grain);

        hands.Do(new { k = 6, id = 0, a = 0.4 });

        var after = hands.At(grain);
        Assert.Equal(before.Y, after.Y, 6);
        Assert.Equal(before.X * Math.Cos(0.4) + before.Z * Math.Sin(0.4), after.X, 6);
    }

    [Fact]
    public void Tools_are_the_same_after_the_network_and_nonsense_ends_the_list()
    {
        var hands = new Hands();
        const string Tools = """[{"k":1,"id":1,"x":0.25,"y":-0.5,"z":0.125,"r":0.24,"set":[3,9,27]},{"k":2,"id":1,"x":0.5,"y":0,"z":0,"roll":0.1},{"k":3,"id":1},{"k":4,"id":0,"x":0.5,"y":0.25,"z":0,"px":0.25,"py":0,"pz":0,"r":0.3},{"k":5,"id":0,"x":0,"y":0,"z":0,"nx":1,"ny":0,"nz":0},{"k":6,"id":0,"a":0.2}]""";

        Assert.Equal(Tools, hands.Call("roundTrip", Tools).AsString());
        Assert.Equal(0, hands.Call("unpacked", new JsArray(new Engine(), [99, 1, 2, 3])).AsNumber());
    }

    [Fact]
    public void The_servers_lump_is_the_one_it_was_given()
    {
        var first = new Lump();
        first.Apply([Cut, 0, 0, 0, 0, 100, 0, 0], seat: 0);
        first.Settle(40);
        var numbers = first.Pack();

        var second = new Lump(numbers);

        Assert.Equal(2, first.Pieces);
        Assert.Equal(numbers, second.Pack());
    }

    [Fact]
    public void Somebody_who_leaves_lets_go()
    {
        var lump = new Lump();
        var shape = new Shape(lump.Pack());
        var grain = shape.Outermost(1, 0, 0);
        var at = shape.At(grain);
        int Fine(double v) => (int)Math.Round(v * lump.Fine);
        lump.Apply([Grab, 0, Fine(at.X), Fine(at.Y), Fine(at.Z), 20, 1, grain], seat: 3);

        lump.LetGo(seat: 3);
        lump.Apply([Move, 0, Fine(at.X + 0.3), Fine(at.Y), Fine(at.Z), 0], seat: 3);

        Assert.Equal(at.X, new Shape(lump.Pack()).At(grain).X, 3);
    }
}
