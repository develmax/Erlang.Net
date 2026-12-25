using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text;

namespace Erlang.Hybrid;

internal static class DebugSites
{
    internal static string Runtime(string ast, Island block, SemanticModel model)
    {
        string context = block.Context ?? "erlangProcess";
        const string execution = "global::Erlang.Compiler.Execution";
        var tree = model.SyntaxTree;
        var options = (CSharpParseOptions)tree.Options;
        if (!options.PreprocessorSymbolNames.Contains("DEBUG"))
            return $"await {execution}.EvaluateAsync({ast}, {context})";

        // Read call metadata from the emitted AST, without matching text inside user literals.
        var calls = SyntaxFactory.ParseExpression(ast).DescendantNodesAndSelf()
            .OfType<ObjectCreationExpressionSyntax>()
            .Where(node => node.Type.ToString() == "global::Erlang.Compiler.Expr.Call" && node.Initializer != null)
            .SelectMany(node => node.Initializer!.Expressions.OfType<AssignmentExpressionSyntax>())
            .Where(assignment => assignment.Left.ToString() == "SourceLine")
            .Select(assignment => int.TryParse(assignment.Right.ToString(), out var value) ? value : 0)
            .Where(line => line > 0).Distinct().Order().ToArray();
        if (calls.Length == 0)
            return $"await {execution}.EvaluateAsync({ast}, {context})";

        int first = tree.GetText().Lines.GetLinePosition(block.Body).Line;
        int reset = tree.GetText().Lines.GetLinePosition(block.Start).Line + 1;
        var result = new StringBuilder($"await {execution}.EvaluateDebugAsync({ast}, {context}, static (__erlLine, __erlBindings) => {{\n#line hidden\nswitch (__erlLine) {{\n");
        foreach (int line in calls)
        {
            result.Append($"case {line}:\n#line {first + line} \"{tree.FilePath}\"\n");
            result.Append("global::System.GC.KeepAlive(__erlBindings);\n#line hidden\nbreak;\n");
        }
        result.Append($"}}\n#line {reset} \"{tree.FilePath}\"\n}})");

        return result.ToString();
    }
}
