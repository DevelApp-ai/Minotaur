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

namespace Minotaur.Readers;

/// <summary>
/// One extracted text region of a scanned file, with the provenance label
/// that identifies the region inside the file (Minotaur issue #296).
/// <para>
/// For plain text files the single part has an empty <see cref="Name"/>, so
/// finding locations are unchanged. For container documents the name is the
/// region the text came from: <c>word/document.xml</c> for a Word body,
/// <c>Sheet1</c> for a worksheet, <c>slides/slide3.xml</c> for a slide.
/// </para>
/// </summary>
public sealed record TextPart(string Name, string Text)
{
    /// <summary>
    /// The suffix to append to the file path in finding locations so reports
    /// carry part provenance (empty for whole-file plain text, so existing
    /// locations do not change).
    /// </summary>
    public string LocationSuffix => Name.Length == 0 ? string.Empty : $" ({Name})";
}

/// <summary>
/// A file read as text: one or more <see cref="TextPart"/>s produced by the
/// adapter that claimed the file, plus which adapter produced them.
/// </summary>
public sealed class TextDocument
{
    /// <summary>Initializes a text document.</summary>
    public TextDocument(string sourceFilePath, string adapterId, IReadOnlyList<TextPart> parts)
    {
        SourceFilePath = sourceFilePath;
        AdapterId = adapterId;
        Parts = parts;
    }

    /// <summary>The file the text was read from.</summary>
    public string SourceFilePath { get; }

    /// <summary>The id of the adapter that produced this document.</summary>
    public string AdapterId { get; }

    /// <summary>
    /// The extracted text regions in document order. Plain text files have
    /// exactly one part with an empty name; container documents have one part
    /// per logical region (body, sheet, slide).
    /// </summary>
    public IReadOnlyList<TextPart> Parts { get; }
}

/// <summary>
/// A file could not be read as text by the adapter that claimed it (corrupt
/// container, missing part, or a binary format with no adapter registered).
/// The message is user-presentable; the CLI skips such files with a warning.
/// </summary>
public sealed class TextSourceReadException : Exception
{
    /// <summary>Initializes the exception with a user-presentable message.</summary>
    public TextSourceReadException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes the exception with a message and inner cause.</summary>
    public TextSourceReadException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// Adapter that reads one file format as text (Minotaur issue #296). One
/// adapter per file format; every adapter is a plugin: it can be registered
/// programmatically or discovered from a plugin directory, and a registered
/// adapter replaces a built-in one claiming the same extensions, so formats
/// under active development (PDF is next) plug in without engine changes.
/// <para>
/// The default <see cref="Utf8TextAdapter"/> claims no extensions and serves
/// as the fallback for every file no other adapter claims, so plain-text
/// scanning keeps working exactly as before, with no change.
/// </para>
/// </summary>
public interface ITextSourceAdapter
{
    /// <summary>
    /// The unique id of this adapter (e.g. <c>utf8-text</c>, <c>ooxml-docx</c>);
    /// registering another adapter with the same id replaces the first.
    /// </summary>
    string AdapterId { get; }

    /// <summary>Human-readable display name for this adapter.</summary>
    string DisplayName { get; }

    /// <summary>
    /// File extensions this adapter claims (with the leading dot,
    /// e.g. <c>.docx</c>). Empty means the adapter claims nothing and only
    /// serves as a fallback (like <see cref="Utf8TextAdapter"/>).
    /// </summary>
    string[] SupportedExtensions { get; }

    /// <summary>
    /// Reads the file as text. Implementations must throw
    /// <see cref="TextSourceReadException"/> with a user-presentable message
    /// when the file cannot be read as the claimed format (corrupt container,
    /// missing part) rather than returning garbage text.
    /// </summary>
    TextDocument Read(string filePath);
}
