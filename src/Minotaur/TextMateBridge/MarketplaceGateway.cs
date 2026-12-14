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

using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Minotaur.TextMateBridge;

/// <summary>
/// VS Code Marketplace gateway: resolves versions via the gallery extensionquery API and
/// downloads the VSIXPackage asset (fallback: the vspackage endpoint). On-demand only,
/// no bulk harvesting.
/// </summary>
public sealed class MarketplaceGateway : IVsixSource
{
    private const string QueryUrl = "https://marketplace.visualstudio.com/_apis/public/gallery/extensionquery";
    private const string VsixAssetType = "Microsoft.VisualStudio.Services.VSIXPackage";

    private readonly HttpClient _http;

    public MarketplaceGateway(HttpClient http)
    {
        _http = http;
    }

    public string SourceName => "vscode-marketplace";

    public async Task<AcquiredVsix> AcquireAsync(VsixRequest request, string cacheDirectory, CancellationToken cancellationToken = default)
    {
        var extensionName = request.Publisher + "." + request.Name;
        var query = new
        {
            filters = new object[]
            {
                new
                {
                    criteria = new object[] { new { filterType = 8, value = extensionName } },
                    pageNumber = 1,
                    pageSize = 10,
                    sortBy = 0,
                    sortOrder = 0,
                },
            },
            assetTypes = new[] { VsixAssetType },
            flags = 0x1 | 0x2 | 0x40, // IncludeVersions | IncludeFiles | IncludeAssetUri
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, QueryUrl)
        {
            Content = new StringContent(JsonSerializer.Serialize(query), Encoding.UTF8, "application/json"),
        };
        req.Headers.Accept.ParseAdd("application/json;api-version=7.1-preview.1");
        using var response = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

        var extensions = doc.RootElement.GetProperty("results")[0].GetProperty("extensions");
        if (extensions.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("Extension not found on marketplace: " + extensionName);
        }

        var versions = extensions[0].GetProperty("versions");
        string chosenVersion;
        string? assetSource = null;
        if (!string.IsNullOrEmpty(request.Version))
        {
            chosenVersion = request.Version!;
            foreach (var v in versions.EnumerateArray())
            {
                if (v.GetProperty("version").GetString() == chosenVersion)
                {
                    assetSource = FindVsixAsset(v);
                    break;
                }
            }

            if (assetSource == null)
            {
                throw new InvalidOperationException("Version " + chosenVersion + " not found for " + extensionName);
            }
        }
        else
        {
            string? best = null;
            JsonElement bestElement = default;
            foreach (var v in versions.EnumerateArray())
            {
                var vs = v.GetProperty("version").GetString() ?? "0";
                if (best == null || CompareVersions(vs, best) > 0)
                {
                    best = vs;
                    bestElement = v;
                }
            }

            chosenVersion = best ?? throw new InvalidOperationException("No versions for " + extensionName);
            assetSource = FindVsixAsset(bestElement);
        }

        var platform = request.TargetPlatform ?? "universal";
        var downloadUrl = assetSource
            ?? "https://marketplace.visualstudio.com/_apis/public/gallery/publishers/" + request.Publisher
               + "/vsextensions/" + request.Name + "/" + chosenVersion + "/vspackage?targetPlatform=" + platform;

        var bytes = await _http.GetByteArrayAsync(downloadUrl, cancellationToken).ConfigureAwait(false);
        var sha256 = VsixCache.HashBytes(bytes);
        var finalPath = await VsixCache.StoreAsync(cacheDirectory, sha256, bytes, cancellationToken).ConfigureAwait(false);
        return new AcquiredVsix
        {
            FilePath = finalPath,
            Sha256 = sha256,
            SourceUrl = downloadUrl,
            Publisher = request.Publisher,
            Name = request.Name,
            Version = chosenVersion,
            TargetPlatform = platform,
        };
    }

    private static string? FindVsixAsset(JsonElement versionElement)
    {
        if (versionElement.TryGetProperty("files", out var files))
        {
            foreach (var f in files.EnumerateArray())
            {
                if (f.TryGetProperty("assetType", out var at) && at.GetString() == VsixAssetType
                    && f.TryGetProperty("source", out var src))
                {
                    return src.GetString();
                }
            }
        }

        return null;
    }

    internal static int CompareVersions(string a, string b)
    {
        if (Version.TryParse(a, out var va) && Version.TryParse(b, out var vb))
        {
            return va.CompareTo(vb);
        }

        return string.CompareOrdinal(a, b);
    }
}
