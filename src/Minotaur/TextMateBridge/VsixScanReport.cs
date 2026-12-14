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
/// Result of structurally scanning a VSIX (zip listing, caps, package.json, license, hash).
/// </summary>
public sealed class VsixScanReport
{
    public required string Sha256 { get; init; }
    public required long VsixBytes { get; init; }
    public int EntryCount { get; init; }
    public string? License { get; init; }
    public IReadOnlyList<string> LicenseFiles { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Findings { get; init; } = Array.Empty<string>();
    public bool Accepted { get; init; }
    public string? RejectReason { get; init; }
}

/// <summary>
/// Thrown when a VSIX is rejected by <see cref="VsixScanner"/> (deny-by-default gate).
/// </summary>
public sealed class VsixScanException : Exception
{
    public VsixScanReport Report { get; }

    public VsixScanException(VsixScanReport report)
        : base("VSIX rejected by scanner: " + report.RejectReason)
    {
        Report = report;
    }
}
