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

/// <summary>A request for a VSIX by marketplace coordinates. Version null means latest.</summary>
public sealed record VsixRequest(string Publisher, string Name, string? Version, string? TargetPlatform);

/// <summary>A VSIX acquired from a source and stored content-addressed in the cache.</summary>
public sealed class AcquiredVsix
{
    public required string FilePath { get; init; }
    public required string Sha256 { get; init; }
    public required string SourceUrl { get; init; }
    public required string Publisher { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }
    public string TargetPlatform { get; init; } = "universal";
}

/// <summary>A source of VSIX packages (marketplace, Open VSX, ...). Acquisition is on-demand only.</summary>
public interface IVsixSource
{
    string SourceName { get; }

    Task<AcquiredVsix> AcquireAsync(VsixRequest request, string cacheDirectory, CancellationToken cancellationToken = default);
}
