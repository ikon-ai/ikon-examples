/// <summary>Packs moments of a ride for the network and the database. marks.ts reads the same bytes.</summary>
public static class Marks
{
    public const int Size = 23;

    /// <summary>A kept path has one mark for this many steps.</summary>
    public const int StepsPerMark = 8;

    public static void Write(Span<byte> to, Mark mark, Hands hands)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(to, (ushort)Math.Min(mark.Steps, ushort.MaxValue));
        BinaryPrimitives.WriteSingleLittleEndian(to[2..], (float)mark.X);
        BinaryPrimitives.WriteSingleLittleEndian(to[6..], (float)mark.Y);
        BinaryPrimitives.WriteSingleLittleEndian(to[10..], (float)mark.S);
        to[14] = Signed(mark.Heading * 80);
        to[15] = Signed(mark.Edge * 100);
        to[16] = (byte)Math.Clamp(mark.Crouch * 200, 0, 255);
        BinaryPrimitives.WriteInt16LittleEndian(to[17..], (short)Math.Clamp(mark.Spun * 100, short.MinValue, short.MaxValue));
        to[19] = hands.ArmLeft;
        to[20] = hands.ArmRight;
        to[21] = (byte)((mark.IsAir ? 1 : 0) | (mark.IsFallen ? 2 : 0) | (mark.IsDone ? 4 : 0) | ((hands.Flags & Hands.ArmsOut) != 0 ? 8 : 0));
        to[22] = (byte)Math.Clamp(mark.Speed * 5, 0, 255);
    }

    private static byte Signed(double value) => unchecked((byte)(sbyte)Math.Clamp(value, -127, 127));
}
