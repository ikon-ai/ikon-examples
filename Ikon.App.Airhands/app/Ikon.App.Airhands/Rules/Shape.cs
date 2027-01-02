/// <summary>A lump at one moment: where its grains are. This is what is sent, kept on the shelf and shown to the AI.</summary>
/// <param name="Numbers">For each grain x, y, z in 8192ths of a unit, heat (0 to 255) and piece, as Lump.Pack gives them.</param>
public sealed record Shape(int[] Numbers)
{
    /// <summary>A grain in bytes: three 16-bit numbers, heat and piece.</summary>
    public const int BytesPerGrain = 8;

    private const double Fine = 8192;

    public int Grains => Numbers.Length / Lump.NumbersPerGrain;

    public int Pieces => Numbers.Length == 0 ? 0 : Enumerable.Range(0, Grains).Select(Piece).Where(p => p < 2).Distinct().Count();

    public (double X, double Y, double Z) At(int grain) => (Numbers[grain * 5] / Fine, Numbers[grain * 5 + 1] / Fine, Numbers[grain * 5 + 2] / Fine);

    public int Piece(int grain) => Numbers[grain * 5 + 4];

    public byte[] ToBytes(bool withHeat = true)
    {
        var bytes = new byte[Grains * BytesPerGrain];

        for (var i = 0; i < Grains; i++)
        {
            var to = bytes.AsSpan(i * BytesPerGrain);
            BinaryPrimitives.WriteInt16LittleEndian(to, (short)Math.Clamp(Numbers[i * 5], short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16LittleEndian(to[2..], (short)Math.Clamp(Numbers[i * 5 + 1], short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16LittleEndian(to[4..], (short)Math.Clamp(Numbers[i * 5 + 2], short.MinValue, short.MaxValue));
            to[6] = withHeat ? (byte)Math.Clamp(Numbers[i * 5 + 3], 0, 255) : (byte)0;
            to[7] = (byte)Math.Clamp(Numbers[i * 5 + 4], 0, 2);
        }

        return bytes;
    }

    /// <returns>Null when the bytes are not a lump of this many grains.</returns>
    public static Shape? FromBytes(ReadOnlySpan<byte> bytes, int grains)
    {
        if (bytes.Length != grains * BytesPerGrain)
        {
            return null;
        }

        var numbers = new int[grains * Lump.NumbersPerGrain];

        for (var i = 0; i < grains; i++)
        {
            var from = bytes[(i * BytesPerGrain)..];
            numbers[i * 5] = BinaryPrimitives.ReadInt16LittleEndian(from);
            numbers[i * 5 + 1] = BinaryPrimitives.ReadInt16LittleEndian(from[2..]);
            numbers[i * 5 + 2] = BinaryPrimitives.ReadInt16LittleEndian(from[4..]);
            numbers[i * 5 + 3] = from[6];
            numbers[i * 5 + 4] = Math.Min((int)from[7], 2);
        }

        return new Shape(numbers);
    }

    /// <summary>The grain that sticks out farthest in a direction: where a handle or a beak can sit. Grains in `taken` are passed over.</summary>
    public int Outermost(double x, double y, double z, IReadOnlyCollection<int>? taken = null)
    {
        var (best, bestFar) = (0, double.MinValue);

        for (var i = 0; i < Grains; i++)
        {
            var at = At(i);
            var far = at.X * x + at.Y * y + at.Z * z;

            if (far > bestFar && taken?.Contains(i) != true)
            {
                (best, bestFar) = (i, far);
            }
        }

        return best;
    }

    /// <summary>A grain beside another one on the same side of the lump: about two rests away, level with it, and no deeper in the glass.</summary>
    public int Beside(int grain, double x, double y, double z, IReadOnlyCollection<int> taken)
    {
        const double Rest = 0.17;
        var from = At(grain);
        var (best, bestCost) = (Outermost(x, y, z, taken), double.MaxValue);

        for (var i = 0; i < Grains; i++)
        {
            if (i == grain || taken.Contains(i))
            {
                continue;
            }

            var at = At(i);
            var (dx, dy, dz) = (at.X - from.X, at.Y - from.Y, at.Z - from.Z);
            var far = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            var sunk = Math.Max(0, -(dx * x + dy * y + dz * z));
            // Level means along the ground for anything that looks sideways, and along the picture for what looks up or down
            var uneven = Math.Abs(y) < 0.9 ? Math.Abs(dy) : Math.Abs(dz);
            // Being level counts most: two eyes one above the other are not a pair
            var cost = Math.Abs(far - 2 * Rest) + sunk + 3 * uneven;

            if (cost < bestCost)
            {
                (best, bestCost) = (i, cost);
            }
        }

        return best;
    }

    /// <summary>The lump from the front as a small picture made of characters, darker where it is thicker. An AI guesses from this what somebody made.</summary>
    public string Picture(int columns = 40, int rows = 20)
    {
        const double Wide = 3.4;
        const double High = 2.3;
        const double Reach = 0.2;
        const string Shades = " .:+#";
        var picture = new StringBuilder();

        for (var r = 0; r < rows; r++)
        {
            var py = High / 2 - (r + 0.5) / rows * High;

            for (var c = 0; c < columns; c++)
            {
                var px = (c + 0.5) / columns * Wide - Wide / 2;
                var thick = 0.0;

                for (var i = 0; i < Grains; i++)
                {
                    var at = At(i);
                    var q = ((at.X - px) * (at.X - px) + (at.Y - py) * (at.Y - py)) / (Reach * Reach);
                    thick += q < 1 ? (1 - q) * (1 - q) * (1 - q) : 0;
                }

                picture.Append(Shades[thick < 0.5 ? 0 : thick < 1.2 ? 1 : thick < 2.2 ? 2 : thick < 3.4 ? 3 : 4]);
            }

            picture.Append('\n');
        }

        // Empty rows above and below say nothing
        var lines = picture.ToString().Split('\n').SkipWhile(string.IsNullOrWhiteSpace).Reverse().SkipWhile(string.IsNullOrWhiteSpace).Reverse();
        return string.Join('\n', lines);
    }

    /// <summary>A few words about the form, for the AI that colours it.</summary>
    public string Describe()
    {
        var (lowX, highX, lowY, highY, lowZ, highZ) = (double.MaxValue, double.MinValue, double.MaxValue, double.MinValue, double.MaxValue, double.MinValue);

        for (var i = 0; i < Grains; i++)
        {
            var at = At(i);
            (lowX, highX) = (Math.Min(lowX, at.X), Math.Max(highX, at.X));
            (lowY, highY) = (Math.Min(lowY, at.Y), Math.Max(highY, at.Y));
            (lowZ, highZ) = (Math.Min(lowZ, at.Z), Math.Max(highZ, at.Z));
        }

        var (wide, high, deep) = (highX - lowX, highY - lowY, highZ - lowZ);
        var form = wide > high * 1.5 ? "long and lying" : high > wide * 1.5 ? "tall" : Math.Abs(wide - high) < 0.15 && Math.Abs(wide - deep) < 0.15 ? "round" : "lumpy";
        return FormattableString.Invariant($"{(Pieces > 1 ? "two pieces" : "one piece")}, {form}, {wide:0.0} wide, {high:0.0} high, {deep:0.0} deep");
    }
}
