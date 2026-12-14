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

/// <summary>
/// Open VSX registry gateway (fallback when a publisher is not on the MS marketplace).
/// On-demand only: GET /api/{namespace}/{name}[/{version}], then the files.download URL.
/// </summary>
public sealed class OpenVsxGateway : IVsixSource
{
    private readonly HttpClient _http;

    public OpenVsxGateway(HttpClient http)
    {
        _http = http;
    }

    public string SourceName => "open-vsx";

    public async Task<AcquiredVsix> AcquireAsync(VsixRequest request, string cacheDirectory, CancellationToken cancellationToken = default)
    {
        var apiUrl = string.IsNullOrEmpty(request.Version)
            ? "https://open-vsx.org/api/" + request.Publisher + "/" + request.Name
            : "https://open-vsx.org/api/" + request.Publisher + "/" + request.Name + "/" + request.Version;

        using var response = await _http.GetAsync(apiUrl, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        var root = doc.RootElement;
        var version = root.GetProperty("version").GetString() ?? request.Version ?? "latest";
        var downloadUrl = root.GetProperty("files").GetProperty("download").GetString()
            ?? throw new InvalidOperationException("Open VSX metadata has no files.download for " + request.Publisher + "/" + request.Name);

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
            Version = version,
            TargetPlatform = request.TargetPlatform ?? "universal",
        };
    }
}
