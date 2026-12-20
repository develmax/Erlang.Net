using Erlang;
using Erlang.Compiler;
using Microsoft.CodeAnalysis;
using System.Text;

internal sealed class ListLowering(bool? indexJoins)
{
    private readonly StringBuilder code = new();
    private readonly ScalarEmitter scalar = new();
    private int stage;
    private string input = "";
    private int loops;
    private bool reverse;
    private KeyJoin? indexed;
    private bool allowIndex = indexJoins != false;
    private readonly Dictionary<string, ITypeSymbol> elements = new();

    private static bool ListType(ITypeSymbol type) =>
        type is INamedTypeSymbol named &&
        named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>";

    public string Emit(FunctionDefinition function, IMethodSymbol method, Dictionary<(string, int), IMethodSymbol> methods)
    {
        scalar.Functions = methods;
        var args = method.Parameters.Select(p => "@" + p.Name).ToArray();
        var parameters = new List<string>();
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            var parameter = method.Parameters[i];
            var name = "@" + parameter.Name;
            parameters.Add(parameter.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + " " + name);
        }

        var result = method.ReturnType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var generic = method.Arity == 0 ? "" : "<" + string.Join(", ", method.TypeParameters.Select(t => "@" + t.Name)) + ">";
        var access = method.DeclaredAccessibility == Accessibility.Public ? "public" : "private";
        code.AppendLine($"{access} static partial {result} @{method.Name}{generic}({string.Join(", ", parameters)}) {{");
        foreach (var p in method.Parameters.Where(p => ListType(p.Type)))
            code.AppendLine($"global::System.ArgumentNullException.ThrowIfNull(@{p.Name});");
        code.AppendLine("checked {");
        code.AppendLine("global::System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();");
        scalar.Target = ListType(method.ReturnType)
            ? ((INamedTypeSymbol)method.ReturnType).TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            : result;
        if (function.Clauses is not [{ Guard: null } clause] ||
            clause.Body is not (Expr.ListComprehension or Expr.Call { Module: "lists" }))
        {
            new FunctionLowering(scalar, code).Emit(
                function,
                args,
                args.Length > 0 && ListType(method.Parameters[0].Type),
                ListType(method.ReturnType) ? result : null
            );

            return code.AppendLine("} }").ToString();
        }
        if (args.Length == 0 || !ListType(method.Parameters[0].Type))
            throw new NotSupportedException("Expected a List<T> input");
        input = args[0];
        for (var i = 0; i < args.Length; i++)
        {
            if (clause.Patterns[i] is not Pattern.Variable v || v.Name == "_" || !scalar.Parameters.TryAdd(v.Name, args[i]))
                throw new NotSupportedException("Use distinct named pipeline parameters");
            if (ListType(method.Parameters[i].Type))
                elements[v.Name] = ((INamedTypeSymbol)method.Parameters[i].Type).TypeArguments[0];
        }

        var start = code.Length;
        EmitPipeline(clause, method, result);
        if (indexJoins is null && indexed is { } join)
        {
            // Select once, outside both loops. The scan branch allocates no index storage.
            var left = scalar.Parameters[join.LeftSource];
            var right = scalar.Parameters[join.RightSource];
            code.Insert(start, $"if (__UseIndex({left}.Count, {right}.Count, {join.Keys.Count})) {{\n");
            code.AppendLine("} else {");
            allowIndex = false;
            loops = 0;
            stage = 0;
            EmitPipeline(clause, method, result);
            code.AppendLine("}");
        }

        return code.AppendLine("} }").ToString();
    }

    private void EmitPipeline(Clause clause, IMethodSymbol method, string result)
    {
        if (clause.Body is Expr.Call { Module: "lists", Function: "foldl" or "foldr", Arguments: [var fold, var seed, var source] } operation)
        {
            code.AppendLine($"{result} __total = {scalar.Expression(seed)};");
            reverse = operation.Function == "foldr";
            var item = Pipeline(source);
            code.AppendLine($"__total = {scalar.Apply(fold, item, "__total")};");
            CloseLoops();
            code.AppendLine("return __total;");
        }
        else
        {
            if (!ListType(method.ReturnType))
                throw new NotSupportedException("Expected List<T> result or lists:foldl/3");
            if (PreservesLength(clause.Body))
            {
                code.AppendLine($"var __result = new {result}({input}.Count);");
                var item = Pipeline(clause.Body);
                code.AppendLine($"__result.Add({item});");
                CloseLoops();
                code.AppendLine("return __result;");
            }
            else
            {
                var element = ((INamedTypeSymbol)method.ReturnType).TypeArguments[0]
                    .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                code.AppendLine($"var __pool = global::System.Buffers.ArrayPool<{element}>.Shared;");
                code.AppendLine($"var __buffer = global::System.Array.Empty<{element}>();");
                code.AppendLine($"var __clear = global::System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<{element}>();");
                code.AppendLine("int __count = 0; try {");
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
                {{new string('}', loops)}}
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
    }

    private bool PreservesLength(Expr source) => source switch
    {
        Expr.Variable v => scalar.Expression(v) == input,
        Expr.Call { Module: "lists", Function: "map", Arguments: [_, var inner] } => PreservesLength(inner),
        Expr.ListComprehension { Qualifiers: [ComprehensionQualifier.Generator { Pattern: Pattern.Variable or Pattern.Any } generator] } => PreservesLength(generator.Source),
        _ => false
    };

    private void CloseLoops() => code.AppendLine(new string('}', loops));

    private string Start(string source)
    {
        var index = "__index" + loops;
        var item = "__item" + loops++;
        if (reverse)
        {
            var list = Store(source);
            code.AppendLine($"for (int {index} = {list}.Count - 1; {index} >= 0; {index}--) {{ var {item} = {list}[{index}];");
        }
        else
            code.AppendLine($"foreach (var {item} in {source}) {{");

        return item;
    }

    private string Pipeline(Expr node)
    {
        if (node is Expr.Variable or Expr.Call { Module: null })
            return Start(scalar.Expression(node));
        if (node is Expr.Call { Module: "lists", Function: "map" or "filter", Arguments: [var fun, var source] } op)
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
            var scope = scalar.Parameters;
            var join = allowIndex && loops == 0 ? KeyJoin.Find(qualifiers, elements) : null;
            if (join != null)
            {
                indexed = join;
                join.Declare(code);
            }
            for (var i = 0; i < qualifiers.Count; i++)
            {
                var qualifier = qualifiers[i];
                if (qualifier is ComprehensionQualifier.Generator { Strict: false } next)
                {
                    string item;
                    if (join != null && i == join.Position)
                    {
                        item = join.Open(
                            code,
                            scalar,
                            scope,
                            reverse
                        );
                        loops++;
                        i += join.Filters;
                    }
                    else
                        item = ReferenceEquals(next, generator)
                            ? Pipeline(next.Source)
                            : Start(scalar.Expression(next.Source, scope));
                    var bound = scalar.Bind([next.Pattern], fallback: scope);
                    scope = bound.Scope;
                    if (bound.Pattern != "_")
                        code.AppendLine($"if (!({item} is {bound.Pattern})) continue;");
                    foreach (var test in bound.Tests)
                        code.AppendLine($"if (!({test})) continue;");
                }
                else if (qualifier is ComprehensionQualifier.Filter filter)
                    code.AppendLine($"if (!({scalar.Guard(filter.Expression, scope)})) continue;");
                else
                    throw new NotSupportedException("Expected non-strict list generator or filter");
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
