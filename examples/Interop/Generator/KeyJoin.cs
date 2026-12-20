using Erlang;
using Erlang.Compiler;
using Microsoft.CodeAnalysis;
using System.Text;

internal sealed record KeyJoin(
    int Position,
    ComprehensionQualifier.Generator Inner,
    string OuterKey,
    string InnerKey,
    ITypeSymbol KeyType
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
            !elements.TryGetValue(right.Name, out var rightType) ||
            qualifiers[i + 1] is not ComprehensionQualifier.Filter
            {
                Expression: Expr.Binary { Operator: "=:=", Left: Expr.Variable a, Right: Expr.Variable b }
            })
            return null;

        var lhs = new Dictionary<string, ITypeSymbol>();
        var rhs = new Dictionary<string, ITypeSymbol>();
        if (!Collect(outer.Pattern, leftType, lhs) || lhs.ContainsKey(right.Name) ||
            !Collect(inner.Pattern, rightType, rhs))
            return null;

        var (probe, build) = rhs.ContainsKey(a.Name) ? (b.Name, a.Name) : (a.Name, b.Name);
        if (rhs.ContainsKey(probe) || !lhs.TryGetValue(probe, out var key) ||
            !rhs.TryGetValue(build, out var other) || !SymbolEqualityComparer.Default.Equals(key, other) ||
            key.SpecialType is not (SpecialType.System_String or SpecialType.System_Int32 or
                SpecialType.System_Int64 or SpecialType.System_Boolean))
            return null;

        return new KeyJoin(
            i,
            inner,
            probe,
            build,
            key
        );
    }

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
        var key = KeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        code.AppendLine($"global::System.Collections.Generic.Dictionary<{key}, int> __heads = null!;");
        code.AppendLine("int[] __links = null!;");
        if (KeyType.IsReferenceType)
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
        var key = bound.Scope[InnerKey];
        var probe = outer[OuterKey];
        // Build once, only after the first outer row survives its filters.
        code.AppendLine("if (__heads is null) {");
        code.AppendLine($"__heads = new({source}.Count);");
        code.AppendLine($"__links = new int[{source}.Count];");
        // Prepend one-based positions, scanning backwards to preserve source order.
        code.AppendLine(reverse
            ? $"for (int __pos = 0; __pos < {source}.Count; __pos++) {{"
            : $"for (int __pos = {source}.Count - 1; __pos >= 0; __pos--) {{");
        code.AppendLine($"if (!({source}[__pos] is {bound.Pattern})) continue;");
        if (KeyType.IsReferenceType)
            code.AppendLine($"if ({key} is null) {{ __links[__pos] = __nullHead; __nullHead = __pos + 1; continue; }}");
        code.AppendLine($"ref int __head = ref global::System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(__heads, {key}, out _);");
        code.AppendLine("__links[__pos] = __head; __head = __pos + 1;");
        code.AppendLine("} }");
        var lookup = $"__heads.TryGetValue({probe}, out var __found) ? __found : 0";
        if (KeyType.IsReferenceType)
            lookup = $"{probe} is null ? __nullHead : " + lookup;
        code.AppendLine($"for (int __link = {lookup}; __link != 0; __link = __links[__link - 1]) {{");
        code.AppendLine($"var __match = {source}[__link - 1];");

        return "__match";
    }
}
