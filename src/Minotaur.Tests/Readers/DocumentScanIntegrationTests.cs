using System.IO.Compression;
using System.Text;
using Minotaur.Cli;
using Minotaur.Labyrinth;
using Minotaur.Readers;
using Xunit;

namespace Minotaur.Tests.Readers;

/// <summary>
/// End-to-end document scan (Minotaur issue #296): a .docx built in-memory is
/// scanned by the same pipeline the CLI uses — text source adapter →
/// ScanHost.BuildGraph → ScanHost.RunRules — with no conversion step and no
/// intermediate text file. The finding's location carries the part the text
/// came from ("(word/document.xml)") while rule path filters keep receiving
/// the plain file path, mirroring the CLI wiring.
/// </summary>
public sealed class DocumentScanIntegrationTests
{
    private const string TestGrammarV2 = """
        Grammar: ReadersDocScan
        FormatType: EBNF

        <WS> ::= /[ \t\r\n]+/ => { skip(); }
        <IDENTIFIER> ::= /[a-zA-Z_][a-zA-Z0-9_]*/
        <NUMBER> ::= /[0-9]+/
        <LPAREN> ::= "("
        <RPAREN> ::= ")"
        <COMMA> ::= ","
        <SEMICOLON> ::= ";"
        <EQUALS> ::= "="
        <DOT> ::= "."
        <SLASH> ::= "/"
        <PERCENT> ::= "%"
        <LBRACKET> ::= "["
        <RBRACKET> ::= "]"
        <COALESCE> ::= "??"
        <QMARK> ::= "?"
        <NEW> ::= "new"
        <PLUS> ::= "+"
        <COLON2> ::= "::"

        <program> ::= <statement> ;
        <statement> ::= IDENTIFIER | NUMBER | LPAREN | RPAREN | COMMA | SEMICOLON | EQUALS | DOT | SLASH | PERCENT | LBRACKET | RBRACKET | COALESCE | QMARK | NEW | COLON2 | PLUS ;
        """;

    private const string RuleYaml = """
        rules:
          - id: doc-div-zero
            severity: ERROR
            message: "Division by the constant zero."
            type: search
            pattern: "$A / 0"
        """;

    private static string CreateDocx(params string[] paragraphs)
    {
        var path = Path.Combine(Path.GetTempPath(), $"minotaur-readers-doc-{Guid.NewGuid():N}.docx");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        var contentTypes = zip.CreateEntry("[Content_Types].xml");
        using (var writer = new StreamWriter(contentTypes.Open(), Encoding.UTF8))
        {
            writer.Write("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
        }

        var body = new StringBuilder("<w:document xmlns:w=\"http://purl.org\"><w:body>");
        foreach (var paragraph in paragraphs)
        {
            body.Append("<w:p><w:r><w:t>").Append(paragraph).Append("</w:t></w:r></w:p>");
        }

        body.Append("</w:body></w:document>");
        var document = zip.CreateEntry("word/document.xml");
        using (var writer = new StreamWriter(document.Open(), Encoding.UTF8))
        {
            writer.Write(body.ToString());
        }

        return path;
    }

    [Fact]
    public void Scan_ReadsDocxDirectly_AndReportsPartProvenance()
    {
        var docxPath = CreateDocx("svc.Compute(total / 0);", "ordinary paragraph without findings");
        var manager = new TextSourceAdapterManager();
        var ruleSet = new LabyrinthRuleLoader().Load(RuleYaml);

        // The CLI wiring: adapter read, per-part graph build with the part
        // suffix in the location path, plain file path for path filters.
        var document = manager.Read(docxPath);
        var findings = new List<LabyrinthTaintFinding>();
        foreach (var part in document.Parts)
        {
            var graph = ScanHost.BuildGraph(part.Text, docxPath + part.LocationSuffix, TestGrammarV2, "ReadersDocScan", out var nodes);
            findings.AddRange(ScanHost.RunRules(ruleSet, TestGrammarV2, "ReadersDocScan", graph, nodes, docxPath));
        }

        var finding = Assert.Single(findings);
        Assert.Equal("doc-div-zero", finding.RuleId);

        // Location carries the part provenance: the text came from the Word
        // body part, not from a converted file next to it.
        var location = Assert.IsType<SourceMatchNode>(finding.Sink);
        Assert.Equal(docxPath + " (word/document.xml)", location.FilePath);
        Assert.Equal(1, location.StartLine);
    }
}
