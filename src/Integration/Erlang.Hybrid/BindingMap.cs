using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Erlang.Hybrid;

internal static class BindingMap
{
    public static void Save(
        string file,
        SemanticModel model,
        string source,
        Island[] blocks
    )
    {
        var symbols = new Dictionary<ISymbol, List<int>>(SymbolEqualityComparer.Default);
        foreach (var block in blocks)
        {
            foreach (var capture in block.Uses)
            {
                var symbol = model.LookupSymbols(block.Start, name: capture.Name).FirstOrDefault();
                if (symbol is not ILocalSymbol || symbol.Locations[0].SourceTree != model.SyntaxTree)
                    continue;
                if (!symbols.TryGetValue(symbol, out var positions))
                    symbols.Add(symbol, positions = [symbol.Locations[0].SourceSpan.Start]);
                positions.Add(capture.Start + 1);
            }
        }
        foreach (var id in model.SyntaxTree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (model.GetSymbolInfo(id).Symbol is { } symbol && symbols.TryGetValue(symbol, out var positions))
                positions.Add(id.Identifier.SpanStart);
        }
        var map = new
        {
            source = model.SyntaxTree.FilePath,
            digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source))),
            locals = symbols.Select(pair => new { name = pair.Key.Name, offsets = pair.Value.Distinct().ToArray() })
        };
        var json = JsonSerializer.Serialize(map);
        if (!File.Exists(file) || File.ReadAllText(file) != json)
            File.WriteAllText(file, json);
    }
}
