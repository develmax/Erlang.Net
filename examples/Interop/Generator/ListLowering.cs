using Erlang;
using Erlang.Compiler;
using Microsoft.CodeAnalysis;
using System.Text;

internal sealed class ListLowering
{
    private readonly StringBuilder code = new();
    private readonly ScalarEmitter scalar = new();
    private int stage;
    private string input = "";

    private static bool ListType(ITypeSymbol type) =>
        type is INamedTypeSymbol named &&
        named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>";

    public string Emit(FunctionDefinition function, IMethodSymbol method)
    {
        if (function.Clauses is not [{ Guard: null } clause] ||
            method.Parameters.Length == 0 || !ListType(method.Parameters[0].Type) ||
            !method.IsStatic || method.DeclaredAccessibility != Accessibility.Public)
            throw new NotSupportedException($"Expected a public static partial method taking List<T> for {function.Name}");

        input = "@" + method.Parameters[0].Name;
        var parameters = new List<string>();
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            var parameter = method.Parameters[i];
            var name = "@" + parameter.Name;
            parameters.Add(parameter.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + " " + name);
            if (clause.Patterns[i] is not Pattern.Variable v || v.Name == "_" || !scalar.Parameters.TryAdd(v.Name, name))
                throw new NotSupportedException("Use distinct named function parameters");
        }

        var result = method.ReturnType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var generic = method.Arity == 0 ? "" : "<" + string.Join(", ", method.TypeParameters.Select(t => "@" + t.Name)) + ">";
        code.AppendLine($"public static partial {result} @{method.Name}{generic}({string.Join(", ", parameters)}) {{");
        code.AppendLine($"global::System.ArgumentNullException.ThrowIfNull({input});");
        code.AppendLine("checked {");
        if (clause.Body is Expr.Call { Module: "lists", Function: "foldl" or "foldr", Arguments: [Expr.Fun fold, var seed, var source] } operation)
        {
            code.AppendLine($"{result} __total = {scalar.Expression(seed)};");
            if (operation.Function == "foldr")
                code.AppendLine($"for (int __index = {input}.Count - 1; __index >= 0; __index--) {{ var __item = {input}[__index];");
            else
                Start();
            var item = Pipeline(source);
            code.AppendLine($"__total = {scalar.Apply(fold, item, "__total")};");
            code.AppendLine("} return __total;");
        }
        else
        {
            if (!ListType(method.ReturnType))
                throw new NotSupportedException("Expected List<T> result or lists:foldl/3");
            if (PreservesLength(clause.Body))
            {
                code.AppendLine($"var __result = new {result}({input}.Count);");
                Start();
                var item = Pipeline(clause.Body);
                code.AppendLine($"__result.Add({item});");
                code.AppendLine("} return __result;");
            }
            else
            {
                var element = ((INamedTypeSymbol)method.ReturnType).TypeArguments[0]
                    .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                code.AppendLine($"var __pool = global::System.Buffers.ArrayPool<{element}>.Shared;");
                code.AppendLine($"var __buffer = global::System.Array.Empty<{element}>();");
                code.AppendLine($"var __clear = global::System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<{element}>();");
                code.AppendLine("int __count = 0; try {");
                Start();
                var item = Pipeline(clause.Body);
                code.AppendLine($$"""
                    if (__count == __buffer.Length)
                    {
                        var __next = __pool.Rent(__count + 1);
                        global::System.Array.Copy(__buffer, __next, __count);
                        if (__count > 0) __pool.Return(__buffer, __clear);
                        __buffer = __next;
                    }
                    __buffer[__count++] = {{item}};
                }
                var __result = new {{result}}(__count);
                global::System.Collections.Generic.CollectionExtensions.AddRange(
                    __result, new global::System.ReadOnlySpan<{{element}}>(__buffer, 0, __count));
                return __result;
                }
                finally
                {
                    if (__buffer.Length > 0) __pool.Return(__buffer, __clear);
                }
                """);
            }
        }

        return code.AppendLine("} }").ToString();
    }

    private static bool PreservesLength(Expr source) => source switch
    {
        Expr.Variable => true,
        Expr.Call { Module: "lists", Function: "map", Arguments: [_, var inner] } => PreservesLength(inner),
        Expr.ListComprehension { Qualifiers: [ComprehensionQualifier.Generator { Pattern: Pattern.Variable or Pattern.Any } generator] } => PreservesLength(generator.Source),
        _ => false
    };

    private void Start() => code.AppendLine($"foreach (var __item in {input}) {{");

    private string Pipeline(Expr node)
    {
        if (node is Expr.Variable v && scalar.Expression(v) == input)
            return "__item";
        if (node is Expr.Call { Module: "lists", Function: "map" or "filter", Arguments: [Expr.Fun fun, var source] } op)
        {
            var item = Pipeline(source);
            var expression = scalar.Apply(fun, item);
            if (op.Function == "filter")
            {
                code.AppendLine($"if (!({expression})) continue;");

                return item;
            }

            return Store(expression);
        }
        if (node is Expr.ListComprehension
            {
                Items: [var body],
                Qualifiers: [ComprehensionQualifier.Generator { Strict: false } generator, ..] qualifiers
            })
        {
            var item = Pipeline(generator.Source);
            var (pattern, scope, tests) = scalar.Bind([generator.Pattern]);
            if (pattern != "_")
                code.AppendLine($"if (!({item} is {pattern})) continue;");
            foreach (var test in tests)
                code.AppendLine($"if (!({test})) continue;");
            foreach (var qualifier in qualifiers.Skip(1))
            {
                if (qualifier is not ComprehensionQualifier.Filter filter)
                    throw new NotSupportedException("Only one list generator per comprehension is supported");
                code.AppendLine($"if (!({scalar.Guard(filter.Expression, scope)})) continue;");
            }

            return Store(scalar.Expression(body, scope));
        }

        throw new NotSupportedException($"Expected list comprehension, map or filter over the input list, got {node.GetType().Name}");
    }

    private string Store(string expression)
    {
        var name = "__stage" + stage++;
        code.AppendLine($"var {name} = {expression};");

        return name;
    }
}
