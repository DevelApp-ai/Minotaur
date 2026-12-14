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
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Minotaur.TextMateBridge;

/// <summary>
/// Structural VSIX scanner: zip-bomb caps, package.json read, license capture
/// (decision #70 context), sha256, and the optional <see cref="ISecurityScanGate"/>.
/// Never executes any VSIX code; only data files are read. Deny-by-default.
/// </summary>
public sealed class VsixScanner
{
    private readonly TextMateBridgeOptions _options;

    public VsixScanner(TextMateBridgeOptions options)
    {
        _options = options;
    }

    public async Task<VsixScanReport> ScanAsync(string vsixPath, CancellationToken cancellationToken = default)
    {
        var findings = new List<string>();
        var file = new FileInfo(vsixPath);
        if (!file.Exists)
        {
            throw new FileNotFoundException("VSIX not found", vsixPath);
        }

        if (file.Length > _options.MaxVsixBytes)
        {
            return Reject(file.Length, findings, "VSIX exceeds MaxVsixBytes (" + file.Length + " > " + _options.MaxVsixBytes + ")");
        }

        string sha256;
        using (var fs = File.OpenRead(vsixPath))
        {
            sha256 = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
        }

        string? packageJsonText = null;
        var licenseFiles = new List<string>();
        int entryCount;
        using (var zipStream = File.OpenRead(vsixPath))
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Read))
        {
            entryCount = archive.Entries.Count;
            if (entryCount > _options.MaxEntries)
            {
                return Reject(file.Length, findings, "VSIX exceeds MaxEntries (" + entryCount + " > " + _options.MaxEntries + ")", sha256);
            }

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Length > _options.MaxEntryUncompressedBytes)
                {
                    return Reject(file.Length, findings, "Entry exceeds MaxEntryUncompressedBytes: " + entry.FullName, sha256);
                }

                var name = entry.FullName.Replace('\\', '/');
                if (name.Equals("extension/package.json", StringComparison.OrdinalIgnoreCase))
                {
                    packageJsonText = ReadEntryText(entry, _options.MaxEntryUncompressedBytes);
                }
                else if (name.StartsWith("extension/", StringComparison.OrdinalIgnoreCase)
                    && name.Contains("license", StringComparison.OrdinalIgnoreCase))
                {
                    licenseFiles.Add(name);
                }
            }
        }

        string? license = null;
        if (packageJsonText != null)
        {
            using var doc = JsonDocument.Parse(packageJsonText);
            if (doc.RootElement.TryGetProperty("license", out var lic) && lic.ValueKind == JsonValueKind.String)
            {
                license = lic.GetString();
            }
        }

        if (_options.RequireLicenseRecorded && string.IsNullOrEmpty(license) && licenseFiles.Count == 0)
        {
            return Reject(file.Length, findings, "No license recorded (package.json license field or LICENSE* file); deny-by-default per decision #70", sha256);
        }

        if (_options.SecurityGate != null)
        {
            var verdict = await _options.SecurityGate.ScanAsync(vsixPath, cancellationToken).ConfigureAwait(false);
            foreach (var f in verdict.Findings)
            {
                findings.Add(f);
            }

            if (!verdict.Accepted)
            {
                return Reject(file.Length, findings, "Rejected by security scan gate", sha256, license, licenseFiles, entryCount);
            }
        }

        return new VsixScanReport
        {
            Sha256 = sha256,
            VsixBytes = file.Length,
            EntryCount = entryCount,
            License = license,
            LicenseFiles = licenseFiles,
            Findings = findings,
            Accepted = true,
            RejectReason = null,
        };
    }

    private static VsixScanReport Reject(long bytes, List<string> findings, string reason, string? sha256 = null, string? license = null, List<string>? licenseFiles = null, int entryCount = 0)
    {
        findings.Add(reason);
        return new VsixScanReport
        {
            Sha256 = sha256 ?? "",
            VsixBytes = bytes,
            EntryCount = entryCount,
            License = license,
            LicenseFiles = licenseFiles ?? Array.Empty<string>(),
            Findings = findings,
            Accepted = false,
            RejectReason = reason,
        };
    }

    private static string ReadEntryText(ZipArchiveEntry entry, long maxChars)
    {
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var buffer = new char[8192];
        var sb = new StringBuilder();
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            sb.Append(buffer, 0, read);
            if (sb.Length > maxChars)
            {
                throw new InvalidDataException("Entry exceeds read cap: " + entry.FullName);
            }
        }

        return sb.ToString();
    }
}
