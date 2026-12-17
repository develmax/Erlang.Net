using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_core_to_ssa partitions literal lists by constructor and integer head.
        // Keep X0 through the last failure edge, reusing X2 only for suffixes.
        private bool TryEmitClosedListKeyCase(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case { Value: Expr.Variable selector, Clauses.Count: >= 3 } decision
                }]
                || IsWildcard(input) || selector.Name != input.Name)
            {
                return false;
            }

            var branches = new Dictionary<Term, PrefixDispatch>();
            foreach (var clause in decision.Clauses)
            {
                if (clause is not { Guard: null, Patterns: [var pattern] }
                    || ReadClosedListPattern(pattern) is not { } key || key is not (Cons or Nil) || branches.ContainsKey(key))
                {
                    return false;
                }

                if (clause.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 0 } call
                    && HasOrdinaryClosedTryTarget(call))
                {
                    branches.Add(key, new(0, _ => EmitPreparedTail(call, location)));
                }
                else if (TryFoldSourceConstant(clause.Body, out var literal))
                {
                    branches.Add(key, new(0, _ => owner.EmitLiteralReturn(literal))
                    {
                        Result = literal
                    });
                }
                else
                {
                    return false;
                }
            }

            int failure = 0;
            if (PlanPrefixDispatch(
                branches,
                1,
                () => failure,
                root: false,
                tail: 2
            ) is not { } plan)
            {
                return false;
            }

            failure = Label();
            plan.Emit(0);
            EmitBinaryCaseFailure(decision, failure, 0);

            return true;
        }

        // Match the entire spine before selecting its head. Each nested case
        // has its own failure location and reports the second element. Only
        // malformed lists fail with badmatch on the original input.
        private bool TryEmitNestedIntegerColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var body }]
                || SkipIgnoredLiterals(body) is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.List
                        {
                            Tail: null,
                            Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                        },
                        Value: Expr.Variable source
                    } match,
                    Expr.Case { Value: Expr.Variable selector, Clauses.Count: >= 2 } outer]
                }
                || !DistinctBindings(input, first, second) || source.Name != input.Name || selector.Name != first.Name)
            {
                return false;
            }

            if (ReadNestedKeyColumns(
                outer,
                first,
                second,
                null
            ) is not { } columns)
            {
                return false;
            }

            int malformed = Label();
            EmitProjectList(
                0,
                1,
                2,
                malformed
            );
            EmitProjectList(
                2,
                3,
                2,
                malformed
            );
            EmitProjectionTest(IsNil, 2, malformed);
            EmitNestedKeyColumns(
                columns,
                outer,
                1,
                3
            );
            EmitColumnMatchFailure(
                malformed,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
