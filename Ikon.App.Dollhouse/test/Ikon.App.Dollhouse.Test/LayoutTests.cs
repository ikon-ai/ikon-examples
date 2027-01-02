/// <summary>The rules that decide whether a room works. Decorators and people both rely on what they say.</summary>
public class LayoutTests
{
    // Room 0 has its door in the right wall
    private const int DoorRight = 0;

    private static Layout In(int room, params Piece[] pieces) => new(new Room("Room", "#ffffff", "#ffffff", pieces), room);

    private static Piece At(string kind, double x, double y, double turn = 0, string? id = null) => new(id ?? kind, kind, x, y, turn);

    [Fact]
    public void A_sensible_room_has_nothing_wrong()
    {
        var room = In(DoorRight, At("bedDouble", 240, 106), At("rugRectangle", 240, 200), At("cabinetBedDrawerTable", 130, 20), At("lampSquareTable", 130, 20), At("bookcaseOpen", 18, 200, 270));

        Assert.Empty(room.Problems);
    }

    [Fact]
    public void Two_pieces_cannot_share_a_place_but_a_chair_goes_under_a_table()
    {
        Assert.Single(In(DoorRight, At("loungeSofa", 200, 100), At("tableCoffee", 210, 110)).Problems, p => p.Pieces.SequenceEqual(["loungeSofa", "tableCoffee"]));
        Assert.Empty(In(DoorRight, At("table", 200, 200), At("chair", 200, 255, 180)).Problems);
    }

    [Fact]
    public void A_turned_piece_takes_the_room_it_really_needs()
    {
        // Across, the sofa clears the armchair. Turned to face left, it is 200 cm deep and does not
        Assert.Empty(In(DoorRight, At("loungeSofa", 200, 50), At("loungeChair", 200, 160)).Problems);
        Assert.NotEmpty(In(DoorRight, At("loungeSofa", 200, 100, 90), At("loungeChair", 200, 210)).Problems);
    }

    [Theory]
    [InlineData(0, 450, true)]
    [InlineData(1, 450, false)]
    [InlineData(1, 30, true)]
    public void The_door_is_kept_free_on_the_side_it_is(int room, double x, bool blocked)
    {
        Assert.Equal(blocked, In(room, At("speaker", x, 300)).Problems.Count > 0);
    }

    [Fact]
    public void Only_tall_pieces_cover_the_window()
    {
        Assert.Empty(In(DoorRight, At("kitchenCabinet", 240, 31)).Problems);
        Assert.NotEmpty(In(DoorRight, At("bookcaseOpen", 240, 17)).Problems);
    }

    [Fact]
    public void A_piece_that_is_walled_in_cannot_be_reached()
    {
        // Three sofas across the whole room leave no way from the door to the chair behind them
        var walled = In(DoorRight, At("loungeChair", 60, 45), At("loungeSofa", 100, 170, 0, "a"), At("loungeSofa", 300, 170, 0, "b"), At("speaker", 420, 170, 0, "c"), At("speaker", 455, 170, 0, "d"));

        Assert.Equal(["loungeChair"], Assert.Single(walled.Problems).Pieces);
    }

    [Fact]
    public void Small_things_stand_on_what_is_under_them_and_go_with_it()
    {
        var room = In(DoorRight, At("table", 200, 200), At("laptop", 250, 200));
        Assert.Equal(74, room.Pieces.Single(p => p.Piece.Kind == "laptop").Bottom);

        // Turned to face left, the table's right end points to the front, and the laptop is there
        var laptop = In(DoorRight, [.. room.Moved("table", 240, 200, 90)]).Pieces.Single(p => p.Piece.Kind == "laptop");
        Assert.Equal((240, 250), (Math.Round(laptop.Piece.X), Math.Round(laptop.Piece.Y)));
        Assert.Equal("table", laptop.On);
    }

    [Fact]
    public void Things_that_hang_go_flat_to_the_nearest_wall()
    {
        var lamp = In(DoorRight, At("lampWall", 460, 120)).Pieces[0].Piece;

        Assert.Equal((468, 120, 90), (lamp.X, lamp.Y, lamp.Turn));
    }

    [Fact]
    public void Tidying_moves_apart_what_overlaps_and_puts_small_things_on_something()
    {
        var messy = In(DoorRight, At("loungeSofa", 200, 60), At("loungeChair", 260, 90), At("table", 400, 300), At("books", 120, 330), At("bookcaseOpen", 200, 20));
        Assert.NotEmpty(messy.Problems);

        var tidy = In(DoorRight, [.. messy.Tidied()]);
        Assert.Empty(tidy.Problems);
        Assert.Equal(messy.Pieces.Count, tidy.Pieces.Count);
    }

    [Fact]
    public void A_new_piece_is_put_where_there_is_room()
    {
        var room = In(DoorRight, At("table", 240, 200));
        var added = room.Fit(At("loungeChair", 0, 0));

        Assert.Empty(In(DoorRight, [.. room.Pieces.Select(p => p.Piece), added]).Problems);
    }
}
