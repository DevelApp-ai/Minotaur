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
using System.Text.RegularExpressions;

namespace Minotaur.Readers;

/// <summary>
/// Reads PowerPoint decks (.pptx) directly as text (Minotaur issue #296): one
/// text part per slide (<c>slides/slideN.xml</c>, ordered by slide number),
/// one text line per shape paragraph (<c>a:p</c>), concatenating the runs
/// (<c>a:t</c>). BCL only. Phase 1 orders slides by file name (the
/// presentation-part relationship chain is a follow-up if a deck with a
/// non-numeric reordering ever needs it).
/// </summary>
public sealed class PptxTextAdapter : ITextSourceAdapter
{
    /// <summary>The stable adapter id of the PowerPoint adapter.</summary>
    public const string AdapterIdValue = "ooxml-pptx";

    private static readonly Regex SlideNumberPattern = new(
        @"^ppt/slides/slide(\d+)\.xml$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <inheritdoc />
    public string AdapterId => AdapterIdValue;

    /// <inheritdoc />
    public string DisplayName => "PowerPoint deck (.pptx)";

    /// <inheritdoc />
    public string[] SupportedExtensions => new[] { ".pptx" };

    /// <inheritdoc />
    public TextDocument Read(string filePath)
    {
        using var package = OpenXml.OpenPackage(filePath);
        var slides = new List<(int Number, string EntryName)>();
        foreach (var entry in package.Entries)
        {
            var match = SlideNumberPattern.Match(entry.FullName);
            if (match.Success)
            {
                slides.Add((int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), entry.FullName));
            }
        }

        if (slides.Count == 0)
        {
            throw new TextSourceReadException(
                "not a PowerPoint deck: the package has no ppt/slides/slideN.xml parts");
        }

        slides.Sort((a, b) => a.Number.CompareTo(b.Number));
        var parts = new List<TextPart>();
        foreach (var slide in slides)
        {
            var xml = OpenXml.ReadEntryXml(package, slide.EntryName);
            if (xml?.Root is null)
            {
                continue;
            }

            var lines = new List<string>();
            foreach (var paragraph in OpenXml.Descendants(xml.Root, "p"))
            {
                var builder = new StringBuilder();
                foreach (var run in OpenXml.Descendants(paragraph, "t"))
                {
                    builder.Append(run.Value);
                }

                lines.Add(builder.ToString());
            }

            parts.Add(new TextPart(slide.EntryName, string.Join("\n", lines)));
        }

        return new TextDocument(filePath, AdapterIdValue, parts);
    }
}
