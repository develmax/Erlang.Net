using Erlang.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Erlang.Hybrid;

[Generator]
public sealed class InlineGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Invalid = new(
        "ERLI004",
        "Invalid inline method",
        "{0}",
        "Erlang",
        DiagnosticSeverity.Error,
        true
    );

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterPostInitializationOutput(output => output.AddSource(
            "Inline.g.cs",
            """
            namespace Erlang
            {
                [global::System.AttributeUsage(global::System.AttributeTargets.Method)]
                internal sealed class ErlangAttribute : global::System.Attribute
                {
                    public ErlangAttribute(string expression) { }
                }

                internal static class Inline
                {
                    public static global::System.Collections.Generic.List<TResult> Collect<T, TResult>(
                        global::System.Collections.Generic.IEnumerable<T> source, global::System.Func<T, bool> include, global::System.Func<T, TResult> project)
                    {
                        var result = new global::System.Collections.Generic.List<TResult>();
                        foreach (var item in source)
                            if (include(item))
                                result.Add(project(item));
                        return result;
                    }

                    public static TResult Sum<T, TResult>(
                        global::System.Collections.Generic.IEnumerable<T> source, global::System.Func<T, bool> include, global::System.Func<T, TResult> project)
                        where TResult : global::System.Numerics.INumber<TResult>
                    {
                        var total = TResult.Zero;
                        foreach (var item in source)
                            if (include(item))
                                total = checked(total + project(item));
                        return total;
                    }

                    public static bool Guard(global::System.Func<bool> test)
                    {
                        try { return test(); }
                        catch (global::System.ArithmeticException) { return false; }
                    }

                    public static bool Same<T>(T left, T right) => global::System.Collections.Generic.EqualityComparer<T>.Default.Equals(left, right);
                    public static TResult Let<T, TResult>(T value, global::System.Func<T, TResult> body) => body(value);
                }
            }
            """
        ));
        context.RegisterSourceOutput(
            context.CompilationProvider.Select(static (c, _) =>
            c.GetTypeByMetadataName("Erlang.ProcessRuntime") != null),
            static (output, enabled) =>
        {
            if (enabled)
                output.AddSource(
                    "Mailbox.g.cs",
                    """
                    namespace Erlang;

                    internal static class InlineMailbox
                    {
                        public static Term Capture(Term value) => value;
                        public static Term Capture(int value) => Term.I(value);
                        public static Term Capture(long value) => Term.I(value);
                        public static Term Capture(string value) => Term.String(value);
                        public static Term Capture(bool value) => Term.A(value ? "true" : "false");
                        public static Term Capture<T>(global::System.Collections.Generic.IEnumerable<T> values) where T : Term
                            => Term.List(global::System.Linq.Enumerable.ToArray<Term>(values));
                        public static Term Capture(global::System.Collections.Generic.IEnumerable<int> values)
                            => Term.List(global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(values, n => (Term)Term.I(n))));

                        public static void Send(this ProcessRuntime runtime, ProcessHandle process, (string Tag, string Text) message)
                            => runtime.Send(process.Pid, Term.Tuple(Term.A(message.Tag), Term.String(message.Text)));

                        public static void Send(this ProcessRuntime runtime, ProcessHandle process, string tag)
                            => runtime.Send(process.Pid, Term.Tuple(Term.A(tag)));
                    }
                    """
                );
        }
        );
        var methods = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Erlang.ErlangAttribute",
            static (node, _) => node is MethodDeclarationSyntax,
            static (target, _) => ((IMethodSymbol)target.TargetSymbol, target.Attributes[0].ConstructorArguments[0].Value as string)
        );
        context.RegisterSourceOutput(
            methods,
            static (output, pair) =>
        {
            var (method, text) = pair;
            try
            {
                var type = method.ContainingType;
                if (!method.IsPartialDefinition || !method.IsStatic || method.IsGenericMethod ||
                    type.IsGenericType || !type.IsStatic || type.ContainingType != null ||
                    method.Parameters.Any(p => p.RefKind != RefKind.None) || string.IsNullOrEmpty(text))
                    throw new NotSupportedException("Use a static partial method inside a top-level static partial class.");
                var names = method.Parameters.ToDictionary(p => char.ToUpperInvariant(p.Name[0]) + p.Name[1..], p => "@" + p.Name);
                var body = new NativeEmitter(names).Emit(new Parser("begin " + text + "\nend").ParseExpression());
                var ns = type.ContainingNamespace.IsGlobalNamespace ? "" : $"namespace {type.ContainingNamespace.ToDisplayString()};";
                var signature = method.ToDisplayString(new SymbolDisplayFormat(
                    genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
                    typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
                    memberOptions: SymbolDisplayMemberOptions.IncludeAccessibility | SymbolDisplayMemberOptions.IncludeModifiers |
                        SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeParameters,
                    parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName,
                    miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
                )).Replace("static ", "static partial ");
                var hint = type.ToDisplayString() + "." + method.Name + "." + method.Locations[0].SourceSpan.Start;
                output.AddSource(hint + ".g.cs", $"{ns} static partial class @{type.Name} {{ {signature} => {body}; }}");
            }
            catch (Exception error) when (error is CompileException or NotSupportedException or ArgumentException)
            {
                output.ReportDiagnostic(Diagnostic.Create(Invalid, method.Locations[0], error.Message));
            }
        }
        );
    }
}
