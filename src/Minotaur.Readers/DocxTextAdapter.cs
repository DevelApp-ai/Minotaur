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
/// Reads Word documents (.docx) directly as text (Minotaur issue #296): the
/// <c>word/document.xml</c> body part, one text line per paragraph
/// (<c>w:p</c>), concatenating the runs (<c>w:t</c>) with tabs and breaks
/// preserved (<c>w:tab</c>, <c>w:br</c>, <c>w:cr</c>). BCL only —
/// <c>System.IO.Compression</c> + <c>System.Xml.Linq</c>, no third-party
/// dependencies. Phase 1 extracts the main body part; headers, footers and
/// footnotes are follow-up parts once a scan needs them.
/// </summary>
public sealed class DocxTextAdapter : ITextSourceAdapter
{
    /// <summary>The stable adapter id of the Word adapter.</summary>
    public const string AdapterIdValue = "ooxml-docx";

    /// <inheritdoc />
    public string AdapterId => AdapterIdValue;

    /// <inheritdoc />
    public string DisplayName => "Word document (.docx)";

    /// <inheritdoc />
    public string[] SupportedExtensions => new[] { ".docx" };

    /// <inheritdoc />
    public TextDocument Read(string filePath)
    {
        using var package = OpenXml.OpenPackage(filePath);
        var document = OpenXml.ReadEntryXml(package, "word/document.xml")
            ?? throw new TextSourceReadException(
                $"not a Word document: the package has no 'word/document.xml' part");
        if (document.Root is null)
        {
            throw new TextSourceReadException("not a Word document: 'word/document.xml' is empty");
        }

        var lines = new List<string>();
        foreach (var paragraph in OpenXml.Descendants(document.Root, "p"))
        {
            lines.Add(ParagraphText(paragraph));
        }

        var text = string.Join("\n", lines);
        return new TextDocument(filePath, AdapterIdValue,
            new[] { new TextPart("word/document.xml", text) });
    }

    /// <summary>
    /// The visible text of one paragraph: run text (<c>w:t</c>) in document
    /// order, tabs (<c>w:tab</c>) as <c>\t</c>, breaks (<c>w:br</c>,
    /// <c>w:cr</c>) as newlines.
    /// </summary>
    private static string ParagraphText(System.Xml.Linq.XElement paragraph)
    {
        var builder = new StringBuilder();
        foreach (var node in paragraph.Descendants())
        {
            switch (node.Name.LocalName)
            {
                case "t":
                    builder.Append(node.Value);
                    break;
                case "tab":
                    builder.Append('\t');
                    break;
                case "br" or "cr":
                    builder.Append('\n');
                    break;
            }
        }

        return builder.ToString();
    }
}
