using System.IO.Compression;
using System.Text;
using Minotaur.Readers;
using Xunit;

namespace Minotaur.Tests.Readers;

/// <summary>
/// Text extraction tests for the built-in adapters (Minotaur issue #296):
/// minimal OOXML packages are built in-memory with the BCL ZIP writer, so the
/// tests need no fixtures on disk. Every adapter extracts its format's text
/// directly from the container: no intermediate converted files.
/// </summary>
public sealed class TextSourceAdapterTests
{
    private static string CreatePackage(string extension, params (string EntryName, string Content)[] parts)
    {
        var path = Path.Combine(Path.GetTempPath(), $"minotaur-readers-{Guid.NewGuid():N}{extension}");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entryName, content) in parts)
        {
            var entry = zip.CreateEntry(entryName);
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write(content);
        }

        return path;
    }

    private static (string Path, TextSourceAdapterManager Manager) Read(string extension,
        params (string EntryName, string Content)[] parts)
    {
        var path = CreatePackage(extension, parts);
        return (path, new TextSourceAdapterManager());
    }

    [Fact]
    public void Utf8Fallback_ReadsPlainTextIdenticallyToReadAllText()
    {
        var path = Path.Combine(Path.GetTempPath(), $"minotaur-readers-{Guid.NewGuid():N}.log");
        var content = "hello world\nsecond line with ünicode";
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var document = new TextSourceAdapterManager().Read(path);

        Assert.Equal(Utf8TextAdapter.AdapterIdValue, document.AdapterId);
        var part = Assert.Single(document.Parts);
        Assert.Equal(string.Empty, part.Name);
        Assert.Equal(string.Empty, part.LocationSuffix);
        Assert.Equal(content, part.Text);
        Assert.Equal(File.ReadAllText(path), part.Text);
    }

    [Fact]
    public void Docx_ExtractsParagraphTextInOrder()
    {
        var (path, manager) = Read(".docx",
            ("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"),
            ("word/document.xml", """
                <w:document xmlns:w="http://purl.org">
                  <w:body>
                    <w:p><w:r><w:t>var apiKey = </w:t></w:r><w:r><w:t>apiKeyValue;</w:t></w:r></w:p>
                    <w:p><w:r><w:t>second</w:t></w:r><w:tab/><w:r><w:t>line</w:t></w:r></w:p>
                    <w:p><w:r><w:t/></w:r></w:p>
                  </w:body>
                </w:document>
                """));

        var document = manager.Read(path);

        Assert.Equal(DocxTextAdapter.AdapterIdValue, document.AdapterId);
        var part = Assert.Single(document.Parts);
        Assert.Equal("word/document.xml", part.Name);
        Assert.Equal(" (word/document.xml)", part.LocationSuffix);
        Assert.Equal("var apiKey = apiKeyValue;\nsecond\tline\n", part.Text);
    }

    [Fact]
    public void Docx_WithoutDocumentPart_ThrowsReadableError()
    {
        var (path, manager) = Read(".docx",
            ("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"));

        var ex = Assert.Throws<TextSourceReadException>(() => manager.Read(path));
        Assert.Contains("word/document.xml", ex.Message);
    }

    [Fact]
    public void Xlsx_ExtractsSheetsWithCellRefsSharedStringsAndFormulas()
    {
        var (path, manager) = Read(".xlsx",
            ("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"),
            ("xl/workbook.xml", """
                <workbook xmlns="http://purl.org" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets>
                    <sheet name="Sheet1" sheetId="1" r:id="rId1"/>
                    <sheet name="Data" sheetId="2" r:id="rId2"/>
                  </sheets>
                </workbook>
                """),
            ("xl/_rels/workbook.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Target="worksheets/sheet1.xml"/>
                  <Relationship Id="rId2" Target="/xl/worksheets/sheet2.xml"/>
                </Relationships>
                """),
            ("xl/sharedStrings.xml", """
                <sst xmlns="http://purl.org">
                  <si><t>AKIA1234567890ABCDEF</t></si>
                  <si><r><t>rich </t></r><r><t>text</t></r></si>
                </sst>
                """),
            ("xl/worksheets/sheet1.xml", """
                <worksheet xmlns="http://purl.org">
                  <sheetData>
                    <row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1"><v>42</v></c></row>
                    <row r="2"><c r="A2" t="inlineStr"><is><t>inline text</t></is></c>
                                <c r="B2"><f>SUM(B1)</f><v>42</v></c></row>
                  </sheetData>
                </worksheet>
                """),
            ("xl/worksheets/sheet2.xml", """
                <worksheet xmlns="http://purl.org">
                  <sheetData>
                    <row r="1"><c r="C3" t="str"><v>literal</v></c></row>
                  </sheetData>
                </worksheet>
                """));

        var document = manager.Read(path);

        Assert.Equal(XlsxTextAdapter.AdapterIdValue, document.AdapterId);
        Assert.Equal(2, document.Parts.Count);

        // Sheet order and names come from workbook.xml, not the file names.
        Assert.Equal("Sheet1", document.Parts[0].Name);
        // Newline-explicit expected value: Windows CI runners check text
        // files out with CRLF (core.autocrlf on the runner image), which a
        // multi-line raw string literal would absorb into the expectation;
        // escaped \n keeps it platform-independent.
        Assert.Equal(
            "A1: AKIA1234567890ABCDEF\nB1: 42\nA2: inline text\nB2: 42\nB2[f]: SUM(B1)",
            document.Parts[0].Text);

        Assert.Equal("Data", document.Parts[1].Name);
        Assert.Equal("C3: literal", document.Parts[1].Text);
    }

    [Fact]
    public void Xlsx_SharedStringRefOutsideTable_ThrowsReadableError()
    {
        var (path, manager) = Read(".xlsx",
            ("[Content_Types].xml", "<Types xmlns=\"http://purl.org\"/>"),
            ("xl/workbook.xml", """
                <workbook xmlns="http://purl.org" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """),
            ("xl/_rels/workbook.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """),
            ("xl/worksheets/sheet1.xml", """
                <worksheet xmlns="http://purl.org">
                  <sheetData><row r="1"><c r="A1" t="s"><v>7</v></c></row></sheetData>
                </worksheet>
                """));

        var ex = Assert.Throws<TextSourceReadException>(() => manager.Read(path));
        Assert.Contains("A1", ex.Message);
        Assert.Contains("shared string", ex.Message);
    }

    [Fact]
    public void Pptx_ExtractsSlidesInNumericOrder()
    {
        var (path, manager) = Read(".pptx",
            ("[Content_Types].xml", "<Types xmlns=\"http://purl.org\"/>"),
            ("ppt/slides/slide2.xml", """
                <p:sld xmlns:p="http://purl.org" xmlns:a="http://purl.org/a">
                  <p:cSld><p:spTree><p:sp><p:txBody><a:p><a:t>API key on slide two</a:t></a:p></p:txBody></p:sp></p:spTree></p:cSld>
                </p:sld>
                """),
            ("ppt/slides/slide10.xml", """
                <p:sld xmlns:p="http://purl.org" xmlns:a="http://purl.org/a">
                  <p:cSld><p:spTree><p:sp><p:txBody><a:p><a:t>tenth</a:t></a:p><a:p><a:t>slide</a:t></a:p></p:txBody></p:sp></p:spTree></p:cSld>
                </p:sld>
                """),
            ("ppt/slides/slide1.xml", """
                <p:sld xmlns:p="http://purl.org" xmlns:a="http://purl.org/a">
                  <p:cSld><p:spTree><p:sp><p:txBody><a:p><a:t>first </a:t><a:t>slide</a:t></a:p></p:txBody></p:sp></p:spTree></p:cSld>
                </p:sld>
                """));

        var document = manager.Read(path);

        Assert.Equal(PptxTextAdapter.AdapterIdValue, document.AdapterId);
        Assert.Equal(3, document.Parts.Count);
        Assert.Equal("ppt/slides/slide1.xml", document.Parts[0].Name);
        Assert.Equal("first slide", document.Parts[0].Text);
        Assert.Equal("API key on slide two", document.Parts[1].Text);
        Assert.Equal("tenth\nslide", document.Parts[2].Text);
    }
}
