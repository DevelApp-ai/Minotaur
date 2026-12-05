using Minotaur.Cli;
using Minotaur.Labyrinth;
using Xunit;
using Xunit.Abstractions;

namespace Minotaur.Tests.Labyrinth;

/// <summary>
/// End-to-end pattern tests against the real target grammars from
/// Minotaur-Grammars (downloaded at build time), mirroring what
/// `labyrinth verify-corpus` does in Minotaur-Labyrinth CI. Covers the pattern
/// shapes that were failing in the Labyrinth corpus signal (Minotaur#278):
/// rust `::` call chains, json object literals, xml elements.
/// </summary>
public sealed class LabyrinthRealGrammarPatternTests
{
    private readonly ITestOutputHelper _output;

    public LabyrinthRealGrammarPatternTests(ITestOutputHelper output) => _output = output;

    private static (string Content, string Name) LoadTarget(string dirName)
    {
        var root = ScanHost.FindGrammarsRoot();
        var target = ScanHost.ResolveTarget(dirName);
        var path = ScanHost.GrammarFilePath(root, target);
        Assert.True(File.Exists(path), $"grammar file not found: {path}");
        return (File.ReadAllText(path), target.Directory);
    }

    private void AssertPatternMatches(string dirName, string pattern, string source, string fileName)
    {
        var (grammarContent, grammarName) = LoadTarget(dirName);

        using var parser = new LabyrinthPatternParser(grammarContent, grammarName);
        var ast = parser.ParsePattern(pattern);
        _output.WriteLine($"pattern AST: {string.Join(" | ", ast.Nodes.Select(n => $"{n.Kind}:{n.TokenType}:{n.Value}"))}");
        var matcher = new LabyrinthExpressionCompiler().Compile("real-grammar-pattern-tests", ast);

        var graph = ScanHost.BuildGraph(source, fileName, grammarContent, grammarName, out var nodes);
        _output.WriteLine($"nodes: {string.Join(" | ", nodes.Select(n => $"{n.NodeType}:{n.Name}#{n.Arguments.Count}"))}");

        var context = new LabyrinthMatchContext();
        var any = nodes.Any(n => matcher(n, context));
        Assert.True(any, $"pattern '{pattern}' did not match any materialized node in {dirName}");
    }

    [Fact]
    public void Rust2021_ColonColonNewChain_Matches()
    {
        AssertPatternMatches(
            "rust2021",
            "Command::new(\"sh\").arg(\"-c\").arg($CMD)",
            "fn main() { let c = Command::new(\"sh\").arg(\"-c\").arg(cmd); }",
            "vulnerable.rs");
    }

    [Fact]
    public void Json_ObjectLiteral_Matches()
    {
        AssertPatternMatches(
            "json",
            "{ \"api_key\": $SECRET }",
            "{ \"api_key\": \"hunter2\" }",
            "vulnerable.json");
    }


    private void AssertTaintRuleFinds(string dirName, LabyrinthRule rule, string source, string fileName)
    {
        var (grammarContent, grammarName) = LoadTarget(dirName);
        using var parser = new LabyrinthPatternParser(grammarContent, grammarName);
        var compiled = LabyrinthRuleCompiler.Compile(rule, parser);
        var matchers = new LabyrinthExpressionCompiler().CompileRule(compiled);
        var graph = ScanHost.BuildGraph(source, fileName, grammarContent, grammarName, out var nodes);
        _output.WriteLine($"nodes: {string.Join(" | ", nodes.Select(n => $"{n.NodeType}:{n.Name}#{n.Arguments.Count}"))}");
        var findings = new LabyrinthTaintEngine(matchers, graph).Analyze();
        _output.WriteLine($"findings: {string.Join(" | ", findings.Select(f => $"{f.RuleId}@{f.Sink?.NodeType}:{f.Sink?.Name}"))}");
        Assert.NotEmpty(findings);
    }

    private static LabyrinthRule TaintRule(string id, string[] sources, string[] sinks, (string Pattern, string From, string To)[]? propagators = null) =>
        new()
        {
            Id = id,
            Severity = "ERROR",
            Message = "test",
            Type = "taint",
            Sources = sources.Select(x => new LabyrinthPatternEntry { Pattern = x }).ToList(),
            Sinks = sinks.Select(x => new LabyrinthPatternEntry { Pattern = x }).ToList(),
            Propagators = propagators?.Select(p => new LabyrinthPropagatorEntry { Pattern = p.Pattern, From = p.From, To = p.To }).ToList(),
        };

    [Fact]
    public void Python311_PickleLoads_NestedIndexArg_Matches()
    {
        // Nested argument pattern (Minotaur#278): pickle.loads(request.args[$DATA])
        // matches the materialized loads(IndexAccess) call and binds $DATA.
        AssertPatternMatches(
            "python311",
            "pickle.loads(request.args[$DATA])",
            "import pickle\nfrom flask import request\n\ndef upload():\n    return pickle.loads(request.args[\"payload\"])\n",
            "vulnerable.py");
    }

    [Fact]
    public void Javascript_Xss_InnerHtml_ConcatFlow_Finds()
    {
        AssertTaintRuleFinds("javascript",
            TaintRule("xss",
                new[] { "req.query[$DATA]", "req.body[$DATA]", "location.hash" },
                new[] { "$EL.innerHTML = $HTML", "document.write($HTML)" },
                new[] { ("$HTML = $DATA", "$DATA", "$HTML"), ("$HTML = $PREFIX + $DATA", "$DATA", "$HTML") }),
            "function search(req, el) {\n    let data = req.query[\"q\"];\n    let html;\n    html = \"<div>\" + data + \"</div>\";\n    el.innerHTML = html;\n}\n",
            "vulnerable.js");
    }

    [Fact]
    public void Typescript_Xss_InnerHtml_ConcatFlow_Finds()
    {
        AssertTaintRuleFinds("typescript",
            TaintRule("xss",
                new[] { "req.query[$DATA]", "req.body[$DATA]" },
                new[] { "$EL.innerHTML = $HTML", "document.write($HTML)" },
                new[] { ("$HTML = $DATA", "$DATA", "$HTML"), ("$HTML = $PREFIX + $DATA", "$DATA", "$HTML") }),
            "function search(req: any, el: HTMLElement) {\n    const data = req.query[\"q\"];\n    let html: string;\n    html = \"<div>\" + data + \"</div>\";\n    el.innerHTML = html;\n}\n",
            "vulnerable.ts");
    }

    [Fact]
    public void Csharp10_Sql_CommandText_ConcatFlow_Finds()
    {
        AssertTaintRuleFinds("csharp10",
            TaintRule("sql",
                new[] { "Request.Query[$DATA]", "Request.Form[$DATA]", "Request.Params[$DATA]" },
                new[] { "$CMD.CommandText = $SQL", "$CMD.ExecuteReader($SQL)", "$CMD.ExecuteNonQuery($SQL)", "$CMD.ExecuteScalar($SQL)" },
                new[] { ("$SQL = $DATA", "$DATA", "$SQL"), ("$SQL = $PREFIX + $DATA", "$DATA", "$SQL"), ("$SQL = string.Format($FMT, $DATA)", "$DATA", "$SQL") }),
            "public class UserController\n{\n    public void GetUser()\n    {\n        string data;\n        data = Request.Query[\"id\"];\n        string sql;\n        sql = \"SELECT * FROM users WHERE id = \" + data;\n        cmd.CommandText = sql;\n        cmd.ExecuteNonQuery();\n    }\n}\n",
            "vulnerable.cs");
    }
}
