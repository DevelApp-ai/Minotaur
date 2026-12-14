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
/// Facade of the TextMate bridge (Minotaur #319 / #320, TDS v1.2). Acquires VSIX packages
/// on demand (marketplace, then Open VSX) or imports local VSIX files, scans them
/// (deny-by-default), extracts the grammar data files, and registers them with
/// provenance. No bulk harvesting; no VSIX code is ever executed.
/// </summary>
public sealed class TextMateBridge
{
    private readonly TextMateBridgeOptions _options;
    private readonly VsixScanner _scanner;
    private readonly GrammarExtractor _extractor;
    private readonly IReadOnlyList<IVsixSource> _sources;
    private readonly HttpClient? _ownsHttpClient;

    public TextMateBridge(TextMateBridgeOptions? options = null, HttpClient? httpClient = null, IEnumerable<IVsixSource>? additionalSources = null)
    {
        _options = options ?? new TextMateBridgeOptions();
        Directory.CreateDirectory(Path.Combine(_options.CacheDirectory, "vsix"));

        HttpClient http;
        if (httpClient != null)
        {
            http = httpClient;
        }
        else
        {
            http = new HttpClient { Timeout = TimeSpan.FromSeconds(_options.HttpTimeoutSeconds) };
            http.DefaultRequestHeaders.UserAgent.TryParseAdd(_options.UserAgent);
            _ownsHttpClient = http;
        }

        var sources = new List<IVsixSource> { new MarketplaceGateway(http), new OpenVsxGateway(http) };
        if (additionalSources != null)
        {
            sources.AddRange(additionalSources);
        }

        _sources = sources;
        _scanner = new VsixScanner(_options);
        _extractor = new GrammarExtractor();
        Registry = new GrammarRegistry();
    }

    public GrammarRegistry Registry { get; }

    /// <summary>
    /// Acquire a grammar extension on demand by "publisher.name@version" (version optional,
    /// defaults to latest). Sources are tried in order; the first success wins.
    /// </summary>
    public async Task<GrammarRegistryEntry[]> AcquireAsync(string publisherNameAtVersion, CancellationToken cancellationToken = default)
    {
        var (publisher, name, version) = ParseExtensionId(publisherNameAtVersion);
        var request = new VsixRequest(publisher, name, version, null);

        AcquiredVsix? acquired = null;
        var errors = new List<string>();
        foreach (var source in _sources)
        {
            try
            {
                acquired = await source.AcquireAsync(request, _options.CacheDirectory, cancellationToken).ConfigureAwait(false);
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add(source.SourceName + ": " + ex.Message);
            }
        }

        if (acquired == null)
        {
            throw new InvalidOperationException("All VSIX sources failed for " + publisherNameAtVersion + ": " + string.Join(" | ", errors));
        }

        return await IngestAsync(acquired, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Import a local VSIX file: scan, extract grammars, register with provenance.</summary>
    public Task<GrammarRegistryEntry[]> ImportVsixAsync(string vsixPath, CancellationToken cancellationToken = default)
    {
        var acquired = new LocalVsixImporter().Import(vsixPath, _options.CacheDirectory, cancellationToken);
        return IngestAsync(acquired, cancellationToken);
    }

    private async Task<GrammarRegistryEntry[]> IngestAsync(AcquiredVsix acquired, CancellationToken cancellationToken)
    {
        var report = await _scanner.ScanAsync(acquired.FilePath, cancellationToken).ConfigureAwait(false);
        if (!report.Accepted)
        {
            throw new VsixScanException(report);
        }

        var grammars = _extractor.Extract(acquired.FilePath, _options, cancellationToken);
        var provenance = new ProvenanceRecord
        {
            Publisher = acquired.Publisher,
            Name = acquired.Name,
            Version = acquired.Version,
            TargetPlatform = acquired.TargetPlatform,
            Sha256 = report.Sha256,
            License = report.License,
            LicenseFiles = report.LicenseFiles,
            MarketplaceUrl = acquired.SourceUrl,
            AcquiredUtc = DateTime.UtcNow,
            VsixCachePath = acquired.FilePath,
        };

        var entries = new List<GrammarRegistryEntry>();
        foreach (var g in grammars)
        {
            var entry = new GrammarRegistryEntry
            {
                Provenance = provenance,
                ScopeName = g.ScopeName,
                LanguageId = g.LanguageId,
                PathInVsix = g.PathInVsix,
                Grammar = g.Model,
                FileExtensions = g.FileExtensions,
                Aliases = g.Aliases,
                EmbeddedLanguages = g.EmbeddedLanguages,
                InjectTo = g.InjectTo,
            };
            Registry.Register(entry);
            entries.Add(entry);
        }

        return entries.ToArray();
    }

    private static (string Publisher, string Name, string? Version) ParseExtensionId(string publisherNameAtVersion)
    {
        var at = publisherNameAtVersion.LastIndexOf('@');
        var head = at > 0 ? publisherNameAtVersion[..at] : publisherNameAtVersion;
        var version = at > 0 ? publisherNameAtVersion[(at + 1)..] : null;
        var dot = head.IndexOf('.');
        if (dot <= 0 || dot == head.Length - 1)
        {
            throw new FormatException("Expected publisher.name[@version], got: " + publisherNameAtVersion);
        }

        return (head[..dot], head[(dot + 1)..], string.IsNullOrEmpty(version) ? null : version);
    }
}
