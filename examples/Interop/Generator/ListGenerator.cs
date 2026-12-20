using Erlang.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Text;

[Generator]
public sealed class ListGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Unsupported = new(
        "PURE001",
        "Invalid Pure module",
        "{0}",
        "Pure",
        DiagnosticSeverity.Error,
        true
    );

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var files = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(".erl", StringComparison.OrdinalIgnoreCase))
            .Select((file, token) => (file.Path, Source: file.GetText(token)?.ToString() ?? ""));
        var indexing = context.AnalyzerConfigOptionsProvider.Select((options, _) =>
            options.GlobalOptions.TryGetValue("build_property.PureIndexJoins", out var value) &&
            bool.TryParse(value, out var enabled) ? enabled : (bool?)null);
        context.RegisterSourceOutput(
            files.Combine(context.CompilationProvider).Combine(indexing),
            (output, pair) =>
        {
            var ((file, compilation), indexJoins) = pair;
            Parser? parser = null;
            var current = "";
            try
            {
                parser = new Parser(file.Source);
                var module = parser.ParseModule();
                var name = Pascal(module.Name);
                var type = compilation.GetTypeByMetadataName(name)
                    ?? throw new NotSupportedException($"Declare public static partial class {name}");
                var code = new StringBuilder($"public static partial class {name} {{\n");
                code.AppendLine("private static bool __Same<T>(T a, T b) => global::System.Collections.Generic.EqualityComparer<T>.Default.Equals(a, b);");
                code.AppendLine("""
                    private static bool __Guard(global::System.Func<bool> evaluate)
                    {
                        try { return evaluate(); }
                        catch (global::System.ArithmeticException) { return false; }
                    }
                    """);
                var methods = new Dictionary<(string, int), IMethodSymbol>();
                foreach (var function in module.DeclaredFunctions)
                {
                    current = $"{module.Name}:{function.Name}/{function.Arity} ";
                    var method = type.GetMembers(Pascal(function.Name)).OfType<IMethodSymbol>()
                        .SingleOrDefault(m => m.IsPartialDefinition && m.Parameters.Length == function.Arity);
                    var access = module.DeclaredExports.Contains((function.Name, function.Arity))
                        ? Accessibility.Public : Accessibility.Private;
                    if (method is null || !method.IsStatic || method.DeclaredAccessibility != access ||
                        method.Parameters.Any(p => p.RefKind != RefKind.None || p.Name.StartsWith("__", StringComparison.Ordinal)))
                        throw new NotSupportedException($"Expected a {access} static partial method with ordinary parameters");
                    methods.Add((function.Name, function.Arity), method);
                }
                code.AppendLine(JoinPolicy.Source(indexJoins));
                foreach (var function in module.DeclaredFunctions)
                {
                    current = $"{module.Name}:{function.Name}/{function.Arity} ";
                    var method = methods[(function.Name, function.Arity)];
                    code.AppendLine(new ListLowering(indexJoins).Emit(function, method, methods));
                }
                output.AddSource(name + ".g.cs", code.AppendLine("}").ToString());
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                var text = Microsoft.CodeAnalysis.Text.SourceText.From(file.Source);
                var offset = Math.Clamp(parser?.EndOffset ?? 0, 0, text.Length);
                var span = new Microsoft.CodeAnalysis.Text.TextSpan(offset, 0);
                var location = Location.Create(file.Path, span, text.Lines.GetLinePositionSpan(span));
                output.ReportDiagnostic(Diagnostic.Create(Unsupported, location, current + error.Message));
            }
        }
        );
    }

    internal static string Pascal(string atom)
    {
        var name = string.Concat(atom.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
        if (!SyntaxFacts.IsValidIdentifier(name))
            throw new NotSupportedException($"Invalid name {atom}");

        return name;
    }
}
