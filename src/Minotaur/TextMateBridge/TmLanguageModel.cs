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

using System.Text.Json;

namespace Minotaur.TextMateBridge;

/// <summary>Source format of a grammar data file inside the VSIX.</summary>
public enum GrammarSourceFormat
{
    Json,
    Plist,
}

/// <summary>
/// A parsed tmLanguage grammar data file. JSON grammars are normalized through
/// System.Text.Json; legacy XML plists through <see cref="PlistXml"/>. Both expose
/// the same dictionary-shaped Root. Raw content is kept for the M1 converter.
/// </summary>
public sealed class TmLanguageModel
{
    private TmLanguageModel(string scopeName, GrammarSourceFormat format, string rawContent, IReadOnlyDictionary<string, object?> root)
    {
        ScopeName = scopeName;
        Format = format;
        RawContent = rawContent;
        Root = root;
    }

    public string ScopeName { get; }

    public GrammarSourceFormat Format { get; }

    /// <summary>Raw grammar file content (JSON text or XML plist text).</summary>
    public string RawContent { get; }

    /// <summary>Normalized root dictionary of the grammar.</summary>
    public IReadOnlyDictionary<string, object?> Root { get; }

    public static TmLanguageModel Parse(string pathInVsix, string content)
    {
        IReadOnlyDictionary<string, object?> root;
        GrammarSourceFormat format;
        if (pathInVsix.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            using var doc = JsonDocument.Parse(content);
            root = (IReadOnlyDictionary<string, object?>)JsonToObject(doc.RootElement)!;
            format = GrammarSourceFormat.Json;
        }
        else
        {
            root = (IReadOnlyDictionary<string, object?>)PlistXml.Parse(content)!;
            format = GrammarSourceFormat.Plist;
        }

        var scopeName = root.TryGetValue("scopeName", out var sn) && sn is string s ? s : string.Empty;
        return new TmLanguageModel(scopeName, format, content, root);
    }

    private static object? JsonToObject(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var prop in element.EnumerateObject())
                {
                    dict[prop.Name] = JsonToObject(prop.Value);
                }

                return dict;
            case JsonValueKind.Array:
                return element.EnumerateArray().Select(JsonToObject).ToList();
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Number:
                if (element.TryGetInt64(out var l))
                {
                    return l;
                }

                return element.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return null;
        }
    }
}
