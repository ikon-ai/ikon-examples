using System.IO.Compression;

/// <summary>Looks at the packed parts of a PDF before anything unpacks them. A file of a few megabytes can hold a part that unpacks to gigabytes, and the reader would fill the server's memory with it.
/// This reads the file's bytes itself. It believes no length that the file states, and reads the file's names only to learn how often the reader will unpack a part.</summary>
public static class Packed
{
    /// <summary>The most that one part may unpack to, all its layers together.</summary>
    public const long MostForOne = 24L * 1024 * 1024;

    /// <summary>The most that all parts together may unpack to.</summary>
    public const long MostForAll = 96L * 1024 * 1024;

    private const string Unread = "This PDF is packed or locked in a way that Shortlist doesn't read. Print it to a new PDF and add that one.";

    private const string TooMuch = "This PDF unpacks to far more than its size. Shortlist doesn't read it.";

    // How many times a part may be packed inside itself. A real file packs a part once
    private const int Deepest = 3;

    // A part is handed to the unpacking in pieces that grow from the first size to the second, so that a small part costs little
    private const int FirstPiece = 256;
    private const int LargestPiece = 8192;

    private static readonly byte[] Begin = "stream"u8.ToArray();

    /// <returns>Why the file is not read, or null.</returns>
    /// <param name="stop">Ends the work between two parts and after every few kilobytes read or unpacked.</param>
    /// <param name="counted">Is told of every run of unpacked bytes, with its length.</param>
    public static string? WhyNot(byte[] file, CancellationToken stop = default, long mostForOne = MostForOne, long mostForAll = MostForAll, Action<int>? counted = null)
    {
        var found = new Found();
        new Names(found).Read(file);

        // What comes out of a part can name more layers than the file's plain text did, and then every part is measured again that deep
        while (true)
        {
            if (found.IsUnmeasured || found.Layers > Deepest)
            {
                return Unread;
            }

            var layers = found.Layers;

            if (Parts(file, layers, new Meter(mostForOne, mostForAll, 8L * file.Length, counted), found, stop) is { } why)
            {
                return why;
            }

            if (found.Layers == layers && !found.IsUnmeasured)
            {
                return null;
            }
        }
    }

    private static string? Parts(byte[] file, int layers, Meter meter, Found found, CancellationToken stop)
    {
        var buffer = new byte[LargestPiece];
        var at = 0;
        var lineEnd = -1;

        while (at < file.Length && file.AsSpan(at).IndexOf(Begin) is >= 0 and var next)
        {
            stop.ThrowIfCancellationRequested();
            var word = at + next;
            var after = word + Begin.Length;
            at = after;

            // "endstream" holds the word too
            if (word >= 3 && file.AsSpan(word - 3, 3).SequenceEqual("end"u8))
            {
                continue;
            }

            // The reader begins a part after the first line end that follows the word, whatever stands between them
            if (lineEnd < after)
            {
                lineEnd = file.AsSpan(after).IndexOfAny((byte)'\r', (byte)'\n') is >= 0 and var end ? after + end : file.Length;
            }

            var isBlank = true;

            for (var i = after; i < lineEnd && isBlank; i++)
            {
                isBlank = file[i] is (byte)' ' or (byte)'\t';
            }

            if (lineEnd < file.Length)
            {
                var from = lineEnd + (file[lineEnd] == '\r' && lineEnd + 1 < file.Length && file[lineEnd + 1] == '\n' ? 2 : 1);

                if (Part(file, from, layers, meter, found, buffer, stop) is { } why)
                {
                    return why;
                }
            }

            // Another reader begins it straight after the word, or after one space
            if (!isBlank || lineEnd == file.Length)
            {
                var from = after + (after < file.Length && file[after] == ' ' ? 1 : 0);

                if (Part(file, from, layers, meter, found, buffer, stop) is { } why)
                {
                    return why;
                }
            }
        }

        return null;
    }

    /// <summary>Unpacks a part layer by layer and counts what comes out of each. Nothing that comes out is kept: each layer reads from the one below it through buffers of a fixed size.
    /// The first layer is tried whatever its first two bytes say, because the reader skips them without looking. So is every further layer that the file's names ask the reader for.
    /// A layer beyond those is tried when it begins as packed data does.</summary>
    /// <param name="from">The first byte of the part. The part is read to where its packed data ends: the bytes "endstream" may stand inside the data, and the length that the file states may be false.</param>
    private static string? Part(byte[] file, int from, int layers, Meter meter, Found found, byte[] buffer, CancellationToken stop)
    {
        meter.Begin();
        Stream top = new Source(file, from, meter, stop);
        var made = new List<Layer>();
        var header = new byte[2];

        try
        {
            for (var depth = 1; ; depth++)
            {
                if (top.ReadAtLeast(header, 2, throwOnEndOfStream: false) < 2 || (depth > 1 && depth > layers && !IsPackedHeader(header[0], header[1])))
                {
                    break;
                }

                // No real file packs a part this many times, and each layer may unpack to a thousand times its size
                if (depth > Deepest)
                {
                    return Unread;
                }

                var layer = new Layer(new DeflateStream(top, CompressionMode.Decompress, leaveOpen: true), meter, found);
                made.Add(layer);
                top = layer;
            }

            // The topmost layer may end before it has read all that the layer below gives, so each one is read to its own end
            for (var i = made.Count - 1; i >= 0; i--)
            {
                while (made[i].Read(buffer, 0, buffer.Length) > 0)
                {
                }
            }
        }
        finally
        {
            for (var i = made.Count - 1; i >= 0; i--)
            {
                made[i].Dispose();
            }
        }

        return meter.Why ?? (found.IsUnmeasured ? Unread : null);
    }

    // The two bytes that zlib writes before packed data
    private static bool IsPackedHeader(byte first, byte second) => (first & 0x0F) == 8 && first >> 4 <= 7 && ((first << 8) | second) % 31 == 0;

    /// <summary>What the names in the file say about its parts.</summary>
    private sealed class Found
    {
        /// <summary>A part is locked, or packed in a way that this check can't measure.</summary>
        public bool IsUnmeasured;

        /// <summary>The most layers that one list of ways to pack asks the reader to unpack.</summary>
        public int Layers = 1;
    }

    /// <summary>Counts what is read and what comes out, for one part and for the whole file.</summary>
    private sealed class Meter(long mostForOne, long mostForAll, long mostRead, Action<int>? counted)
    {
        private long _one;
        private long _all;
        private long _read;
        private long _mostRead = mostRead;

        /// <summary>Why the file is refused, once a limit is passed. Nothing more is read or unpacked after that.</summary>
        public string? Why { get; private set; }

        /// <summary>How many bytes may still come out before a limit is passed.</summary>
        public long Left => Math.Max(0, Math.Min(mostForOne - _one, mostForAll - _all));

        public void Begin()
        {
            _one = 0;

            // Each try may read one first piece more than it uses
            _mostRead += 2 * FirstPiece;
        }

        public void Unpacked(int count)
        {
            _one += count;
            _all += count;
            counted?.Invoke(count);

            if (_one > mostForOne || _all > mostForAll)
            {
                Why = TooMuch;
            }
        }

        /// <summary>Bytes that unpack to nothing count here and nowhere else. A file whose parts overlap, so that each try reads the rest of the file, passes this limit.</summary>
        public void Read(int count)
        {
            _read += count;

            if (_read > _mostRead)
            {
                Why ??= Unread;
            }
        }
    }

    private abstract class Reading : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>The file's bytes from where a part begins.</summary>
    private sealed class Source(byte[] file, int from, Meter meter, CancellationToken stop) : Reading
    {
        private int _at = from;
        private int _piece = FirstPiece;

        public override int Read(byte[] buffer, int offset, int count)
        {
            stop.ThrowIfCancellationRequested();

            if (meter.Why != null)
            {
                return 0;
            }

            count = Math.Min(Math.Min(count, _piece), file.Length - _at);
            _piece = Math.Min(_piece * 2, LargestPiece);
            Buffer.BlockCopy(file, _at, buffer, offset, count);
            _at += count;
            meter.Read(count);
            return count;
        }
    }

    /// <summary>One layer of a part: what comes out of the layer below, unpacked once.</summary>
    private sealed class Layer(DeflateStream unpacking, Meter meter, Found found) : Reading
    {
        private readonly Names _names = new(found);
        private bool _isEnded;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_isEnded || meter.Why != null)
            {
                return 0;
            }

            int read;

            try
            {
                // One byte more than may still come out, so that the limit is seen and nothing is unpacked beyond it
                read = unpacking.Read(buffer, offset, (int)Math.Min(count, meter.Left + 1));
            }
            catch (Exception e) when (e is InvalidDataException or IOException)
            {
                // Not packed this way after all, or cut short. The reader gets no further with it either, and what did come out is counted
                read = 0;
            }

            if (read == 0)
            {
                _isEnded = true;
                return 0;
            }

            meter.Unpacked(read);

            // The file's own list of objects can be packed, and a way of packing can be named in it
            _names.Read(buffer.AsSpan(offset, read));
            return read;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                unpacking.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Reads the names ("/FlateDecode") in a run of bytes, piece by piece. A letter of a name may be written as a number ("#4C"); only inside a name is it read so, because "#F2" in a picture's bytes is no letter.</summary>
    private sealed class Names(Found found)
    {
        // Ways of packing that this check can't measure. A file that names one is refused. A locked file is too: its parts can only be measured once they are unlocked
        private static readonly string[] Unmeasured = ["LZWDecode", "RunLengthDecode", "ASCII85Decode", "ASCIIHexDecode", "Encrypt"];

        // The short names of the same. Three letters turn up by chance in a few megabytes of packed bytes, so these count only where a way of packing is expected
        private static readonly string[] UnmeasuredShort = ["LZW", "RL", "A85", "AHx"];

        private static readonly string[] Ways = ["FlateDecode", "Fl", "DCTDecode", "DCT", "CCITTFaxDecode", "CCF", "JBIG2Decode", "JPXDecode", "Crypt"];

        private readonly char[] _name = new char[16];

        // -1 outside a name. A name longer than the longest that is looked for is counted on and never matches
        private int _length = -1;

        // How much of "#4C" has been read: 0 nothing, 1 the sign, 2 the sign and one digit
        private int _coded;
        private char _digit;
        private bool _isComment;

        // The last thing read was "/Filter", "obj", "[" or a way of packing, so a way of packing may follow
        private bool _isWayNext;
        private int _flates;
        private int _wordLength;
        private int _word;

        public void Read(ReadOnlySpan<byte> bytes)
        {
            foreach (var b in bytes)
            {
                One((char)b);
            }
        }

        private static bool IsHex(char c) => c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');

        private static bool IsBlank(char c) => c is '\0' or '\t' or '\n' or '\f' or '\r' or ' ';

        private static bool IsMark(char c) => c is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';

        private void One(char c)
        {
            if (_length >= 0)
            {
                if (_coded == 1 && IsHex(c))
                {
                    (_coded, _digit) = (2, c);
                    return;
                }

                if (_coded == 2 && IsHex(c))
                {
                    _coded = 0;
                    Letter((char)Convert.ToInt32($"{_digit}{c}", 16));
                    return;
                }

                // A sign that no two digits follow is a letter of the name
                if (_coded > 0)
                {
                    Letter('#');

                    if (_coded == 2)
                    {
                        Letter(_digit);
                    }

                    _coded = 0;
                }

                if (c == '#')
                {
                    _coded = 1;
                    return;
                }

                if (!IsBlank(c) && !IsMark(c))
                {
                    Letter(c);
                    return;
                }

                EndOfName();
            }

            if (c == '/')
            {
                EndOfWord();
                _length = 0;
                return;
            }

            // A comment hides nothing: its names are read too, and it ends no list. This errs towards measuring more
            if (_isComment)
            {
                _isComment = c is not ('\r' or '\n');
                return;
            }

            if (IsBlank(c))
            {
                EndOfWord();
                return;
            }

            if (c == '%')
            {
                EndOfWord();
                _isComment = true;
                return;
            }

            if (IsMark(c))
            {
                EndOfWord();
                _isWayNext = c == '[';

                if (c is '[' or ']' or '<' or '>')
                {
                    _flates = 0;
                }

                return;
            }

            _isWayNext = false;
            _word = (_word << 8) | (c & 0xFF);
            _wordLength++;
        }

        private void Letter(char c)
        {
            if (_length < _name.Length)
            {
                _name[_length] = c;
            }

            _length++;
        }

        private void EndOfWord()
        {
            if (_wordLength == 3 && (_word & 0xFFFFFF) == (('o' << 16) | ('b' << 8) | 'j'))
            {
                _isWayNext = true;
            }

            _wordLength = 0;
        }

        private void EndOfName()
        {
            var name = _length <= _name.Length ? new string(_name, 0, _length) : "";
            _length = -1;

            if (Unmeasured.Contains(name) || (_isWayNext && UnmeasuredShort.Contains(name)))
            {
                found.IsUnmeasured = true;
            }

            // "[/FlateDecode /FlateDecode]": the reader unpacks once for each
            if (name is "FlateDecode" or "Fl")
            {
                _flates++;
                found.Layers = Math.Max(found.Layers, _flates);
            }

            _isWayNext = name == "Filter" || (_isWayNext && Ways.Contains(name));
        }
    }
}
