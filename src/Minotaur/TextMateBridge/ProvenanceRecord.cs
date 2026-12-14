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
/// Per-grammar provenance, mirroring the Minotaur-Grammars docs/LICENSING.md model.
/// </summary>
public sealed class ProvenanceRecord
{
    public required string Publisher { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }
    public string TargetPlatform { get; init; } = "universal";
    public required string Sha256 { get; init; }
    public string? License { get; init; }
    public IReadOnlyList<string> LicenseFiles { get; init; } = Array.Empty<string>();
    public required string MarketplaceUrl { get; init; }
    public DateTime AcquiredUtc { get; init; }
    public required string VsixCachePath { get; init; }

    /// <summary>Decision-#70 context line for the license record.</summary>
    public string LicenseContextLine => "Grammar data file from " + Publisher + "." + Name + "@" + Version
        + " (license: " + (License ?? "see " + string.Join(", ", LicenseFiles)) + ", sha256: " + Sha256 + ")";
}
