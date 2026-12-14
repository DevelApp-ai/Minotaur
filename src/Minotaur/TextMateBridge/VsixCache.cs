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

using System.Security.Cryptography;

namespace Minotaur.TextMateBridge;

/// <summary>Content-addressed VSIX cache under {CacheDirectory}/vsix/{sha256}.vsix.</summary>
internal static class VsixCache
{
    public static string VsixPath(string cacheDirectory, string sha256) =>
        Path.Combine(cacheDirectory, "vsix", sha256 + ".vsix");

    public static string HashBytes(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static string HashFile(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    public static async Task<string> StoreAsync(string cacheDirectory, string sha256, byte[] bytes, CancellationToken cancellationToken = default)
    {
        var dir = Path.Combine(cacheDirectory, "vsix");
        Directory.CreateDirectory(dir);
        var final = VsixPath(cacheDirectory, sha256);
        if (File.Exists(final))
        {
            return final;
        }

        var tmpDir = Path.Combine(cacheDirectory, "tmp");
        Directory.CreateDirectory(tmpDir);
        var tmp = Path.Combine(tmpDir, Guid.NewGuid().ToString("N"));
        await File.WriteAllBytesAsync(tmp, bytes, cancellationToken).ConfigureAwait(false);
        File.Move(tmp, final);
        return final;
    }
}
