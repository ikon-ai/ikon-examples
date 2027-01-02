/// <summary>A picture of a screen, held in memory for one question and never written anywhere.</summary>
public sealed class Picture
{
    // A piece is enlarged to this width, but at most three times, so that small icons are large enough to tell apart
    private const int EnlargedWidth = 1100;
    private const int MostEnlarged = 3;

    private readonly byte[] _rgba;
    private readonly int _width;
    private readonly int _height;

    public byte[] Jpeg { get; }

    public (int Width, int Height) Size => (_width, _height);

    public Picture(byte[] jpeg)
    {
        Jpeg = jpeg;
        (_rgba, _width, _height) = ImageUtils.DecodeToRgba(jpeg);
    }

    /// <summary>Cuts a piece out and enlarges it.</summary>
    public (byte[] Jpeg, (int Width, int Height) Size) Enlarge(Box piece)
    {
        var left = (int)(piece.Left * _width);
        var top = (int)(piece.Top * _height);
        var width = Math.Clamp((int)(piece.Width * _width), 1, _width - left);
        var height = Math.Clamp((int)(piece.Height * _height), 1, _height - top);
        var times = Math.Clamp(EnlargedWidth / (double)width, 1, MostEnlarged);
        var (toWidth, toHeight) = ((int)(width * times), (int)(height * times));
        var to = new byte[toWidth * toHeight * 4];

        for (var y = 0; y < toHeight; y++)
        {
            var (y0, y1, downShare) = Between(y, times, height);

            for (var x = 0; x < toWidth; x++)
            {
                var (x0, x1, rightShare) = Between(x, times, width);
                var (a, b, c, d) = (At(x0, y0), At(x1, y0), At(x0, y1), At(x1, y1));
                var into = ((y * toWidth) + x) * 4;

                for (var i = 0; i < 4; i++)
                {
                    var up = (_rgba[a + i] * (1 - rightShare)) + (_rgba[b + i] * rightShare);
                    var down = (_rgba[c + i] * (1 - rightShare)) + (_rgba[d + i] * rightShare);
                    to[into + i] = (byte)((up * (1 - downShare)) + (down * downShare) + 0.5f);
                }
            }
        }

        var (bytes, finalWidth, finalHeight) = ImageUtils.EncodeJpeg(ImageUtils.EncodePng(to, toWidth, toHeight), quality: 88);
        return (bytes, (finalWidth, finalHeight));

        int At(int x, int y) => (((top + y) * _width) + left + x) * 4;
    }

    private static (int From, int To, float Share) Between(int at, double times, int length)
    {
        var place = Math.Max(0, ((at + 0.5) / times) - 0.5);
        var from = Math.Min((int)place, length - 1);
        return (from, Math.Min(from + 1, length - 1), (float)(place - from));
    }
}
