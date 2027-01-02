/// <summary>Straight RGBA pixels, rows from top to bottom.</summary>
public sealed record Pixels(byte[] Rgba, int Width, int Height)
{
    public byte AlphaAt(int x, int y) => Rgba[(y * Width + x) * 4 + 3];

    /// <summary>The same picture with its longer side at most <paramref name="longest"/>. Each new pixel is the mean of those it covers.</summary>
    public Pixels Shrink(int longest)
    {
        var scale = Math.Max(Width, Height) / (double)longest;

        if (scale <= 1)
        {
            return this;
        }

        var (width, height) = (Math.Max(1, (int)Math.Round(Width / scale)), Math.Max(1, (int)Math.Round(Height / scale)));
        var to = new byte[width * height * 4];
        Span<long> sum = stackalloc long[4];

        for (var y = 0; y < height; y++)
        {
            var (y0, y1) = (y * Height / height, Math.Max(y * Height / height + 1, (y + 1) * Height / height));

            for (var x = 0; x < width; x++)
            {
                var (x0, x1) = (x * Width / width, Math.Max(x * Width / width + 1, (x + 1) * Width / width));
                sum.Clear();

                for (var fromY = y0; fromY < y1; fromY++)
                {
                    for (var fromX = x0; fromX < x1; fromX++)
                    {
                        var at = (fromY * Width + fromX) * 4;

                        for (var c = 0; c < 4; c++)
                        {
                            sum[c] += Rgba[at + c];
                        }
                    }
                }

                var count = (y1 - y0) * (x1 - x0);

                for (var c = 0; c < 4; c++)
                {
                    to[(y * width + x) * 4 + c] = (byte)(sum[c] / count);
                }
            }
        }

        return new Pixels(to, width, height);
    }

    /// <summary>The picture on white, without see-through pixels, as a model or a JPEG needs it.</summary>
    public Pixels OnWhite()
    {
        var to = new byte[Rgba.Length];

        for (var i = 0; i < Rgba.Length; i += 4)
        {
            var alpha = Rgba[i + 3] / 255.0;

            for (var c = 0; c < 3; c++)
            {
                to[i + c] = (byte)Math.Round(Rgba[i + c] * alpha + 255 * (1 - alpha));
            }

            to[i + 3] = 255;
        }

        return new Pixels(to, Width, Height);
    }
}

/// <summary>A rectangle in fractions of a picture.</summary>
public sealed record Area(double Left, double Top, double Right, double Bottom)
{
    [JsonIgnore]
    public double Width => Math.Max(0, Right - Left);

    [JsonIgnore]
    public double Height => Math.Max(0, Bottom - Top);

    [JsonIgnore]
    public double Size => Width * Height;

    [JsonIgnore]
    public Spot Middle => new((Left + Right) / 2, (Top + Bottom) / 2);

    public bool Holds(Spot spot) => spot.X >= Left && spot.X <= Right && spot.Y >= Top && spot.Y <= Bottom;

    /// <summary>The part of this area that is inside the picture.</summary>
    public Area InPicture() => new(Math.Clamp(Left, 0, 1), Math.Clamp(Top, 0, 1), Math.Clamp(Right, 0, 1), Math.Clamp(Bottom, 0, 1));
}

/// <summary>A point in fractions of a picture.</summary>
public sealed record Spot(double X, double Y);
