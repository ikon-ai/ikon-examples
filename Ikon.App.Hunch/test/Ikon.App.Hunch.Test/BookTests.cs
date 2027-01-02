public class BookTests
{
    private static Book Open(string csv, string name = "a.csv", BookLimits? limits = null) => Book.Open(new MemoryStream(Encoding.UTF8.GetBytes(csv)), name, limits);

    private static object? One(Book book, string sql, params Pick[] picks) => book.Ask(sql, picks, 10).Rows[0][0];

    [Theory]
    [InlineData("1.5", "2", 3.5)]
    [InlineData("1,234.50", "1", 1235.5)]
    [InlineData("€1,200", "300", 1500)]
    [InlineData("12%", "n/a", 12)]
    [InlineData("1 234", "1", 1235)]
    [InlineData("1,5", "2,25", 3.75)]
    [InlineData("1.234,50", "0,5", 1235)]
    public void NumbersAreReadAsPeopleWriteThem(string first, string second, double sum)
    {
        using var book = Open($"name;amount\na;{first}\nb;{second}\n");

        Assert.Equal(new Column("amount", ColumnKind.Number), book.Columns[1]);
        Assert.Equal(sum, One(book, "SELECT sum(amount) FROM data"));
    }

    [Fact]
    public void CodesAreNotNumbers()
    {
        using var book = Open("zip,phone\n00100,0401234567\n");

        Assert.All(book.Columns, c => Assert.Equal(ColumnKind.Text, c.Kind));
        Assert.Equal("00100", One(book, "SELECT zip FROM data"));
    }

    [Theory]
    [InlineData("24.12.2025", "1.1.2026", "2025-12-24")]
    // Only the second row tells that the day comes first here, and that the month does in the next
    [InlineData("03/04/2025", "31/12/2025", "2025-04-03")]
    [InlineData("03/04/2025", "12/31/2025", "2025-03-04")]
    [InlineData("2025-12-24 18:30", "2025-12-25 07:00", "2025-12-24 18:30")]
    public void DatesOfAllKindsSortAsText(string first, string second, string read)
    {
        using var book = Open($"when,n\n{first},1\n{second},2\n");

        Assert.Equal(ColumnKind.Date, book.Columns[0].Kind);
        Assert.Equal(read, One(book, "SELECT \"when\" FROM data WHERE n = 1"));
    }

    [Fact]
    public void ColumnsWithoutANameOrWithTheSameOneCanStillBeAskedAbout()
    {
        using var book = Open("Name,,name,The \"big\" one\na,b,c,d\n");

        Assert.Equal(["Name", "column 2", "name 2", "The big one"], book.Columns.Select(c => c.Name));
    }

    private static MemoryStream Workbook(Action<ZipArchive>? more = null)
    {
        var file = new MemoryStream();

        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Put("[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
            Put("_rels/.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Put("xl/workbook.xml", """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S" sheetId="1" r:id="r1"/></sheets></workbook>""");
            Put("xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");
            Put("xl/worksheets/sheet1.xml", """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="2"><c r="A2" t="inlineStr"><is><t>city</t></is></c><c r="B2" t="inlineStr"><is><t>people</t></is></c></row><row r="3"><c r="A3" t="inlineStr"><is><t>Oulu</t></is></c><c r="B3"><v>215000</v></c></row></sheetData></worksheet>""");

            more?.Invoke(zip);

            void Put(string name, string text)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        file.Position = 0;
        return file;
    }

    [Fact]
    public void AnExcelFileIsReadToo()
    {
        using var book = Book.Open(Workbook(), "cities.xlsx");

        Assert.Equal((1, 215000d), (book.Rows, One(book, "SELECT people FROM data WHERE city = 'Oulu'")));
    }

    [Fact]
    public void ASmallExcelFileThatUnpacksToTooMuchIsRefused()
    {
        const int limit = 2 * 1024 * 1024;

        var file = Workbook(zip =>
        {
            using var part = zip.CreateEntry("xl/media/big.bin", CompressionLevel.Fastest).Open();
            part.Write(new byte[limit]);
        });

        Assert.True(file.Length < limit / 10);
        Assert.Throws<HunchException>(() => Book.Open(file, "bomb.xlsx", new BookLimits(Unpacked: limit)));
        file.Position = 0;
        Book.Open(file, "bomb.xlsx", new BookLimits(Unpacked: limit * 2)).Dispose();
    }

    [Fact]
    public void ALongCellIsCutAndAFileWithTooMuchTextIsRefused()
    {
        var csv = $"note,n\n{new string('a', 50)},1\n{new string('b', 50)},2\n";

        using var book = Open(csv, limits: new BookLimits(Cell: 10, Text: 30));
        Assert.Equal(10d, One(book, "SELECT max(length(note)) FROM data"));

        // The names and two cut cells of 10 and 1 characters come to 27
        Assert.Throws<HunchException>(() => Open(csv, limits: new BookLimits(Cell: 10, Text: 26)));
    }

    [Fact]
    public void AnEncryptedWorkbookIsToldFromOneThatIsNot()
    {
        byte[] ole = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[504], .. Encoding.Unicode.GetBytes("EncryptedPackage"), .. new byte[64]];

        Assert.True(Book.IsEncrypted(new MemoryStream(ole)));
        Assert.False(Book.IsEncrypted(Workbook()));
        Assert.False(Book.IsEncrypted(new MemoryStream([0xD0, 0xCF, 0x11, 0xE0, .. new byte[600]])));
    }

    [Theory]
    [InlineData("")]
    [InlineData("only,names\n")]
    public void AFileWithNothingInItIsRefused(string csv) => Assert.Throws<HunchException>(() => Open(csv));

    [Fact]
    public void SomethingElseNamedExcelIsRefused() => Assert.Throws<HunchException>(() => Open("not a workbook", "a.xlsx"));

    [Fact]
    public void PicksLeaveRowsOutOfDataAndNotOfEverything()
    {
        using var book = Open("city,year\nOulu,2024\nOulu,2025\nEspoo's,2025\n");
        var oulu = new Pick("city", "Oulu", "Oulu");

        Assert.Equal(2d, One(book, "SELECT count(*) FROM data", oulu));
        Assert.Equal(3d, One(book, "SELECT count(*) FROM everything", oulu));
        Assert.Equal(1d, One(book, "SELECT count(*) FROM data", oulu, new Pick("year", "2025", "2025")));
        Assert.Equal(1d, One(book, "SELECT count(*) FROM data", new Pick("city", "Espoo's", "")));
    }

    [Theory]
    [InlineData("DROP TABLE everything")]
    [InlineData("SELECT 1); DELETE FROM everything; SELECT * FROM (SELECT 1")]
    [InlineData("SELECT 1); ATTACH DATABASE '/tmp/hunch-test.db' AS other; SELECT * FROM (SELECT 1")]
    [InlineData("SELECT 1); PRAGMA journal_mode; SELECT * FROM (SELECT 1")]
    [InlineData("SELECT load_extension('x')")]
    [InlineData("SELECT length(zeroblob(500000000))")]
    [InlineData("SELECT nothing FROM data")]
    [InlineData("SELECT \"nothing\" FROM data")]
    public void AQuestionCanOnlyRead(string sql)
    {
        using var book = Open("n\n1\n2\n");

        Assert.Throws<HunchException>(() => book.Ask(sql, [], 10));
        Assert.Equal(2d, One(book, "SELECT count(*) FROM everything"));
    }

    [Fact]
    public void ACommentAtTheEndHidesNothing()
    {
        using var book = Open("n\n1\n2\n3\n");

        Assert.Equal(2, book.Ask("SELECT n FROM data -- all", [], 2).Rows.Count);
    }
}
