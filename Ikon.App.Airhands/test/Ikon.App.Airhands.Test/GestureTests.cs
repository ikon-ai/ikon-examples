/// <summary>Plays made-up hands to gestures.js, 30 pictures a second, with the shaking that a camera gives.</summary>
public class GestureTests(Hands hands) : IClassFixture<Hands>
{
    private sealed record Seen(bool seen, double x, double y, bool pinch, bool grip, bool chop, bool open, double depth);

    // One engine for all the tests here: each test makes its own reader of hands in it, and none touches the lump
    private readonly Hands _hands = hands;

    private Seen Hold(object? hand, double seconds, ref JsValue? reader)
    {
        var result = _hands.Call("hold", hand == null ? JsValue.Null : new Jint.Native.Json.JsonParser(new Engine()).Parse(JsonSerializer.Serialize(hand)), seconds, Hands.Wide, Hands.High, reader ?? JsValue.Undefined).AsArray();
        reader = result.Get(0);
        return JsonSerializer.Deserialize<Seen>(result.Get(1).AsString())!;
    }

    private Seen Hold(object hand)
    {
        JsValue? reader = null;
        return Hold(hand, 0.5, ref reader);
    }

    [Fact]
    public void An_open_hand_is_open_and_nothing_else()
    {
        var seen = Hold(new { x = 0.5, y = 0.2 });

        Assert.True(seen is { seen: true, open: true, pinch: false, grip: false, chop: false });
    }

    [Fact]
    public void Thumb_and_forefinger_together_pinch_where_they_meet()
    {
        var seen = Hold(new { x = 0.5, y = 0.2, pinch = 1 });

        Assert.True(seen is { pinch: true, open: false, grip: false });
        Assert.Equal(0.5, seen.x, 2);
        Assert.Equal(0.2, seen.y, 2);
    }

    [Fact]
    public void A_hand_that_is_closing_to_pinch_neither_pinches_nor_pushes()
    {
        var seen = Hold(new { x = 0.5, y = 0.2, pinch = 0.55 });

        Assert.True(seen is { seen: true, pinch: false, open: false, grip: false });
    }

    [Fact]
    public void A_pinch_holds_until_the_fingers_are_clearly_apart()
    {
        JsValue? reader = null;
        Hold(new { x = 0, y = 0, pinch = 1 }, 0.3, ref reader);

        // 0.66 is between closing and letting go: too open to start a pinch, not open enough to end one
        var loosened = Hold(new { x = 0, y = 0, pinch = 0.66 }, 0.3, ref reader);
        var opened = Hold(new { x = 0, y = 0, pinch = 0.3 }, 0.3, ref reader);

        Assert.True(loosened.pinch);
        Assert.False(opened.pinch);
        Assert.False(Hold(new { x = 0, y = 0, pinch = 0.66 }).pinch);
    }

    [Fact]
    public void A_fist_grips_and_a_hand_seen_from_its_edge_chops()
    {
        Assert.True(Hold(new { x = 0, y = 0, curl = 1 }) is { grip: true, pinch: false, open: false, chop: false });
        Assert.True(Hold(new { x = 0, y = 0, edge = 1 }) is { chop: true, grip: false, open: false });
    }

    [Fact]
    public void The_picture_is_a_mirror()
    {
        // puppet.js puts a hand at the room's right on the left of the picture, as a camera facing the person would
        var seen = Hold(new { x = 1.1, y = -0.4 });

        Assert.Equal(1.1, seen.x, 2);
        Assert.Equal(-0.4, seen.y, 2);
    }

    [Fact]
    public void A_hand_that_is_lost_for_a_moment_is_still_there_and_one_that_stays_away_is_gone()
    {
        JsValue? reader = null;
        Hold(new { x = 0, y = 0, pinch = 1 }, 0.3, ref reader);

        var blink = Hold(null, 0.1, ref reader);
        var gone = Hold(null, 0.4, ref reader);

        Assert.True(blink is { seen: true, pinch: true });
        Assert.True(gone is { seen: false, pinch: false });
    }

    [Fact]
    public void A_hand_that_comes_nearer_the_camera_reaches_deeper()
    {
        JsValue? reader = null;
        var rest = Hold(new { x = 0, y = 0, size = 0.2 }, 0.5, ref reader);

        var near = Hold(new { x = 0, y = 0, size = 0.26 }, 0.3, ref reader);

        Assert.InRange(rest.depth, -0.03, 0.03);
        Assert.InRange(near.depth, 0.2, 0.3);
    }

    [Theory]
    [InlineData("[[0.5,0],[-0.5,0]]", "[[-0.45,0.1],[0.52,0]]", 1, 0)]
    [InlineData("[[0.5,0],null]", "[[0.48,0.05]]", 0, -1)]
    [InlineData("[[0.5,0],null]", "[[-0.6,0.05]]", -1, 0)]
    [InlineData("[null,null]", "[]", -1, -1)]
    public void Each_hand_keeps_its_number_while_it_moves(string before, string found, int first, int second)
    {
        var which = Hands.Numbers(_hands.Call("pair", before, found));

        Assert.Equal([first, second], which);
    }
}
