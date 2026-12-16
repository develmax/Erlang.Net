namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static FunctionDefinition FoldTerminalCaseConstants(FunctionDefinition function)
    {
        Clause[]? updated = null;
        for (int index = 0; index < function.Clauses.Count; index++)
        {
            Clause clause = function.Clauses[index];
            if (clause.Body is not Expr.Case decision)
            {
                continue;
            }

            var bound = clause.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            Expr rewritten = FoldCase(decision, bound);
            if (!ReferenceEquals(rewritten, decision))
            {
                updated ??= function.Clauses.ToArray();
                updated[index] = clause with { Body = rewritten };
            }
        }

        return updated is null ? function : function with { Clauses = updated };
    }

    private static Expr.Case FoldCase(Expr.Case decision, IReadOnlySet<string> bound)
    {
        // A call with atomic operands cannot bind a name for an arm to match against.
        bool simpleSelector = decision.Value is Expr.Call { DynamicRemote: false } selectorCall
            && selectorCall.Arguments.All(argument => argument is Expr.Literal or Expr.Variable);
        if (!simpleSelector && (decision.Value is not Expr.Variable selector || !bound.Contains(selector.Name)))
        {
            return decision;
        }

        // A terminal arm cannot export its fresh variables to a continuation. An already
        // bound name is an equality check and must still participate in the emitted match.
        Clause[]? updated = null;
        for (int index = 0; index < decision.Clauses.Count; index++)
        {
            Clause arm = decision.Clauses[index];
            var armBound = arm.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            armBound.UnionWith(bound);
            // Preserve pure result bindings after a call selector. Record-specific
            // lowering still needs those bindings to recognize the whole decision.
            Expr output = arm.Body switch
            {
                Expr.Sequence { Items.Count: > 1 } sequence when !simpleSelector && ReadConstantBindings(sequence, armBound) is { } constants
                    && AttributeLiteral.TryNormalizeConstant(sequence.Items[^1], out Term literal, constants) => new Expr.Literal(literal),
                Expr.Sequence sequence => FoldConstantArmEffects(sequence, armBound),
                Expr.Case nested when !simpleSelector => FoldCase(nested, armBound),
                _ => arm.Body
            };
            if (!ReferenceEquals(output, arm.Body))
            {
                updated ??= decision.Clauses.ToArray();
                updated[index] = arm with { Body = output };
            }
        }

        return updated is null ? decision : decision with { Clauses = updated };
    }

    private static Expr.Sequence FoldConstantArmEffects(Expr.Sequence sequence, IReadOnlySet<string> bound)
    {
        if (!sequence.Items.Any(item => item is Expr.Match { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } }))
        {
            return sequence;
        }

        // Only remove fresh bindings when every subsequent read can use the literal.
        // Keep calls in source order, including calls whose result is discarded.
        var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
        var items = new List<Expr>();
        foreach (Expr item in sequence.Items.SkipLast(1))
        {
            if (item is Expr.Match { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding } match)
            {
                if (bound.Contains(binding.Name) || !AttributeLiteral.TryNormalizeConstant(match.Value, out Term value, constants)
                    || !constants.TryAdd(binding.Name, value))
                {
                    return sequence;
                }

                continue;
            }

            Expr effect = item is Expr.Match { Pattern: Pattern.Variable { Name: VariableScopeNames.Wildcard } } discard
                ? discard.Value : item;
            if (effect is not Expr.Call { DynamicRemote: false } call)
            {
                return sequence;
            }

            var arguments = new Expr[call.Arguments.Count];
            for (int index = 0; index < arguments.Length; index++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(call.Arguments[index], out Term argument, constants))
                {
                    return sequence;
                }

                arguments[index] = new Expr.Literal(argument);
            }

            items.Add(call with { Arguments = arguments });
        }

        if (items.Count == 0 || constants.Count == 0
            || !AttributeLiteral.TryNormalizeConstant(sequence.Items[^1], out Term result, constants))
        {
            return sequence;
        }

        items.Add(new Expr.Literal(result));

        return sequence with { Items = items };
    }
}
