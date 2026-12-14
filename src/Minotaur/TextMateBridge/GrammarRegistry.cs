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

/// <summary>
/// Registry of acquired TextMate grammars: scopeName -> entry, languageId -> entry,
/// fileExtension -> entry. Thread-safe.
/// </summary>
public sealed class GrammarRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, GrammarRegistryEntry> _byScope = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GrammarRegistryEntry> _byLanguage = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GrammarRegistryEntry> _byExtension = new(StringComparer.OrdinalIgnoreCase);

    public void Register(GrammarRegistryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_gate)
        {
            _byScope[entry.ScopeName] = entry;
            if (!string.IsNullOrEmpty(entry.LanguageId))
            {
                _byLanguage[entry.LanguageId!] = entry;
            }

            foreach (var ext in entry.FileExtensions)
            {
                var normalized = ext.StartsWith(".") ? ext : "." + ext;
                _byExtension[normalized] = entry;
            }
        }
    }

    public bool TryGetByScopeName(string scopeName, out GrammarRegistryEntry? entry)
    {
        lock (_gate)
        {
            return _byScope.TryGetValue(scopeName, out entry);
        }
    }

    public bool TryGetByLanguageId(string languageId, out GrammarRegistryEntry? entry)
    {
        lock (_gate)
        {
            return _byLanguage.TryGetValue(languageId, out entry);
        }
    }

    public bool TryGetByExtension(string fileExtension, out GrammarRegistryEntry? entry)
    {
        var normalized = fileExtension.StartsWith(".") ? fileExtension : "." + fileExtension;
        lock (_gate)
        {
            return _byExtension.TryGetValue(normalized, out entry);
        }
    }

    public IReadOnlyCollection<GrammarRegistryEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return _byScope.Values.ToArray();
            }
        }
    }
}
