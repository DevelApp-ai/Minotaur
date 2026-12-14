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

/// <summary>
/// Local VSIX import: hash the file, copy it content-addressed into the cache, and read
/// publisher/name/version from the VSIX's own extension/package.json (fallback: file name
/// and "local"). The file is never executed; only scanned (see <see cref="VsixScanner"/>).
/// </summary>
public sealed class LocalVsixImporter
{
    public AcquiredVsix Import(string vsixPath, string cacheDirectory, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(vsixPath))
        {
            throw new FileNotFoundException("VSIX not found", vsixPath);
        }

        var sha256 = VsixCache.HashFile(vsixPath);
        var bytes = File.ReadAllBytes(vsixPath);
        var finalPath = VsixCache.StoreAsync(cacheDirectory, sha256, bytes, cancellationToken).GetAwaiter().GetResult();

        var fallbackName = Path.GetFileNameWithoutExtension(vsixPath);
        var publisher = string.Empty;
        var name = fallbackName;
        var version = "local";
        using (var ms = new MemoryStream(bytes, writable: false))
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Read))
        {
            var pkg = archive.Entries.FirstOrDefault(e =>
                e.FullName.Replace('\\', '/').Equals("extension/package.json", StringComparison.OrdinalIgnoreCase));
            if (pkg != null)
            {
                using var reader = new StreamReader(pkg.Open(), Encoding.UTF8);
                using var doc = JsonDocument.Parse(reader.ReadToEnd());
                var root = doc.RootElement;
                if (root.TryGetProperty("publisher", out var p) && p.ValueKind == JsonValueKind.String)
                {
                    publisher = p.GetString() ?? string.Empty;
                }

                if (root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                {
                    name = n.GetString() ?? fallbackName;
                }

                if (root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String)
                {
                    version = v.GetString() ?? "local";
                }
            }
        }

        return new AcquiredVsix
        {
            FilePath = finalPath,
            Sha256 = sha256,
            SourceUrl = new Uri(Path.GetFullPath(vsixPath)).AbsoluteUri,
            Publisher = publisher,
            Name = name,
            Version = version,
            TargetPlatform = "universal",
        };
    }
}
