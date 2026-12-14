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
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Minotaur.TextMateBridge;
// Alias: inside namespace Minotaur.* the simple name "TextMateBridge" resolves to the
// Minotaur.TextMateBridge namespace member, not the facade class (CS0118).
using Bridge = Minotaur.TextMateBridge.TextMateBridge;

namespace Minotaur.Tests.TextMateBridge;

[TestClass]
public class TextMateBridgeTests
{
    private readonly List<string> _tempDirs = new();

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var dir in _tempDirs)
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
            catch (IOException)
            {
                // best effort cleanup
            }
        }

        _tempDirs.Clear();
    }

    private string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tmb-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }

    private const string PackageJsonWithLicense = """
        {
          "name": "testlang-ext",
          "publisher": "acme",
          "version": "2.0.0",
          "license": "MIT",
          "contributes": {
            "languages": [ { "id": "testlang", "extensions": [".tl"], "aliases": ["TestLang"] } ],
            "grammars": [ { "language": "testlang", "scopeName": "source.testlang", "path": "./syntaxes/testlang.tmLanguage.json" } ]
          }
        }
        """;

    private const string PackageJsonNoLicense = """
        {
          "name": "testlang-ext",
          "publisher": "acme",
          "version": "2.0.0",
          "contributes": {
            "languages": [ { "id": "testlang", "extensions": [".tl"], "aliases": ["TestLang"] } ],
            "grammars": [ { "language": "testlang", "scopeName": "source.testlang", "path": "./syntaxes/testlang.tmLanguage.json" } ]
          }
        }
        """;

    private const string GrammarJson = """
        {
          "scopeName": "source.testlang",
          "patterns": [ { "match": "if|else", "name": "keyword.control.testlang" } ]
        }
        """;

    private const string PackageJsonPlist = """
        {
          "name": "plistlang-ext",
          "publisher": "acme",
          "version": "1.0.0",
          "license": "Apache-2.0",
          "contributes": {
            "languages": [ { "id": "plistlang", "extensions": [".pl"] } ],
            "grammars": [ { "language": "plistlang", "scopeName": "source.plistlang", "path": "./syntaxes/plistlang.tmLanguage" } ]
          }
        }
        """;

    private const string GrammarPlist = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>scopeName</key>
          <string>source.plistlang</string>
          <key>patterns</key>
          <array>
            <dict>
              <key>match</key>
              <string>if|else</string>
              <key>name</key>
              <string>keyword.control.plistlang</string>
            </dict>
          </array>
        </dict>
        </plist>
        """;

    private const string MarketplaceQueryJson = """
        {
          "results": [
            {
              "extensions": [
                {
                  "extensionName": "testlang-ext",
                  "versions": [
                    { "version": "1.0.0", "files": [ { "assetType": "Microsoft.VisualStudio.Services.VSIXPackage", "source": "https://acme.gallery.vsassets.io/asset/1.0.0" } ] },
                    { "version": "2.0.0", "files": [ { "assetType": "Microsoft.VisualStudio.Services.VSIXPackage", "source": "https://acme.gallery.vsassets.io/asset/2.0.0" } ] }
                  ]
                }
              ]
            }
          ]
        }
        """;

    private const string OpenVsxMetadataJson = """
        {
          "version": "3.1.0",
          "files": { "download": "https://open-vsx.org/api/acme/testlang-ext/3.1.0/file/testlang-ext-3.1.0.vsix" }
        }
        """;

    private static byte[] BuildVsix(string packageJson, string grammarEntryName, string grammarContent, bool withLicenseFile)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "extension/package.json", packageJson);
            WriteEntry(archive, grammarEntryName, grammarContent);
            if (withLicenseFile)
            {
                WriteEntry(archive, "extension/LICENSE", "MIT License. Copyright (c) Acme.");
            }
        }

        return ms.ToArray();
    }

    private static byte[] BuildTestVsix(bool withLicense) =>
        BuildVsix(
            withLicense ? PackageJsonWithLicense : PackageJsonNoLicense,
            "extension/syntaxes/testlang.tmLanguage.json",
            GrammarJson,
            withLicenseFile: false);

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(_responder(request));
        }
    }

    [TestMethod]
    public async Task ImportVsix_RegistersGrammarWithProvenance()
    {
        var cacheDir = NewTempDir();
        var vsixBytes = BuildTestVsix(withLicense: true);
        var vsixPath = Path.Combine(cacheDir, "testlang-ext-2.0.0.vsix");
        await File.WriteAllBytesAsync(vsixPath, vsixBytes);

        var bridge = new Bridge(new TextMateBridgeOptions { CacheDirectory = NewTempDir() });
        var entries = await bridge.ImportVsixAsync(vsixPath);

        Assert.AreEqual(1, entries.Length);
        var entry = entries[0];
        Assert.AreEqual("source.testlang", entry.ScopeName);
        Assert.AreEqual("testlang", entry.LanguageId);
        Assert.AreEqual("MIT", entry.Provenance.License);
        Assert.AreEqual("2.0.0", entry.Provenance.Version);
        var expectedSha = Convert.ToHexString(SHA256.HashData(vsixBytes)).ToLowerInvariant();
        Assert.AreEqual(expectedSha, entry.Provenance.Sha256);
        Assert.IsTrue(entry.Provenance.LicenseContextLine.Contains("acme.testlang-ext@2.0.0"));

        Assert.IsTrue(bridge.Registry.TryGetByScopeName("source.testlang", out var byScope));
        Assert.AreSame(entry, byScope);
        Assert.IsTrue(bridge.Registry.TryGetByLanguageId("testlang", out _));
        Assert.IsTrue(bridge.Registry.TryGetByExtension(".tl", out _));
        Assert.IsTrue(bridge.Registry.TryGetByExtension("tl", out _));
        Assert.AreEqual(1, bridge.Registry.Entries.Count);

        // content-addressed cache copy exists
        var cacheRoot = bridgeRegistryCacheRoot(bridge);
        Assert.IsTrue(File.Exists(Path.Combine(cacheRoot, "vsix", expectedSha + ".vsix")));
    }

    private static string bridgeRegistryCacheRoot(Bridge bridge)
    {
        // cache root is the options cache dir; recover via provenance of any entry
        var any = bridge.Registry.Entries.First();
        return Path.GetDirectoryName(any.Provenance.VsixCachePath)!.Replace(Path.Combine("vsix"), string.Empty).TrimEnd(Path.DirectorySeparatorChar);
    }

    [TestMethod]
    public async Task ImportVsix_WithoutLicense_IsRejectedDenyByDefault()
    {
        var cacheDir = NewTempDir();
        var vsixBytes = BuildTestVsix(withLicense: false);
        var vsixPath = Path.Combine(cacheDir, "nolicense.vsix");
        await File.WriteAllBytesAsync(vsixPath, vsixBytes);

        var bridge = new Bridge(new TextMateBridgeOptions { CacheDirectory = NewTempDir() });
        var ex = await Assert.ThrowsExceptionAsync<VsixScanException>(() => bridge.ImportVsixAsync(vsixPath));
        Assert.IsTrue(ex.Message.Contains("license", StringComparison.OrdinalIgnoreCase));
        Assert.AreEqual(0, bridge.Registry.Entries.Count);
    }

    [TestMethod]
    public async Task ImportVsix_OverMaxEntries_IsRejected()
    {
        var cacheDir = NewTempDir();
        var vsixBytes = BuildTestVsix(withLicense: true);
        var vsixPath = Path.Combine(cacheDir, "bomb.vsix");
        await File.WriteAllBytesAsync(vsixPath, vsixBytes);

        var options = new TextMateBridgeOptions { CacheDirectory = NewTempDir(), MaxEntries = 1 };
        var bridge = new Bridge(options);
        var ex = await Assert.ThrowsExceptionAsync<VsixScanException>(() => bridge.ImportVsixAsync(vsixPath));
        Assert.IsTrue(ex.Message.Contains("MaxEntries"));
    }

    [TestMethod]
    public async Task Acquire_Marketplace_ResolvesLatestVersionAndCachesContentAddressed()
    {
        var cacheDir = NewTempDir();
        var vsixBytes = BuildTestVsix(withLicense: true);
        var handler = new StubHttpHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("extensionquery", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(MarketplaceQueryJson, Encoding.UTF8, "application/json") };
            }

            if (url.Contains("gallery.vsassets.io/asset/2.0.0", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(vsixBytes) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var bridge = new Bridge(new TextMateBridgeOptions { CacheDirectory = cacheDir }, new HttpClient(handler));
        var entries = await bridge.AcquireAsync("acme.testlang-ext");

        Assert.AreEqual(1, entries.Length);
        Assert.AreEqual("2.0.0", entries[0].Provenance.Version);
        Assert.IsTrue(entries[0].Provenance.MarketplaceUrl.Contains("gallery.vsassets.io", StringComparison.Ordinal));
        var expectedSha = Convert.ToHexString(SHA256.HashData(vsixBytes)).ToLowerInvariant();
        Assert.IsTrue(File.Exists(Path.Combine(cacheDir, "vsix", expectedSha + ".vsix")));
        Assert.IsTrue(bridge.Registry.TryGetByScopeName("source.testlang", out _));
    }

    [TestMethod]
    public async Task Acquire_OpenVsxFallback_WhenMarketplaceFails()
    {
        var cacheDir = NewTempDir();
        var vsixBytes = BuildTestVsix(withLicense: true);
        var handler = new StubHttpHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("extensionquery", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            if (url == "https://open-vsx.org/api/acme/testlang-ext")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(OpenVsxMetadataJson, Encoding.UTF8, "application/json") };
            }

            if (url.Contains("open-vsx.org/api/acme/testlang-ext/3.1.0/file/", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(vsixBytes) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var bridge = new Bridge(new TextMateBridgeOptions { CacheDirectory = cacheDir }, new HttpClient(handler));
        var entries = await bridge.AcquireAsync("acme.testlang-ext");

        Assert.AreEqual(1, entries.Length);
        Assert.AreEqual("3.1.0", entries[0].Provenance.Version);
        Assert.IsTrue(entries[0].Provenance.MarketplaceUrl.Contains("open-vsx.org", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ImportVsix_LegacyPlistGrammar_ParsesToModel()
    {
        var cacheDir = NewTempDir();
        var vsixBytes = BuildVsix(
            PackageJsonPlist,
            "extension/syntaxes/plistlang.tmLanguage",
            GrammarPlist,
            withLicenseFile: false);
        var vsixPath = Path.Combine(cacheDir, "plistlang-ext-1.0.0.vsix");
        await File.WriteAllBytesAsync(vsixPath, vsixBytes);

        var bridge = new Bridge(new TextMateBridgeOptions { CacheDirectory = NewTempDir() });
        var entries = await bridge.ImportVsixAsync(vsixPath);

        Assert.AreEqual(1, entries.Length);
        Assert.AreEqual("source.plistlang", entries[0].ScopeName);
        Assert.AreEqual(GrammarSourceFormat.Plist, entries[0].Grammar.Format);
        Assert.IsTrue(entries[0].Grammar.Root.ContainsKey("patterns"));
        Assert.AreEqual("Apache-2.0", entries[0].Provenance.License);
        Assert.IsTrue(bridge.Registry.TryGetByExtension(".pl", out _));
    }

    [TestMethod]
    public async Task Acquire_AllSourcesFail_ThrowsWithSourceErrors()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var bridge = new Bridge(new TextMateBridgeOptions { CacheDirectory = NewTempDir() }, new HttpClient(handler));
        var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => bridge.AcquireAsync("acme.missing-ext"));
        StringAssert.Contains(ex.Message, "vscode-marketplace");
        StringAssert.Contains(ex.Message, "open-vsx");
    }
}
