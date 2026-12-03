/*
 * This file is part of Minotaur.
 * 
 * Minotaur is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Affero General Public License as published
 * by the Free Software Foundation, either version 3 of the License, or
 * any later version.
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
using System.Reflection;

namespace Minotaur.Readers;

/// <summary>
/// Routes a file to the text adapter that claims it and reads it as text
/// (Minotaur issue #296). Resolution order:
/// <list type="number">
/// <item>Extension: the registered adapter claiming the extension
/// (built-in: <c>.docx</c>, <c>.xlsx</c>, <c>.pptx</c>; a registered plugin
/// with the same extension replaces the built-in adapter).</item>
/// <item>Content sniff for unknown extensions: ZIP containers whose
/// <c>[Content_Types].xml</c> declares the Word/Excel/PowerPoint OOXML
/// content types route to the matching built-in adapter, so a renamed
/// document still reads; other ZIP containers and PDFs fail with a clear
/// message instead of scanning compressed bytes as text.</item>
/// <item>The UTF-8 fallback (<see cref="Utf8TextAdapter"/>): every file no
/// adapter claims and that does not sniff as a binary container reads as
/// plain UTF-8 text, exactly like the pipeline always has — no change for
/// any existing text workflow.</item>
/// </list>
/// Adapters are plugins: register programmatically with
/// <see cref="RegisterAdapter"/> or drop adapter assemblies into a plugin
/// directory and call <see cref="LoadPluginsFromDirectory"/> (the same
/// runtime-pluggable idiom as the Minotaur language plugins).
/// </summary>
public sealed class TextSourceAdapterManager
{
    private const int SniffLength = 8192;

    private readonly Dictionary<string, ITextSourceAdapter> _adaptersById;
    private readonly Dictionary<string, ITextSourceAdapter> _adaptersByExtension;

    /// <summary>
    /// Initializes the manager with the built-in adapters registered: the
    /// UTF-8 fallback plus the OOXML document adapters.
    /// </summary>
    public TextSourceAdapterManager()
    {
        _adaptersById = new Dictionary<string, ITextSourceAdapter>(StringComparer.OrdinalIgnoreCase);
        _adaptersByExtension = new Dictionary<string, ITextSourceAdapter>(StringComparer.OrdinalIgnoreCase);
        RegisterAdapter(new Utf8TextAdapter());
        RegisterAdapter(new DocxTextAdapter());
        RegisterAdapter(new XlsxTextAdapter());
        RegisterAdapter(new PptxTextAdapter());
    }

    /// <summary>All registered adapters by adapter id.</summary>
    public IReadOnlyDictionary<string, ITextSourceAdapter> RegisteredAdapters => _adaptersById;

    /// <summary>The registered adapter with the given id, or null.</summary>
    public ITextSourceAdapter? GetAdapter(string adapterId)
        => _adaptersById.TryGetValue(adapterId, out var adapter) ? adapter : null;

    /// <summary>
    /// Registers (or, by adapter id, replaces) an adapter. A later
    /// registration claiming the same extension wins over earlier ones, so
    /// plugins replace built-in adapters for the formats they own.
    /// </summary>
    public void RegisterAdapter(ITextSourceAdapter adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        _adaptersById[adapter.AdapterId] = adapter;
        RebuildExtensionMap();
    }

    /// <summary>
    /// Discovers and registers adapters from plugin assemblies (*.dll in the
    /// directory, top level only): every public concrete
    /// <see cref="ITextSourceAdapter"/> implementation is instantiated and
    /// registered. Loading is resilient — a broken assembly is reported to
    /// the console and skipped, like the language plugin loader.
    /// </summary>
    public void LoadPluginsFromDirectory(string pluginDirectory)
    {
        if (!Directory.Exists(pluginDirectory))
        {
            return;
        }

        foreach (var assemblyPath in Directory.GetFiles(pluginDirectory, "*.dll", SearchOption.TopDirectoryOnly)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            LoadPluginsFromAssembly(assemblyPath);
        }
    }

    /// <summary>Loads adapters from one plugin assembly (resilient, like the language plugin loader).</summary>
    public void LoadPluginsFromAssembly(string assemblyPath)
    {
        try
        {
            var assembly = Assembly.LoadFrom(assemblyPath);
            var adapterTypes = assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && typeof(ITextSourceAdapter).IsAssignableFrom(t));

            foreach (var adapterType in adapterTypes)
            {
                if (Activator.CreateInstance(adapterType) is ITextSourceAdapter adapter)
                {
                    RegisterAdapter(adapter);
                }
            }
        }
        catch (Exception ex) when (Note(ex, $"plugin assembly {assemblyPath}"))
        {
            // Plugin loading must be resilient: report and skip, never fail the scan.
        }
    }

    /// <summary>
    /// Reads a file as text via the adapter that claims it. Throws
    /// <see cref="TextSourceReadException"/> with a user-presentable message
    /// when no adapter can read the file (binary container without an
    /// adapter, corrupt claimed format).
    /// </summary>
    public TextDocument Read(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("file not found", filePath);
        }

        var adapter = ResolveAdapter(filePath);
        try
        {
            return adapter.Read(filePath);
        }
        catch (TextSourceReadException)
        {
            throw;
        }
        catch (Exception ex) when (Note(ex, $"adapter {adapter.AdapterId} reading {filePath}"))
        {
            throw new TextSourceReadException(
                $"adapter '{adapter.AdapterId}' could not read '{filePath}': {ex.Message}", ex);
        }
    }

    private ITextSourceAdapter ResolveAdapter(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        if (extension.Length > 0 && _adaptersByExtension.TryGetValue(extension, out var byExtension))
        {
            return byExtension;
        }

        // Unknown extension: sniff the content before falling back to UTF-8,
        // so renamed documents still read and binary containers fail with a
        // clear message instead of becoming replacement-character noise.
        byte[] head;
        using (var stream = File.OpenRead(filePath))
        {
            head = new byte[SniffLength];
            var read = 0;
            while (read < head.Length)
            {
                var chunk = stream.Read(head, read, head.Length - read);
                if (chunk <= 0)
                {
                    break;
                }

                read += chunk;
            }

            Array.Resize(ref head, read);
        }

        if (IsZip(head))
        {
            return ResolveZipContainer(filePath);
        }

        if (head.Length >= 4 && head[0] == 0x25 && head[1] == 0x50 && head[2] == 0x44 && head[3] == 0x46)
        {
            throw new TextSourceReadException(
                "PDF text extraction is not available yet (Minotaur issue #296 phase 2: a PDF " +
                "adapter plugs in without engine changes once the extraction dependency is decided)");
        }

        if (Array.IndexOf(head, (byte)0) >= 0)
        {
            throw new TextSourceReadException(
                "binary file and no text adapter is registered for its format; register an " +
                "adapter plugin or scan a supported format (.docx/.xlsx/.pptx or text)");
        }

        return _adaptersById[Utf8TextAdapter.AdapterIdValue];
    }

    private ITextSourceAdapter ResolveZipContainer(string filePath)
    {
        using var package = ZipFile.OpenRead(filePath);
        var contentTypes = OpenXml.ReadEntryText(package, "[Content_Types].xml");
        if (contentTypes is null)
        {
            throw new TextSourceReadException(
                "ZIP container without a [Content_Types].xml part; no text adapter is registered for it");
        }

        if (contentTypes.Contains("wordprocessingml", StringComparison.Ordinal))
        {
            return SniffedAdapter(".docx", DocxTextAdapter.AdapterIdValue);
        }

        if (contentTypes.Contains("spreadsheetml", StringComparison.Ordinal))
        {
            return SniffedAdapter(".xlsx", XlsxTextAdapter.AdapterIdValue);
        }

        if (contentTypes.Contains("presentationml", StringComparison.Ordinal))
        {
            return SniffedAdapter(".pptx", PptxTextAdapter.AdapterIdValue);
        }

        throw new TextSourceReadException(
            "ZIP container that no text adapter is registered for (not an Office document)");
    }

    /// <summary>
    /// The adapter for a content-sniffed OOXML flavor: the adapter claiming
    /// the canonical extension (a registered plugin wins over the built-in)
    /// with the built-in as fallback.
    /// </summary>
    private ITextSourceAdapter SniffedAdapter(string canonicalExtension, string builtInAdapterId)
        => _adaptersByExtension.TryGetValue(canonicalExtension, out var adapter)
            ? adapter
            : _adaptersById[builtInAdapterId];

    private void RebuildExtensionMap()
    {
        _adaptersByExtension.Clear();
        foreach (var adapter in _adaptersById.Values)
        {
            foreach (var extension in adapter.SupportedExtensions)
            {
                var key = extension.StartsWith('.') ? extension : "." + extension;
                _adaptersByExtension[key] = adapter;
            }
        }
    }

    private static bool IsZip(byte[] head)
        => head.Length >= 4 && head[0] == 0x50 && head[1] == 0x4B
            && ((head[2] == 0x03 && head[3] == 0x04)
                || (head[2] == 0x05 && head[3] == 0x06)
                || (head[2] == 0x07 && head[3] == 0x08));

    /// <summary>
    /// True-returning exception filter used by the resilient catch blocks so
    /// swallowed failures are visible on stderr and CodeQL does not flag the
    /// catches (bare catch-all without a filter does).
    /// </summary>
    private static bool Note(Exception ex, string context)
    {
        Console.Error.WriteLine($"minotaur readers: warning: {context}: {ex.Message}");
        return true;
    }
}
