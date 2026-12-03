using System.IO.Compression;
using System.Text;
using Minotaur.Readers;
using Xunit;

namespace Minotaur.Tests.Readers;

/// <summary>
/// Adapter resolution and plugin tests for the text source manager
/// (Minotaur issue #296): extension routing, the UTF-8 default fallback,
/// content sniffing for renamed containers, readable errors for binary
/// formats without an adapter, and plugin registration replacing a
/// built-in adapter for a format under development.
/// </summary>
public sealed class TextSourceAdapterManagerTests
{
    private static string CreateZip(params (string EntryName, string Content)[] parts)
    {
        var path = Path.Combine(Path.GetTempPath(), $"minotaur-readers-{Guid.NewGuid():N}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entryName, content) in parts)
        {
            var entry = zip.CreateEntry(entryName);
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write(content);
        }

        return path;
    }

    private static string CreateDocx()
    {
        return CreateZip(
            ("[Content_Types].xml",
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>"),
            ("word/document.xml",
                "<w:document xmlns:w=\"http://purl.org\"><w:body><w:p><w:r><w:t>doc body</w:t></w:r></w:p></w:body></w:document>"));
    }

    [Fact]
    public void RegisteredAdapters_IncludeBuiltIns()
    {
        var manager = new TextSourceAdapterManager();

        Assert.NotNull(manager.GetAdapter(Utf8TextAdapter.AdapterIdValue));
        Assert.NotNull(manager.GetAdapter(DocxTextAdapter.AdapterIdValue));
        Assert.NotNull(manager.GetAdapter(XlsxTextAdapter.AdapterIdValue));
        Assert.NotNull(manager.GetAdapter(PptxTextAdapter.AdapterIdValue));
    }

    [Fact]
    public void UnknownTextExtension_FallsBackToUtf8()
    {
        var path = Path.Combine(Path.GetTempPath(), $"minotaur-readers-{Guid.NewGuid():N}.unknownext");
        File.WriteAllText(path, "plain text in an unknown extension");

        var document = new TextSourceAdapterManager().Read(path);

        Assert.Equal(Utf8TextAdapter.AdapterIdValue, document.AdapterId);
        Assert.Equal("plain text in an unknown extension", Assert.Single(document.Parts).Text);
    }

    [Fact]
    public void RenamedDocx_SniffsAsZipAndRoutesByContentType()
    {
        var docxPath = CreateDocx();
        var renamedPath = docxPath.Replace(".zip", ".bin");
        File.Move(docxPath, renamedPath);

        var document = new TextSourceAdapterManager().Read(renamedPath);

        Assert.Equal(DocxTextAdapter.AdapterIdValue, document.AdapterId);
        Assert.Equal("doc body", Assert.Single(document.Parts).Text);
    }

    [Fact]
    public void NonOfficeZip_FailsWithReadableError()
    {
        var path = CreateZip(("other/readme.txt", "not an office document"));

        var ex = Assert.Throws<TextSourceReadException>(() => new TextSourceAdapterManager().Read(path));
        Assert.Contains("no text adapter", ex.Message);
    }

    [Fact]
    public void PdfMagic_FailsWithReadableErrorPointingAtTheRoadmap()
    {
        var path = Path.Combine(Path.GetTempPath(), $"minotaur-readers-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, "%PDF-1.7\ncompressed payload bytes follow");

        var ex = Assert.Throws<TextSourceReadException>(() => new TextSourceAdapterManager().Read(path));
        Assert.Contains("PDF", ex.Message);
    }

    [Fact]
    public void BinaryFile_FailsWithReadableErrorInsteadOfScanningGarbage()
    {
        var path = Path.Combine(Path.GetTempPath(), $"minotaur-readers-{Guid.NewGuid():N}.dat");
        File.WriteAllBytes(path, new byte[] { 0x01, 0x02, 0x00, 0x03, 0x04 });

        var ex = Assert.Throws<TextSourceReadException>(() => new TextSourceAdapterManager().Read(path));
        Assert.Contains("binary", ex.Message);
    }

    [Fact]
    public void CorruptDocx_FailsWithReadableError()
    {
        var path = Path.Combine(Path.GetTempPath(), $"minotaur-readers-{Guid.NewGuid():N}.docx");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("PK\u0003\u0004 this is not a real zip archive"));

        var ex = Assert.Throws<TextSourceReadException>(() => new TextSourceAdapterManager().Read(path));
        Assert.Contains("OOXML", ex.Message);
    }

    [Fact]
    public void RegisteredPlugin_ReplacesBuiltInForItsExtension()
    {
        var docxPath = CreateDocx();
        var manager = new TextSourceAdapterManager();
        manager.RegisterAdapter(new StubDocxPlugin());

        var document = manager.Read(docxPath);

        Assert.Equal("stub-docx-plugin", document.AdapterId);
        Assert.Equal("plugin took over .docx", Assert.Single(document.Parts).Text);
        // Replacing an adapter keeps the other built-ins intact.
        Assert.NotNull(manager.GetAdapter(XlsxTextAdapter.AdapterIdValue));
    }

    [Fact]
    public void PluginReplacingExtension_AlsoServesSniffedContainersOfThatFlavor()
    {
        var docxPath = CreateDocx();
        var renamedPath = docxPath.Replace(".zip", ".bin");
        File.Move(docxPath, renamedPath);
        var manager = new TextSourceAdapterManager();
        manager.RegisterAdapter(new StubDocxPlugin());

        var document = manager.Read(renamedPath);

        Assert.Equal("stub-docx-plugin", document.AdapterId);
    }

    private sealed class StubDocxPlugin : ITextSourceAdapter
    {
        public string AdapterId => "stub-docx-plugin";

        public string DisplayName => "Stub docx plugin (test)";

        public string[] SupportedExtensions => new[] { ".docx" };

        public TextDocument Read(string filePath)
            => new(filePath, AdapterId, new[] { new TextPart("plugin-part", "plugin took over .docx") });
    }
}
