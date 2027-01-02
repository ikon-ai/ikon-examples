public class HandsTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_slider_keeps_its_scale_and_place_while_it_is_held()
    {
        var kiosk = Given.Kiosk();
        var (held, isSame) = Held.Move(null, Dial.Staff, 1, Start, kiosk, [Dial.Price, Dial.Staff]);
        Assert.False(isSame);
        var grown = kiosk.With(Dial.Staff, Assumption.Said(5));
        (var next, isSame) = Held.Move(held, Dial.Staff, 1, Start.AddSeconds(1), grown, [Dial.Rent]);
        Assert.True(isSame);
        Assert.Equal((held.Reach, held.Heavy), (next.Reach, next.Heavy));

        // A rest makes a new step for the undo button, but the finger is still on the slider
        (next, isSame) = Held.Move(next, Dial.Staff, 1, Start.AddSeconds(9), grown, [Dial.Rent]);
        Assert.False(isSame);
        Assert.Equal(held.Reach, next.Reach);
        (next, _) = Held.Move(next, Dial.Staff, 2, Start.AddSeconds(9), grown, [Dial.Rent]);
        Assert.Equal((2, Ideas.Reach(Dial.Staff, grown)), (next.Person, next.Reach));
    }

    [Fact]
    public void Who_has_left_gets_no_hand_and_frees_the_colour()
    {
        var hands = new Hands();
        Assert.Equal((0, 1), (hands.ColourOf(7), hands.ColourOf(8)));
        hands.Leave(7);
        Assert.False(hands.IsHere(7));

        // Its last message can arrive after it left
        hands.ColourOf(7);
        Assert.Equal((0, 1), (hands.ColourOf(9), hands.ColourOf(8)));
        hands.Come(7);
        Assert.True(hands.IsHere(7));
        Assert.Equal(2, hands.ColourOf(7));
    }
}
