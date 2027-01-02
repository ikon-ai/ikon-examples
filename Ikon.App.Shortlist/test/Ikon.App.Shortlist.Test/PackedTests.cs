using System.IO.Compression;

public class PackedTests
{
    private static byte[] Zip(byte[] bytes, CompressionLevel level = CompressionLevel.Optimal)
    {
        using var packed = new MemoryStream();

        using (var packing = new ZLibStream(packed, level))
        {
            packing.Write(bytes);
        }

        return packed.ToArray();
    }

    /// <param name="after">What stands between the word "stream" and the part.</param>
    private static byte[] Pdf(string dictionary, byte[] part, string after = "\n") =>
        [.. Encoding.Latin1.GetBytes($"%PDF-1.7\n1 0 obj\n<< {dictionary} /Length {part.Length} >>\nstream{after}"), .. part, .. "\nendstream\nendobj\n%%EOF\n"u8];

    /// <summary>Zeros, packed as often as asked. The zeros are never held: they are written through the packing in pieces.</summary>
    private static byte[] Nested(int zeros, int times)
    {
        using var packed = new MemoryStream();

        using (var packing = new ZLibStream(packed, CompressionLevel.Optimal))
        {
            var piece = new byte[16_384];

            for (var left = zeros; left > 0; left -= piece.Length)
            {
                packing.Write(piece, 0, Math.Min(piece.Length, left));
            }
        }

        var part = packed.ToArray();

        for (var i = 1; i < times; i++)
        {
            part = Zip(part);
        }

        return part;
    }

    [Fact]
    public void AnOrdinaryPackedPartIsRead()
    {
        var page = Encoding.Latin1.GetBytes(string.Concat(Enumerable.Repeat("BT (Invoices are paid within 45 days) Tj ET\n", 200)));

        Assert.Null(Packed.WhyNot(Pdf("/Filter /FlateDecode", Zip(page))));
        Assert.Null(Packed.WhyNot(Pdf("", "not packed at all"u8.ToArray())));
        Assert.Null(Packed.WhyNot("no parts here"u8.ToArray()));
    }

    [Fact]
    public void APartThatUnpacksToFarMoreThanItsSizeIsRefused()
    {
        // 300,000 zeros pack into a few hundred bytes
        var bomb = Zip(new byte[300_000]);
        Assert.True(bomb.Length < 2000);

        Assert.NotNull(Packed.WhyNot(Pdf("/Filter /FlateDecode", bomb), mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.Null(Packed.WhyNot(Pdf("/Filter /FlateDecode", bomb), mostForOne: 400_000, mostForAll: 1_000_000));

        // The file need not say that the part is packed, or may say it in letters written as numbers
        Assert.NotNull(Packed.WhyNot(Pdf("", bomb), mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.NotNull(Packed.WhyNot(Pdf("/Filter /Fl#61teDecode", bomb), mostForOne: 100_000, mostForAll: 1_000_000));
    }

    [Fact]
    public void ManySmallPartsCountTogether()
    {
        var part = Zip(new byte[60_000]);
        byte[] file = [.. Pdf("/Filter /FlateDecode", part), .. Pdf("/Filter /FlateDecode", part), .. Pdf("/Filter /FlateDecode", part)];

        Assert.NotNull(Packed.WhyNot(file, mostForOne: 100_000, mostForAll: 150_000));
        Assert.Null(Packed.WhyNot(file, mostForOne: 100_000, mostForAll: 200_000));
    }

    [Fact]
    public void APartThatIsPackedTwiceIsMeasuredToItsEnd()
    {
        // Small when unpacked once, large when unpacked again
        var twice = Zip(Zip(new byte[300_000]));

        Assert.NotNull(Packed.WhyNot(Pdf("/Filter [/FlateDecode /FlateDecode]", twice), mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.Null(Packed.WhyNot(Pdf("/Filter [/FlateDecode /FlateDecode]", twice), mostForOne: 400_000, mostForAll: 1_000_000));
    }

    [Theory]
    [InlineData("/Filter /LZWDecode")]
    [InlineData("/Filter /#4CZWDecode")]
    [InlineData("/Filter [/ASCII85Decode /FlateDecode]")]
    [InlineData("/Filter /RunLengthDecode")]
    [InlineData("/Encrypt 5 0 R")]
    // The short names that a reader takes too
    [InlineData("/Filter /LZW")]
    [InlineData("/Filter/RL")]
    [InlineData("/Filter [/A85 /Fl]")]
    [InlineData("/Filter [ /Fl /AHx ]")]
    [InlineData("/Filter /#4CZW")]
    public void AWayOfPackingThatCannotBeMeasuredIsRefused(string dictionary)
    {
        Assert.NotNull(Packed.WhyNot(Pdf(dictionary, "anything"u8.ToArray())));
    }

    [Fact]
    public void AWayOfPackingThatIsNamedInsideAPackedPartIsRefusedToo()
    {
        var objects = Zip(Encoding.Latin1.GetBytes("5 0 obj << /Filter /LZWDecode >> endobj"));

        Assert.NotNull(Packed.WhyNot(Pdf("/Type /ObjStm /Filter /FlateDecode", objects)));
    }

    [Fact]
    public void APartWithAWrongHeaderIsMeasuredTooBecauseAReaderSkipsTheHeaderWithoutLooking()
    {
        // The first two bytes no longer say "zlib", and what follows is the same packed data
        var bomb = Zip(new byte[300_000]);
        bomb[0] = 0x00;
        bomb[1] = 0x00;

        Assert.NotNull(Packed.WhyNot(Pdf("/Filter /FlateDecode", bomb), mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.Null(Packed.WhyNot(Pdf("/Filter /FlateDecode", bomb), mostForOne: 400_000, mostForAll: 1_000_000));
    }

    [Fact]
    public void APartIsMeasuredToItsEndAlsoWhenTheWordThatEndsAPartStandsInsideIt()
    {
        // Stored without compression, so the bytes "endstream" stand unchanged near the start of the data, and the zeros come after them
        var part = Zip([.. "endstream"u8, .. new byte[300_000]], CompressionLevel.NoCompression);
        Assert.True(part.AsSpan().IndexOf("endstream"u8) is > 0 and < 64);

        Assert.NotNull(Packed.WhyNot(Pdf("/Filter /FlateDecode", part), mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.Null(Packed.WhyNot(Pdf("/Filter /FlateDecode", part), mostForOne: 400_000, mostForAll: 1_000_000));
    }

    [Fact]
    public void AWayOfPackingThatIsNamedInsideAPackedPartWithNumbersForLettersIsFound()
    {
        var objects = Zip(Encoding.Latin1.GetBytes("5 0 obj << /Filter /#4C#5A#57Decode /Length 10 >> endobj"));

        Assert.NotNull(Packed.WhyNot(Pdf("/Type /ObjStm /Filter /FlateDecode", objects)));
        Assert.Null(Packed.WhyNot(Pdf("/Type /ObjStm /Filter /FlateDecode", Zip(Encoding.Latin1.GetBytes("5 0 obj << /Length 10 >> endobj")))));
    }

    [Fact]
    public void AShortNameCountsOnlyWhereAWayOfPackingIsNamed()
    {
        Assert.Null(Packed.WhyNot(Pdf("/Resources << /XObject << /RL 5 0 R /LZW 6 0 R >> >>", "anything"u8.ToArray())));
    }

    [Fact]
    public void ANumberForALetterIsReadOnlyInsideAName()
    {
        // In text and in a picture's bytes "#4C" is not the letter L
        Assert.Null(Packed.WhyNot(Pdf("", "BT (Order #4CZWDecode, colour #F2F2F2) Tj ET"u8.ToArray())));
        Assert.Null(Packed.WhyNot(Pdf("/Filter /FlateDecode", Zip("BT (Order #4CZWDecode) Tj ET"u8.ToArray()))));
    }

    [Fact]
    public void APictureOfOneFlatColourIsRead()
    {
        // Office's lightest grey, then a box of another colour. A run of one such byte is valid packed data that unpacks to its own size, again and again
        byte[] picture = [.. Enumerable.Repeat((byte)0xF2, 12_000), .. Enumerable.Repeat((byte)0x1F, 300), .. Enumerable.Repeat((byte)0xF2, 2_000)];

        Assert.Null(Packed.WhyNot(Pdf("/Subtype /Image /Filter /FlateDecode", Zip(picture))));
        Assert.Null(Packed.WhyNot(Pdf("/Subtype /Image", picture)));
    }

    [Fact]
    public void APartPackedThreeTimesIsMeasuredThroughEveryLayerAndNothingIsUnpackedBeyondTheLimit()
    {
        var part = Nested(2_000_000, times: 3);
        Assert.True(part.Length < 400);
        var file = Pdf("/Filter [/FlateDecode /FlateDecode /FlateDecode]", part);
        long unpacked = 0;

        Assert.NotNull(Packed.WhyNot(file, mostForOne: 100_000, mostForAll: 1_000_000, counted: count => unpacked += count));

        // All three layers of the part together, and one byte to see that there is more
        Assert.Equal(100_001, unpacked);

        unpacked = 0;
        Assert.Null(Packed.WhyNot(file, mostForOne: 3_000_000, mostForAll: 3_000_000, counted: count => unpacked += count));
        Assert.InRange(unpacked, 2_000_000, 2_010_000);
    }

    [Theory]
    [InlineData(4, "/Filter [/FlateDecode /FlateDecode /FlateDecode /FlateDecode]")]
    [InlineData(5, "/Filter [/FlateDecode /FlateDecode /FlateDecode /FlateDecode /FlateDecode]")]
    // The file need not say how often the part is packed
    [InlineData(4, "/Filter /FlateDecode")]
    [InlineData(5, "")]
    public void APartPackedMoreOftenThanAFileDoesIsRefusedWithoutUnpackingIt(int times, string dictionary)
    {
        // A part of a few hundred bytes. With 1 GB of zeros in place of these it is the same file to the check, which never gets to the zeros
        var part = Nested(300_000, times);
        Assert.True(part.Length < 400);
        long unpacked = 0;

        Assert.NotNull(Packed.WhyNot(Pdf(dictionary, part), counted: count => unpacked += count));
        Assert.True(unpacked < 3_000, $"{unpacked} bytes were unpacked");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData(" \n")]
    [InlineData(" \r\n")]
    [InlineData("\t \r")]
    [InlineData(" ")]
    [InlineData("")]
    public void APartIsMeasuredWhateverStandsBetweenTheWordAndThePart(string after)
    {
        var bomb = Zip(new byte[300_000]);

        Assert.NotNull(Packed.WhyNot(Pdf("/Filter /FlateDecode", bomb, after), mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.Null(Packed.WhyNot(Pdf("/Filter /FlateDecode", bomb, after), mostForOne: 400_000, mostForAll: 1_000_000));
    }

    [Fact]
    public void AnInnerLayerWithAWrongHeaderIsMeasuredWhenTheFileNamesTwoLayers()
    {
        var inner = Zip(new byte[300_000]);
        inner[0] = 0x00;
        inner[1] = 0x00;
        var twice = Zip(inner);

        Assert.NotNull(Packed.WhyNot(Pdf("/Filter [/FlateDecode /FlateDecode]", twice), mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.NotNull(Packed.WhyNot(Pdf("/Filter [ /Fl#61teDecode\n/Fl ]", twice), mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.NotNull(Packed.WhyNot(Pdf("/Filter [/FlateDecode %]\n /FlateDecode]", twice), mostForOne: 100_000, mostForAll: 1_000_000));

        // The two layers may be named elsewhere, also inside a packed part that comes later in the file
        byte[] named = [.. Pdf("/Filter 7 0 R", twice), .. Pdf("", "7 0 obj [/FlateDecode /FlateDecode] endobj"u8.ToArray())];
        byte[] namedInside = [.. Pdf("/Filter 7 0 R", twice), .. Pdf("/Type /ObjStm /Filter /FlateDecode", Zip("7 0 obj [/FlateDecode /FlateDecode] endobj"u8.ToArray()))];
        Assert.NotNull(Packed.WhyNot(named, mostForOne: 100_000, mostForAll: 1_000_000));
        Assert.NotNull(Packed.WhyNot(namedInside, mostForOne: 100_000, mostForAll: 1_000_000));

        // A reader that is asked for one layer unpacks one, and what comes out does not begin as packed data does
        Assert.Null(Packed.WhyNot(Pdf("/Filter /FlateDecode", twice), mostForOne: 100_000, mostForAll: 1_000_000));
    }

    [Fact]
    public void AFileWhosePartsOverlapSoThatEachIsReadToTheEndOfTheFileIsRefused()
    {
        // Each piece is the word, two bytes of header and the start of a stored block of nine bytes: the next piece's word and header. So the data that begins at any piece runs on to the end of the file
        byte[] piece = [.. "stream\n"u8, 0x78, 0x9C, 0x00, 0x09, 0x00, 0xF6, 0xFF];
        byte[] file = [.. "%PDF-1.7\n"u8, .. Enumerable.Repeat(piece, 400).SelectMany(p => p)];

        Assert.NotNull(Packed.WhyNot(file));
        Assert.Null(Packed.WhyNot([.. "%PDF-1.7\n"u8, .. Enumerable.Repeat(piece, 8).SelectMany(p => p)]));
    }
}
