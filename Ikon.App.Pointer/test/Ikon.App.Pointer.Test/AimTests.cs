public sealed class AimTests
{
    private static readonly Box Icon = new(0.50, 0.50, 0.52, 0.53);

    [Fact]
    public void WithoutASecondLookThatFindsItThePointerStaysAway()
    {
        Assert.Null(Aim.Agree(Icon, null));
    }

    [Fact]
    public void TheNeighbouringIconIsNotTheSamePlace()
    {
        // Icons in a row stand about this close
        Assert.Null(Aim.Agree(Icon, new Box(0.535, 0.50, 0.555, 0.53)));
    }

    [Fact]
    public void TheRowBelowIsNotTheSamePlace()
    {
        Assert.Null(Aim.Agree(Icon, new Box(0.50, 0.55, 0.52, 0.58)));
    }

    [Fact]
    public void ASmallSlipIsCorrectedByTheEnlargedLook()
    {
        var exact = new Box(0.512, 0.508, 0.532, 0.538);
        Assert.Equal(exact, Aim.Agree(Icon, exact));
    }

    [Fact]
    public void AWholeRowAndItsNameAreTheSamePlace()
    {
        var row = new Box(0.10, 0.40, 0.90, 0.44);
        Assert.Equal(row, Aim.Agree(new Box(0.11, 0.41, 0.20, 0.43), row));
    }

    [Theory]
    [InlineData(0.98, 0.01, 1.00, 0.03)]
    [InlineData(0.00, 0.97, 0.02, 1.00)]
    [InlineData(0.00, 0.20, 1.00, 0.95)]
    public void ThePieceHoldsThePlaceAndStaysOnTheScreen(double left, double top, double right, double bottom)
    {
        var place = new Box(left, top, right, bottom);
        var piece = Aim.PieceAround(place);
        Assert.True(piece.IsReal);
        Assert.True(piece.Has((left, top)) && piece.Has((right, bottom)));
    }

    [Fact]
    public void APlaceOnThePieceComesBackToWhereItIsOnTheScreen()
    {
        var piece = Aim.PieceAround(Icon);
        var onPiece = new Box((Icon.Left - piece.Left) / piece.Width, (Icon.Top - piece.Top) / piece.Height, (Icon.Right - piece.Left) / piece.Width, (Icon.Bottom - piece.Top) / piece.Height);
        var back = onPiece.Outside(piece);
        Assert.Equal(Icon.Left, back.Left, 9);
        Assert.Equal(Icon.Bottom, back.Bottom, 9);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(0.5, 0.5, 0.4, 0.6)]
    [InlineData(0.9, 0.5, 1.1, 0.6)]
    [InlineData(double.NaN, 0.5, 0.6, 0.6)]
    public void AMadeUpPlaceIsNoPlace(double left, double top, double right, double bottom)
    {
        Assert.False(new Box(left, top, right, bottom).IsReal);
    }
}
