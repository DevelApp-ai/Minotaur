/*
 * This file is part of Minotaur.
 * 
 * Minotaur is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Affero General Public License as published
 * by the Free Software Foundation, either version 3 of the License, or
 * any later version.
 * 
 * Minotaur is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
 * GNU Affero General Public License for more details.
 * 
 * You should have received a copy of the GNU Affero General Public License
 * along with Minotaur. If not, see <https://www.gnu.org/licenses/>.
 */

using System.Text;

namespace Minotaur.Readers;

/// <summary>
/// Reads Excel workbooks (.xlsx) directly as text (Minotaur issue #296): one
/// text part per sheet (named by the sheet name from <c>xl/workbook.xml</c>),
/// one line per non-empty cell in sheet order, <c>CellRef: value</c> so every
/// line carries its provenance (<c>Sheet1</c> part + <c>B7</c> cell line).
/// Values resolve shared strings (<c>t="s"</c>), inline strings
/// (<c>t="inlineStr"</c>) and literal/numeric values; formulas emit an extra
/// <c>CellRef[f]: formula</c> line. BCL only.
/// </summary>
public sealed class XlsxTextAdapter : ITextSourceAdapter
{
    /// <summary>The stable adapter id of the Excel adapter.</summary>
    public const string AdapterIdValue = "ooxml-xlsx";

    /// <inheritdoc />
    public string AdapterId => AdapterIdValue;

    /// <inheritdoc />
    public string DisplayName => "Excel workbook (.xlsx)";

    /// <inheritdoc />
    public string[] SupportedExtensions => new[] { ".xlsx" };

    /// <inheritdoc />
    public TextDocument Read(string filePath)
    {
        using var package = OpenXml.OpenPackage(filePath);
        var workbook = OpenXml.ReadEntryXml(package, "xl/workbook.xml")
            ?? throw new TextSourceReadException(
                "not an Excel workbook: the package has no 'xl/workbook.xml' part");
        var root = workbook.Root
            ?? throw new TextSourceReadException("not an Excel workbook: 'xl/workbook.xml' is empty");

        var sharedStrings = ReadSharedStrings(package);

        // Sheet order comes from workbook.xml (the authoritative order), the
        // part names from the workbook relationships.
        var relationships = ReadWorkbookRelationships(package);
        var parts = new List<TextPart>();
        var sheetsElement = OpenXml.Element(root, "sheets")
            ?? throw new TextSourceReadException(
                "not an Excel workbook: 'xl/workbook.xml' has no <sheets> element");
        foreach (var sheet in OpenXml.Elements(sheetsElement, "sheet"))
        {
            var name = OpenXml.Attribute(sheet, "name")
                ?? throw new TextSourceReadException(
                    "not an Excel workbook: a <sheet> element has no name");
            var relationshipId = OpenXml.RelationshipsId(sheet);
            if (relationshipId is null || !relationships.TryGetValue(relationshipId, out var target))
            {
                // Sheets without a worksheet part (chart sheets) carry no cell text.
                continue;
            }

            var worksheet = OpenXml.ReadEntryXml(package, ResolveWorksheetEntryName(target));
            if (worksheet?.Root is null)
            {
                continue;
            }

            parts.Add(new TextPart(name, WorksheetText(worksheet.Root, sharedStrings)));
        }

        if (parts.Count == 0)
        {
            throw new TextSourceReadException(
                "not an Excel workbook: no worksheet part resolved from 'xl/workbook.xml'");
        }

        return new TextDocument(filePath, AdapterIdValue, parts);
    }

    /// <summary>
    /// The shared-string table (<c>xl/sharedStrings.xml</c>): each <c>si</c>
    /// is the concatenation of its text runs. Absent in workbooks without
    /// shared strings.
    /// </summary>
    private static List<string> ReadSharedStrings(System.IO.Compression.ZipArchive package)
    {
        var shared = new List<string>();
        var strings = OpenXml.ReadEntryXml(package, "xl/sharedStrings.xml");
        if (strings?.Root is null)
        {
            return shared;
        }

        foreach (var item in OpenXml.Descendants(strings.Root, "si"))
        {
            var builder = new StringBuilder();
            foreach (var text in OpenXml.Descendants(item, "t"))
            {
                builder.Append(text.Value);
            }

            shared.Add(builder.ToString());
        }

        return shared;
    }

    /// <summary>Relationship id → worksheet entry name (e.g. rId1 → xl/worksheets/sheet1.xml).</summary>
    private static Dictionary<string, string> ReadWorkbookRelationships(System.IO.Compression.ZipArchive package)
    {
        var relationships = new Dictionary<string, string>(StringComparer.Ordinal);
        var rels = OpenXml.ReadEntryXml(package, "xl/_rels/workbook.xml.rels");
        if (rels?.Root is null)
        {
            return relationships;
        }

        foreach (var relationship in OpenXml.Descendants(rels.Root, "Relationship"))
        {
            var id = OpenXml.Attribute(relationship, "Id");
            var target = OpenXml.Attribute(relationship, "Target");
            if (id is not null && target is not null)
            {
                relationships[id] = ResolveWorksheetEntryName(target);
            }
        }

        return relationships;
    }

    /// <summary>
    /// Normalizes a relationship target to a ZIP entry name: relative
    /// targets are relative to <c>xl/</c> (<c>worksheets/sheet1.xml</c> →
    /// <c>xl/worksheets/sheet1.xml</c>), absolute targets drop the leading
    /// slash (<c>/xl/worksheets/sheet1.xml</c> → <c>xl/worksheets/sheet1.xml</c>).
    /// </summary>
    private static string ResolveWorksheetEntryName(string target)
    {
        var normalized = target.Replace('\\', '/');
        if (normalized.StartsWith('/'))
        {
            return normalized.TrimStart('/');
        }

        return normalized.StartsWith("xl/", StringComparison.Ordinal)
            ? normalized
            : $"xl/{normalized}";
    }

    /// <summary>
    /// The sheet as text: one <c>CellRef: value</c> line per non-empty cell in
    /// sheet order, plus one <c>CellRef[f]: formula</c> line per formula cell.
    /// </summary>
    private static string WorksheetText(System.Xml.Linq.XElement worksheetRoot, List<string> sharedStrings)
    {
        var lines = new List<string>();
        var sheetData = OpenXml.Element(worksheetRoot, "sheetData");
        if (sheetData is null)
        {
            return string.Empty;
        }

        foreach (var row in OpenXml.Elements(sheetData, "row"))
        {
            foreach (var cell in OpenXml.Elements(row, "c"))
            {
                AppendCell(lines, cell, sharedStrings);
            }
        }

        return string.Join("\n", lines);
    }

    private static void AppendCell(List<string> lines, System.Xml.Linq.XElement cell, List<string> sharedStrings)
    {
        var reference = OpenXml.Attribute(cell, "r") ?? string.Empty;
        var type = OpenXml.Attribute(cell, "t");
        var value = OpenXml.Element(cell, "v")?.Value;
        var formula = OpenXml.Element(cell, "f")?.Value;

        string? text = null;
        if (string.Equals(type, "s", StringComparison.Ordinal))
        {
            // Shared string: v is the index into the shared-string table.
            if (value is not null && int.TryParse(value, out var index)
                && index >= 0 && index < sharedStrings.Count)
            {
                text = sharedStrings[index];
            }
            else
            {
                throw new TextSourceReadException(
                    $"cell '{(reference.Length > 0 ? reference : "?")}' references shared string index '{value}' " +
                    "outside the shared-string table");
            }
        }
        else if (string.Equals(type, "inlineStr", StringComparison.Ordinal))
        {
            var inline = OpenXml.Element(cell, "is");
            if (inline is not null)
            {
                var builder = new StringBuilder();
                foreach (var run in OpenXml.Descendants(inline, "t"))
                {
                    builder.Append(run.Value);
                }

                text = builder.ToString();
            }
        }
        else
        {
            // Numbers, booleans, literal strings, dates (as serials).
            text = value;
        }

        if (!string.IsNullOrEmpty(text))
        {
            lines.Add($"{(reference.Length > 0 ? reference : "?")}: {text}");
        }

        if (!string.IsNullOrEmpty(formula))
        {
            lines.Add($"{(reference.Length > 0 ? reference : "?")}[f]: {formula}");
        }
    }
}
