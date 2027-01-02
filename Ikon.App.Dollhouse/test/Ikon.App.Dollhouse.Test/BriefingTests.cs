/// <summary>A decorator writes a room as lines of text, so what it wrote has to be read as it meant it.</summary>
public class BriefingTests
{
    [Fact]
    public void A_room_is_read_with_its_directions_and_colours()
    {
        var pieces = Briefing.Read("loungeSofa 240,43 front #4F6B5C\n- chair: 60.5, 200 right\ntable 300,250 45", [], out var unread);

        Assert.Empty(unread);
        Assert.Equal([("loungeSofa", 240d, 43d, 0d, "#4F6B5C"), ("chair", 60.5, 200, 270, null), ("table", 300, 250, 45, null)], pieces.Select(p => (p.Kind, p.X, p.Y, p.Turn, p.Color)));
    }

    [Fact]
    public void What_does_not_exist_is_told_back_and_the_rest_is_kept()
    {
        var pieces = Briefing.Read("grandPiano 100,100 front\nbooks 20,20", [], out var unread);

        Assert.Equal("books", Assert.Single(pieces).Kind);
        Assert.StartsWith("grandPiano", Assert.Single(unread), StringComparison.Ordinal);
    }

    [Fact]
    public void A_piece_that_stays_is_the_same_piece()
    {
        Piece[] before = [new("left", "chair", 50, 50, 0), new("right", "chair", 400, 50, 0)];

        var pieces = Briefing.Read("chair 390,60 front\nchair 60,60 front\nchair 200,200 front", before, out _);

        Assert.Equal(["right", "left"], pieces.Take(2).Select(p => p.Id));
        Assert.DoesNotContain(pieces[2].Id, before.Select(p => p.Id));
    }

    [Fact]
    public void What_a_decorator_is_told_reads_back_as_the_same_room()
    {
        var room = new Room("Room", "#ffffff", "#ffffff", [new("a", "desk", 100, 35, 0, "#8FA58A"), new("b", "chairDesk", 100, 90, 180), new("c", "laptop", 100, 35, 0)]);

        var read = Briefing.Read(Briefing.Describe(new Layout(room, 0)).Split("\n\n")[0], room.Pieces, out _);

        Assert.Equal(room.Pieces, read);
    }
}
