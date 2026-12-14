/*
 * This file is part of Minotaur.
 *
 * Minotaur is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Affero General Public License as published
 * by the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * Minotaur is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
 * GNU Affero General Public License for more details.
 *
 * You should have received a copy of the GNU Affero General Public License
 * along with Minotaur. If not, see <https://www.gnu.org/licenses/>.
 */

namespace Minotaur.TextMateBridge;

/// <summary>One registered TextMate grammar with its provenance.</summary>
public sealed class GrammarRegistryEntry
{
    public required ProvenanceRecord Provenance { get; init; }
    public required string ScopeName { get; init; }
    public string? LanguageId { get; init; }
    public required string PathInVsix { get; init; }
    public required TmLanguageModel Grammar { get; init; }
    public string[] FileExtensions { get; init; } = Array.Empty<string>();
    public string[] Aliases { get; init; } = Array.Empty<string>();
    public IReadOnlyDictionary<string, string> EmbeddedLanguages { get; init; } = new Dictionary<string, string>();
    public string[] InjectTo { get; init; } = Array.Empty<string>();
}
