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
/// Options for the TextMate bridge (VS Code marketplace grammars as native sources).
/// Tracked by Minotaur #319 / #320 (TDS v1.2).
/// </summary>
public sealed class TextMateBridgeOptions
{
    /// <summary>
    /// Cache root. VSIX files are stored content-addressed under {CacheDirectory}/vsix/{sha256}.vsix.
    /// </summary>
    public string CacheDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".textmatebridge");

    /// <summary>
    /// Deny-by-default posture (org decision #70 license-context rule): a VSIX without a
    /// recorded license (package.json "license" field or a LICENSE* file) is rejected.
    /// </summary>
    public bool RequireLicenseRecorded { get; set; } = true;

    /// <summary>Maximum accepted VSIX file size in bytes (zip-bomb guard).</summary>
    public long MaxVsixBytes { get; set; } = 200L * 1024 * 1024;

    /// <summary>Maximum accepted entry count inside the VSIX (zip-bomb guard).</summary>
    public int MaxEntries { get; set; } = 20000;

    /// <summary>Maximum accepted uncompressed size of a single VSIX entry.</summary>
    public long MaxEntryUncompressedBytes { get; set; } = 100L * 1024 * 1024;

    /// <summary>HTTP timeout for marketplace / Open VSX calls, in seconds.</summary>
    public int HttpTimeoutSeconds { get; set; } = 60;

    /// <summary>User-Agent sent to marketplace endpoints.</summary>
    public string UserAgent { get; set; } = "DevelApp-Minotaur-TextMateBridge/1.0";

    /// <summary>
    /// Optional security scan gate applied to every VSIX before its grammars are read.
    /// The SBoB/Minotaur scan wiring lands with M3 (Labyrinth adapter, Minotaur #329);
    /// the structural checks in <see cref="VsixScanner"/> always run regardless.
    /// </summary>
    public ISecurityScanGate? SecurityGate { get; set; }
}
