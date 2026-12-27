using System.Text.Json;
using Erlang.Net.Editing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Erlang.LanguageServer;

internal static class MixedRequests
{
    private static readonly Lazy<CSharpCompilation> Base = new(() =>
    {
        var assemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(f => Path.GetFileName(f).StartsWith("System.", StringComparison.Ordinal))
            .Select(f => MetadataReference.CreateFromFile(f));

        return CSharpCompilation.Create("Mixed", references: assemblies).AddSyntaxTrees(CSharpSyntaxTree.ParseText(
            "global using System; global using System.Collections.Generic; global using System.Linq; global using System.Threading.Tasks;"));
    });

    private static IEnumerable<Hint> Functions(string module) => module.Length == 0
        ? Catalog.Modules.Select(name => new Hint(name, "Module", "OTP module"))
        : Catalog.For(module).GroupBy(entry => entry.Name).Select(g =>
            new Hint(g.Key, "Function", string.Join("\n", g.Select(e => e.Signature + " — " + e.Documentation))));

    internal static Hint[] Complete(JsonElement request)
    {
        string body = request.GetProperty("body").GetString()!;
        int cursor = request.GetProperty("cursor").GetInt32();
        if (cursor >= 0 && !MixedSymbols.NeedsModel(body, cursor))
            return MixedSymbols.Guest(body, cursor, Functions).ToArray();

        string text = request.GetProperty("text").GetString()!;
        if (text.Length > 1024 * 1024) return [];
        int position = request.GetProperty("position").GetInt32();
        var tree = CSharpSyntaxTree.ParseText(text);
        var compilation = Base.Value.AddSyntaxTrees(tree);
        if (request.TryGetProperty("siblings", out var files))
        {
            foreach (var file in files.EnumerateArray().Take(24))
                compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(file.GetString()!));
        }
        var model = compilation.GetSemanticModel(tree);

        if (cursor < 0 && request.TryGetProperty("hover", out var hover) && hover.GetBoolean())
            return MixedSymbols.Hover(model, position, CancellationToken.None);

        return MixedSymbols.Query(
            model,
            position,
            body,
            cursor,
            CancellationToken.None
        ).ToArray();
    }
}
