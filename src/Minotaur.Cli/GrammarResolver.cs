namespace Minotaur.Cli;

/// <summary>
/// Resolves a grammar name to its file path under the Grammars/ directory
/// (populated at build time by the DownloadLabyrinthGrammars target).
/// Generic over every grammar Minotaur-Grammars ships: Labyrinth target
/// grammars (Grammars/targets/&lt;dir&gt;/&lt;file&gt;), top-level grammars
/// (Grammars/&lt;file&gt;), and the parse-surface grammars (PowerFx,
/// Dataverse) downloaded alongside (Minotaur#315/#316).
/// </summary>
public static class GrammarResolver
{
    /// <summary>
    /// Maps well-known grammar names / ids to their repo-relative path under
    /// Minotaur-Grammars. The resolver also probes the Grammars/ directory
    /// directly so newly added grammars resolve without a code change when
    /// they are downloaded at build time (Minotaur#316).
    /// </summary>
    private static readonly Dictionary<string, string> KnownGrammarPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        ["develapp.powerfx"] = "targets/programming-languages/powerfx/PowerFx.grammar",
        ["powerfx"] = "targets/programming-languages/powerfx/PowerFx.grammar",
        ["PowerFx.grammar"] = "targets/programming-languages/powerfx/PowerFx.grammar",
        ["develapp.dataverse"] = "targets/data-config/dataverse/Dataverse.grammar",
        ["dataverse"] = "targets/data-config/dataverse/Dataverse.grammar",
        ["Dataverse.grammar"] = "targets/data-config/dataverse/Dataverse.grammar",
        ["develapp.yaml"] = "YAML.grammar",
        ["yaml"] = "YAML.grammar",
        ["YAML.grammar"] = "YAML.grammar",
        ["develapp.xml"] = "targets/programming-languages/xml/XML.grammar",
        ["xml"] = "targets/programming-languages/xml/XML.grammar",
        ["XML.grammar"] = "targets/programming-languages/xml/XML.grammar",
        ["develapp.csharp10"] = "targets/programming-languages/csharp10/CSharp10.grammar",
        ["csharp10"] = "targets/programming-languages/csharp10/CSharp10.grammar",
        ["CSharp10.grammar"] = "targets/programming-languages/csharp10/CSharp10.grammar",
        ["develapp.json"] = "targets/programming-languages/json/JSON.grammar",
        ["json"] = "targets/programming-languages/json/JSON.grammar",
        ["JSON.grammar"] = "targets/programming-languages/json/JSON.grammar",
    };

    /// <summary>
    /// Resolves a grammar name to its absolute file path. Accepts a grammar
    /// id (develapp.powerfx), a short name (powerfx, csharp10, yaml), or a
    /// grammar file name (PowerFx.grammar). Throws when the grammar cannot
    /// be resolved or the file is missing.
    /// </summary>
    public static string ResolvePath(string grammarsRoot, string grammarName)
    {
        if (string.IsNullOrWhiteSpace(grammarName))
        {
            throw new ArgumentException("Grammar name must not be empty.", nameof(grammarName));
        }

        // 1. Known-name map (ids, short names, file names).
        if (KnownGrammarPaths.TryGetValue(grammarName, out var relative))
        {
            var known = Path.Combine(grammarsRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(known))
            {
                return known;
            }
        }

        // 2. Direct probe: <root>/<name> as a file.
        var direct = Path.Combine(grammarsRoot, grammarName);
        if (File.Exists(direct))
        {
            return direct;
        }

        // 3. Recursive probe: find <name> or <name>.grammar anywhere under
        //    the root (covers newly downloaded grammars without a map entry).
        var fileName = grammarName.EndsWith(".grammar", StringComparison.OrdinalIgnoreCase)
            ? grammarName
            : grammarName + ".grammar";
        foreach (var candidate in Directory.EnumerateFiles(grammarsRoot, "*.grammar", SearchOption.AllDirectories))
        {
            if (string.Equals(Path.GetFileName(candidate), fileName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetFileName(candidate), grammarName, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        // 4. Last resort: match by directory name (e.g. "powerfx" matches
        //    .../programming-languages/powerfx/PowerFx.grammar).
        foreach (var candidate in Directory.EnumerateFiles(grammarsRoot, "*.grammar", SearchOption.AllDirectories))
        {
            var dirName = Path.GetFileName(Path.GetDirectoryName(candidate));
            if (string.Equals(dirName, grammarName, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            $"Grammar '{grammarName}' could not be resolved under '{grammarsRoot}'. " +
            "Ensure the grammar is downloaded at build time (SkipGrammarDownload=false).");
    }

    /// <summary>Lists all resolvable grammar names under the root.</summary>
    public static IReadOnlyList<string> ListAvailable(string grammarsRoot)
    {
        var names = new List<string>();
        foreach (var file in Directory.EnumerateFiles(grammarsRoot, "*.grammar", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            names.Add(Path.GetRelativePath(grammarsRoot, file).Replace(Path.DirectorySeparatorChar, '/'));
        }

        return names;
    }
}
