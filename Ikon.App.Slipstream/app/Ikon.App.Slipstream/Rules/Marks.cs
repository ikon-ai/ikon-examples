/// <summary>Packs where a car was, for the ghost of the best lap. marks.ts reads the same bytes.</summary>
public static class Marks
{
    public const int Size = 18;

    /// <summary>A path has one mark for this many steps.</summary>
    public const int StepsPerMark = 6;

    public static void Add(List<byte> path, CarNow car)
    {
        Span<byte> mark = stackalloc byte[Size];
        BinaryPrimitives.WriteSingleLittleEndian(mark, car.X);
        BinaryPrimitives.WriteSingleLittleEndian(mark[4..], car.Y);
        BinaryPrimitives.WriteSingleLittleEndian(mark[8..], car.Z);
        BinaryPrimitives.WriteSingleLittleEndian(mark[12..], car.Heading);
        mark[16] = unchecked((byte)(sbyte)Math.Clamp(car.Steer * 100, -100, 100));
        mark[17] = (byte)Math.Clamp(car.Slide * 250, 0, 250);
        path.AddRange(mark);
    }
}
