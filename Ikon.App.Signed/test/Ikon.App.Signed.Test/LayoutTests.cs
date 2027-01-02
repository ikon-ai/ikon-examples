public class LayoutTests
{
    private static List<(string Id, double Height)> People(int count) => [.. Enumerable.Range(0, count).Select(i => ($"p{i}", 150.0 + i * 97 % 551))];

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(40)]
    [InlineData(CardRules.MostSignatures)]
    public void Everybody_has_room_and_nobody_lies_on_another(int count)
    {
        var people = People(count);
        var heights = people.ToDictionary(p => p.Id, p => p.Height);
        var spots = Layout.Arrange(people);
        Assert.Equal(people.Select(p => p.Id).Order(), spots.Select(s => s.Id).Order());

        foreach (var spot in spots)
        {
            var bottom = spot.Y + heights[spot.Id] * spot.Width / Layout.PieceWidth;
            Assert.InRange(spot.X, 0, Layout.PageWidth - spot.Width);
            Assert.InRange(spot.Y, 0, Layout.PageHeight);
            Assert.True(bottom <= Layout.PageHeight, $"{spot.Id} ends at {bottom}");
            Assert.DoesNotContain(spots, o => o != spot && o.Page == spot.Page && o.X < spot.X + spot.Width && spot.X < o.X + o.Width && o.Y >= spot.Y && o.Y < bottom);
        }
    }

    [Fact]
    public void Both_pages_that_lie_open_are_used()
    {
        var pages = Layout.Arrange([.. People(8).Select(p => (p.Id, 200.0))]).GroupBy(s => s.Page).Select(g => g.Count());
        Assert.Equal([4, 4], pages);
    }

    [Fact]
    public void A_newcomer_moves_nobody_to_another_column()
    {
        var before = Layout.Arrange([.. People(9).Select(p => (p.Id, 200.0))]).ToDictionary(s => s.Id);
        var after = Layout.Arrange([.. People(10).Select(p => (p.Id, 200.0))]).ToDictionary(s => s.Id);
        Assert.All(before.Values, s => Assert.Equal((s.Page, s.X), (after[s.Id].Page, after[s.Id].X)));
    }

    [Fact]
    public void The_pages_follow_the_song()
    {
        SungLine Line(string from) => new([], [from]);
        var card = new Card("c", "u")
        {
            Signatures = [new Signature("a", "", "A", 1), new Signature("b", "", "B", 2), new Signature("c", "", "C", 3), new Signature("d", "", "D", 4)],
            Song = new Song([Line("c"), Line("a"), Line("c")], 1, "", "", new Dictionary<string, int>()),
        };
        Assert.Equal(["c", "a", "b", "d"], Layout.Order(card).Select(s => s.Id));
    }
}
