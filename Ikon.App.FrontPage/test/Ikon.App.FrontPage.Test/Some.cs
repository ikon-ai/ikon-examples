/// <summary>Files and findings that the tests share.</summary>
public static class Some
{
    public static Sheet Csv(string text, string name = "a.csv", SheetLimits? limits = null) => Sheet.Open(new MemoryStream(Encoding.UTF8.GetBytes(text)), name, limits);

    public static Sheet Sample(string name) => Sheet.Open(new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", name))), name);

    public static readonly string[] Samples = ["shop-sales.csv", "customer-survey.csv", "department-budget.csv"];

    /// <summary>Twelve months of sales in two regions. North always sells more, December is far above the rest, and the year ends higher than it began.</summary>
    public const string Sales = """
        Month,Region,Sales
        2025-01,North,100
        2025-01,South,50
        2025-02,North,110
        2025-02,South,40
        2025-03,North,120
        2025-03,South,45
        2025-04,North,115
        2025-04,South,55
        2025-05,North,125
        2025-05,South,50
        2025-06,North,130
        2025-06,South,60
        2025-07,North,120
        2025-07,South,50
        2025-08,North,135
        2025-08,South,55
        2025-09,North,140
        2025-09,South,60
        2025-10,North,145
        2025-10,South,65
        2025-11,North,150
        2025-11,South,60
        2025-12,North,400
        2025-12,South,200
        """;

    /// <summary>A workbook of two sheets, with a title above the table of the first.</summary>
    public static MemoryStream Workbook(Action<ZipArchive>? more = null)
    {
        var file = new MemoryStream();

        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Put("[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
            Put("_rels/.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Put("xl/workbook.xml", """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S" sheetId="1" r:id="r1"/><sheet name="T" sheetId="2" r:id="r2"/></sheets></workbook>""");
            Put("xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="r2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/></Relationships>""");
            Put("xl/worksheets/sheet1.xml", """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>Cities of the north</t></is></c></row><row r="2"><c r="A2" t="inlineStr"><is><t>city</t></is></c><c r="B2" t="inlineStr"><is><t>people</t></is></c></row><row r="3"><c r="A3" t="inlineStr"><is><t>Oulu</t></is></c><c r="B3"><v>215000</v></c></row><row r="4"><c r="A4" t="inlineStr"><is><t>Kemi</t></is></c><c r="B4"><v>20000</v></c></row></sheetData></worksheet>""");
            Put("xl/worksheets/sheet2.xml", """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>other</t></is></c></row></sheetData></worksheet>""");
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

    /// <summary>A workbook of one sheet whose cells carry number formats: style 1 is a percentage, style 2 a date and style 3 an amount in euros.</summary>
    public static MemoryStream Formatted(string rows)
    {
        var file = new MemoryStream();

        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Put("[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");
            Put("_rels/.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Put("xl/workbook.xml", """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S" sheetId="1" r:id="r1"/></sheets></workbook>""");
            Put("xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="r2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Put("xl/styles.xml", """<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="1"><numFmt numFmtId="164" formatCode="#,##0.00\ [$€-40B]"/></numFmts><cellXfs count="4"><xf numFmtId="0"/><xf numFmtId="9" applyNumberFormat="1"/><xf numFmtId="14" applyNumberFormat="1"/><xf numFmtId="164" applyNumberFormat="1"/></cellXfs></styleSheet>""");
            Put("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>{rows}</sheetData></worksheet>""");

            void Put(string name, string text)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        file.Position = 0;
        return file;
    }

    public static Finding Of(Reading reading, string kind) => reading.Findings.First(f => f.Kind == kind);

    public static Fact Fact(Finding finding, string key) => finding.Facts.First(f => f.Key == $"{finding.Id}.{key}");
}
