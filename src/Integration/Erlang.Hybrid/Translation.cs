using Erlang.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Erlang.Hybrid;

internal static class Translation
{
    public static string Generate(Island block, SemanticModel model)
    {
        var scope = new Dictionary<string, string>();
        var initializers = new List<string>();
        foreach (var (name, position) in block.Captures)
        {
            var symbol = model.LookupSymbols(block.Start, name: name).FirstOrDefault();
            var type = symbol switch
            {
                ILocalSymbol local => local.Type,
                IParameterSymbol parameter => parameter.Type,
                IFieldSymbol field => field.Type,
                IPropertySymbol property => property.Type,
                _ => null
            };
            if (type == null && symbol is not IMethodSymbol)
                throw new CompileException("ERLI002", $"Unknown C# capture @{name}.", position);
            scope.Add("_" + name, "@" + name);

            // Resolve the actual overload after earlier inline expressions have been lowered.
            string value = $"global::Erlang.InlineMailbox.Capture(@{name})";
            initializers.Add($"new global::Erlang.Compiler.Expr.Match(new global::Erlang.Pattern.Variable(\"_{name}\"), new global::Erlang.Compiler.Expr.Literal({value}))");
        }

        try
        {
            var expression = new Parser("begin " + block.Text + "\nend").ParseExpression();
            if (block.Context == null)
            {
                try
                {
                    return new NativeEmitter(scope).Emit(expression);
                }
                catch (NotSupportedException) when (model.LookupSymbols(block.Start, name: "erlangProcess").Any() && model.Compilation.GetTypeByMetadataName("Erlang.ProcessRuntime") != null)
                {
                    // An existing hybrid process can handle operations outside the native subset.
                }
            }
            var validation = new Expr.Sequence([.. scope.Keys.Select(k => new Expr.Match(new Pattern.Variable(k), new Expr.Literal(Term.I(0)))), expression]);
            Semantics.Validate(validation);
            initializers.Add(CodeGeneration.ExpressionCode(expression));
            var ast = $"new global::Erlang.Compiler.Expr.Sequence(new global::Erlang.Compiler.Expr[] {{ {string.Join(", ", initializers)} }})";

            return DebugSites.Runtime(ast, block, model);
        }
        catch (CompileException e)
        {
            throw new CompileException(e.Code, e.Message, block.Body + Math.Clamp(e.Offset - 6, 0, block.Text.Length));
        }
        catch (NotSupportedException e)
        {
            throw new CompileException("ERLI003", e.Message, block.Body);
        }
    }
}
