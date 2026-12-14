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

using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Minotaur.TextMateBridge;

/// <summary>One grammar extracted from a VSIX, with its language contribution metadata.</summary>
public sealed class ExtractedGrammar
{
    public required string ScopeName { get; init; }
    public required string PathInVsix { get; init; }
    public required TmLanguageModel Model { get; init; }
    public string? LanguageId { get; init; }
    public string[] FileExtensions { get; init; } = Array.Empty<string>();
    public string[] Aliases { get; init; } = Array.Empty<string>();
    public IReadOnlyDictionary<string, string> EmbeddedLanguages { get; init; } = new Dictionary<string, string>();
    public string[] InjectTo { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Extracts grammar data files (syntaxes/*.tmLanguage.json|.plist) from a scanned VSIX,
/// driven by extension/package.json contributes.grammars / contributes.languages.
/// Data files only; no VSIX code is ever executed.
/// </summary>
public sealed class GrammarExtractor
{
    public IReadOnlyList<ExtractedGrammar> Extract(string vsixPath, TextMateBridgeOptions options, CancellationToken cancellationToken = default)
    {
        using var zipStream = File.OpenRead(vsixPath);
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read);

        var packageEntry = archive.Entries.FirstOrDefault(e =>
            e.FullName.Replace('\\', '/').Equals("extension/package.json", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("VSIX has no extension/package.json");

        string packageJson;
        using (var reader = new StreamReader(packageEntry.Open(), Encoding.UTF8))
        {
            packageJson = reader.ReadToEnd();
        }

        var languages = new List<(string Id, string[] Extensions, string[] Aliases)>();
        var grammarContribs = new List<JsonElement>();
        using (var doc = JsonDocument.Parse(packageJson))
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("contributes", out var contributes))
            {
                if (contributes.TryGetProperty("languages", out var langs))
                {
                    foreach (var lang in langs.EnumerateArray())
                    {
                        var id = lang.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
                        var exts = lang.TryGetProperty("extensions", out var extEl)
                            ? extEl.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray()
                            : Array.Empty<string>();
                        var aliases = lang.TryGetProperty("aliases", out var alEl)
                            ? alEl.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray()
                            : Array.Empty<string>();
                        languages.Add((id, exts, aliases));
                    }
                }

                if (contributes.TryGetProperty("grammars", out var grammars))
                {
                    foreach (var g in grammars.EnumerateArray())
                    {
                        grammarContribs.Add(g.Clone());
                    }
                }
            }
        }

        var result = new List<ExtractedGrammar>();
        foreach (var g in grammarContribs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var languageId = g.TryGetProperty("language", out var langEl) ? langEl.GetString() : null;
            var scopeName = g.TryGetProperty("scopeName", out var scopeEl) ? scopeEl.GetString() : null;
            var relPath = g.TryGetProperty("path", out var pathEl) ? pathEl.GetString() : null;
            if (string.IsNullOrEmpty(relPath))
            {
                continue;
            }

            var normalized = relPath!.Replace('\\', '/').TrimStart('.', '/');
            var fullName = "extension/" + normalized;
            var entry = archive.Entries.FirstOrDefault(e =>
                e.FullName.Replace('\\', '/').Equals(fullName, StringComparison.OrdinalIgnoreCase));
            if (entry == null)
            {
                continue;
            }

            if (entry.Length > options.MaxEntryUncompressedBytes)
            {
                throw new InvalidDataException("Grammar entry exceeds cap: " + entry.FullName);
            }

            string content;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                content = reader.ReadToEnd();
            }

            var model = TmLanguageModel.Parse(entry.FullName, content);
            var lang = languages.FirstOrDefault(l => l.Id == languageId);
            var embedded = new Dictionary<string, string>();
            if (g.TryGetProperty("embeddedLanguages", out var emb) && emb.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in emb.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        embedded[prop.Name] = prop.Value.GetString()!;
                    }
                }
            }

            var injectTo = g.TryGetProperty("injectTo", out var inj) && inj.ValueKind == JsonValueKind.Array
                ? inj.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray()
                : Array.Empty<string>();

            result.Add(new ExtractedGrammar
            {
                ScopeName = scopeName ?? model.ScopeName,
                PathInVsix = entry.FullName,
                Model = model,
                LanguageId = languageId,
                FileExtensions = lang.Extensions,
                Aliases = lang.Aliases,
                EmbeddedLanguages = embedded,
                InjectTo = injectTo,
            });
        }

        return result;
    }
}
