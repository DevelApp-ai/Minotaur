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
/// The default and fallback adapter (Minotaur issue #296): reads any file as
/// plain UTF-8 text exactly the way the scan pipeline always has
/// (<see cref="File.ReadAllText(string)"/> semantics: UTF-8 with byte-order
/// mark detection, invalid bytes replaced), so every existing text workflow
/// works with no change. Claims no extensions; the manager falls back to this
/// adapter for every file no other adapter claims and that does not sniff as
/// a supported binary container.
/// </summary>
public sealed class Utf8TextAdapter : ITextSourceAdapter
{
    /// <summary>The stable adapter id of the UTF-8 fallback adapter.</summary>
    public const string AdapterIdValue = "utf8-text";

    /// <inheritdoc />
    public string AdapterId => AdapterIdValue;

    /// <inheritdoc />
    public string DisplayName => "Plain text (UTF-8)";

    /// <inheritdoc />
    public string[] SupportedExtensions => Array.Empty<string>();

    /// <inheritdoc />
    public TextDocument Read(string filePath)
        => new(filePath, AdapterIdValue, new[] { new TextPart(string.Empty, File.ReadAllText(filePath)) });
}
