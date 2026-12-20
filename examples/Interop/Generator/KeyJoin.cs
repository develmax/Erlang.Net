using Erlang;
using Erlang.Compiler;
using Microsoft.CodeAnalysis;
using System.Text;

internal sealed record KeyJoin(
    int Position,
    ComprehensionQualifier.Generator Inner,
    string LeftSource,
    string RightSource,
    int Filters,
    IReadOnlyList<(string Probe, string Build, ITypeSymbol Type)> Keys
)
{
    public static KeyJoin? Find(
        IReadOnlyList<ComprehensionQualifier> qualifiers,
        Dictionary<string, ITypeSymbol> elements
    )
    {
        if (qualifiers[0] is not ComprehensionQualifier.Generator { Source: Expr.Variable left } outer ||
            !elements.TryGetValue(left.Name, out var leftType))
            return null;

        var i = 1;
        while (i < qualifiers.Count && qualifiers[i] is ComprehensionQualifier.Filter)
            i++;

        if (i + 1 >= qualifiers.Count ||
            qualifiers[i] is not ComprehensionQualifier.Generator { Strict: false, Source: Expr.Variable right } inner ||
            !elements.TryGetValue(right.Name, out var rightType))
            return null;

        var lhs = new Dictionary<string, ITypeSymbol>();
        var rhs = new Dictionary<string, ITypeSymbol>();
        if (!Collect(outer.Pattern, leftType, lhs) || lhs.ContainsKey(right.Name) ||
            !Collect(inner.Pattern, rightType, rhs))
            return null;

        var keys = new List<(string Probe, string Build, ITypeSymbol Type)>();

        bool Pair(Expr x, Expr y)
        {
            if (x is Expr.Tuple xs && y is Expr.Tuple ys && xs.Items.Count == ys.Items.Count && xs.Items.Count >= 2)
                return xs.Items.Zip(ys.Items).All(pair => Pair(pair.First, pair.Second));
            if (x is not Expr.Variable a || y is not Expr.Variable b)
                return false;
            var (probe, build) = rhs.ContainsKey(a.Name) ? (b.Name, a.Name) : (a.Name, b.Name);
            if (rhs.ContainsKey(probe) || !lhs.TryGetValue(probe, out var key) ||
                !rhs.TryGetValue(build, out var other) || !SymbolEqualityComparer.Default.Equals(key, other) ||
                key.SpecialType is not (SpecialType.System_String or SpecialType.System_Int32 or
                    SpecialType.System_Int64 or SpecialType.System_Boolean))
                return false;
            keys.Add((probe, build, key));

            return true;
        }

        bool Match(Expr expression) => expression switch
        {
            Expr.Binary { Operator: "=:=" } eq => Pair(eq.Left, eq.Right),
            Expr.Binary { Operator: "andalso" } both => Match(both.Left) && Match(both.Right),
            _ => false
        };

        var end = i + 1;
        while (end < qualifiers.Count && qualifiers[end] is ComprehensionQualifier.Filter filter)
        {
            var start = keys.Count;
            if (!Match(filter.Expression))
            {
                // A partially recognized tuple or conjunction must remain a complete residual filter.
                keys.RemoveRange(start, keys.Count - start);
                break;
            }
            end++;
        }

        return keys.Count == 0 ? null : new KeyJoin(
            i,
            inner,
            left.Name,
            right.Name,
            end - i - 1,
            keys
        );
    }

    private bool NullBucket => Keys.Count == 1 && Keys[0].Type.IsReferenceType;

    private string Pack(Func<(string Probe, string Build, ITypeSymbol Type), string> render) =>
        Keys.Count == 1 ? render(Keys[0]) : "(" + string.Join(", ", Keys.Select(render)) + ")";

    private static bool Collect(Pattern pattern, ITypeSymbol type, Dictionary<string, ITypeSymbol> bindings)
    {
        switch (pattern)
        {
            case Pattern.Variable { Name: "_" } or Pattern.Any or Pattern.Literal:
                return true;
            case Pattern.Variable v:
                return bindings.TryAdd(v.Name, type);
            case Pattern.Tuple tuple when type is INamedTypeSymbol { IsTupleType: true } named &&
                tuple.Items.Count == named.TupleElements.Length:
                for (var i = 0; i < tuple.Items.Count; i++)
                    if (!Collect(tuple.Items[i], named.TupleElements[i].Type, bindings))
                        return false;

                return true;
            case MapPattern map:
                foreach (var field in map.Fields)
                {
                    if (field.Key is not Expr.Literal { Value: Atom key })
                        return false;
                    var members = type.GetMembers(ListGenerator.Pascal(key.Name));
                    var member = members switch
                    {
                        [IPropertySymbol { IsStatic: false } property] => property.Type,
                        [IFieldSymbol { IsStatic: false } value] => value.Type,
                        _ => null
                    };
                    if (member == null || !Collect(field.Value, member, bindings))
                        return false;
                }

                return true;
            default:
                return false;
        }
    }

    public void Declare(StringBuilder code)
    {
        var key = Pack(k => k.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
        code.AppendLine($"global::System.Collections.Generic.Dictionary<{key}, int> __heads = null!;");
        code.AppendLine("int[] __links = null!;");
        if (NullBucket)
            code.AppendLine("int __nullHead = 0;");
    }

    public string Open(
        StringBuilder code,
        ScalarEmitter scalar,
        Dictionary<string, string> outer,
        bool reverse
    )
    {
        var source = scalar.Expression(Inner.Source, outer);
        var bound = scalar.Bind([Inner.Pattern]);
        var key = Pack(k => bound.Scope[k.Build]);
        var probe = Pack(k => outer[k.Probe]);
        // Build once, only after the first outer row survives its filters.
        code.AppendLine("if (__heads is null) {");
        code.AppendLine($"__heads = new({source}.Count);");
        code.AppendLine($"__links = new int[{source}.Count];");
        // Prepend one-based positions, scanning backwards to preserve source order.
        code.AppendLine(reverse
            ? $"for (int __pos = 0; __pos < {source}.Count; __pos++) {{"
            : $"for (int __pos = {source}.Count - 1; __pos >= 0; __pos--) {{");
        code.AppendLine($"if (!({source}[__pos] is {bound.Pattern})) continue;");
        if (NullBucket)
            code.AppendLine($"if ({key} is null) {{ __links[__pos] = __nullHead; __nullHead = __pos + 1; continue; }}");
        code.AppendLine($"ref int __head = ref global::System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(__heads, {key}, out _);");
        code.AppendLine("__links[__pos] = __head; __head = __pos + 1;");
        code.AppendLine("} }");
        var lookup = $"__heads.TryGetValue({probe}, out var __found) ? __found : 0";
        if (NullBucket)
            lookup = $"{probe} is null ? __nullHead : " + lookup;
        code.AppendLine($"for (int __link = {lookup}; __link != 0; __link = __links[__link - 1]) {{");
        code.AppendLine($"var __match = {source}[__link - 1];");

        return "__match";
    }
}
