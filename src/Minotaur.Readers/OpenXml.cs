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

using System.IO.Compression;
using System.Xml.Linq;

namespace Minotaur.Readers;

/// <summary>
/// Shared helpers for the OOXML adapters (Minotaur issue #296): open the ZIP
/// container, fetch parts by exact entry name, and walk the XML by local name
/// so extraction survives namespace-variant producers (Word, Excel, PowerPoint,
/// LibreOffice, and in-memory writers do not always agree on prefix bindings).
/// </summary>
internal static class OpenXml
{
    /// <summary>Opens the OOXML package read-only.</summary>
    public static ZipArchive OpenPackage(string filePath)
    {
        try
        {
            return ZipFile.OpenRead(filePath);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            throw new TextSourceReadException(
                $"not a valid OOXML package (ZIP container expected): {ex.Message}", ex);
        }
    }

    /// <summary>
    /// The entry with the exact name, or null when the package has no such part.
    /// </summary>
    public static ZipArchiveEntry? Entry(ZipArchive package, string entryName)
        => package.Entries.FirstOrDefault(e => OrdinalPathEquals(e.FullName, entryName));

    /// <summary>
    /// Reads an entry as UTF-8 text, or null when the part is absent.
    /// </summary>
    public static string? ReadEntryText(ZipArchive package, string entryName)
    {
        var entry = Entry(package, entryName);
        if (entry is null)
        {
            return null;
        }

        using var stream = entry.Open();
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Parses an entry as XML, or null when the part is absent. Malformed XML
    /// surfaces as a <see cref="TextSourceReadException"/> with the part name.
    /// </summary>
    public static XDocument? ReadEntryXml(ZipArchive package, string entryName)
    {
        var text = ReadEntryText(package, entryName);
        if (text is null)
        {
            return null;
        }

        try
        {
            return XDocument.Parse(text);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException)
        {
            throw new TextSourceReadException(
                $"part '{entryName}' is not valid XML: {ex.Message}", ex);
        }
    }

    /// <summary>Ordinal ZIP entry name comparison (case-sensitive, slash-insensitive at position 0 only is NOT applied: exact).</summary>
    public static bool OrdinalPathEquals(string a, string b)
        => string.Equals(a, b, StringComparison.Ordinal);

    /// <summary>The descendants of <paramref name="element"/> with the given local name, in document order.</summary>
    public static IEnumerable<XElement> Descendants(XElement element, string localName)
        => element.Descendants().Where(e => e.Name.LocalName == localName);

    /// <summary>The children of <paramref name="element"/> with the given local name, in document order.</summary>
    public static IEnumerable<XElement> Elements(XElement element, string localName)
        => element.Elements().Where(e => e.Name.LocalName == localName);

    /// <summary>The first child with the given local name, or null.</summary>
    public static XElement? Element(XElement element, string localName)
        => element.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    /// <summary>The attribute with the given local name (any namespace), or null.</summary>
    public static string? Attribute(XElement element, string localName)
        => element.Attributes().FirstOrDefault(a => a.Name.LocalName == localName)?.Value;

    /// <summary>
    /// The relationships namespace is the only attribute namespace the OOXML
    /// adapters need to identify (the workbook <c>r:id</c> of a sheet); this
    /// checks a local name in that namespace without pinning a prefix.
    /// </summary>
    public static string? RelationshipsId(XElement element)
        => element.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "id"
                && a.Name.Namespace.NamespaceName.StartsWith(
                    "http://schemas.openxmlformats.org/officeDocument/2006/relationships",
                    StringComparison.Ordinal))?.Value;
}
