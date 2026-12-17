using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Track proper list tails across successful tagged returns. A cycle
        // that only forwards the accumulator provides no initial list.
        private bool HasClosedListPayload(FunctionDefinition root, int index)
        {
            var parameters = new HashSet<(string, int, int)>();
            var results = new HashSet<(string, int, string)>();
            bool seeded = false;

            return Parameter(root, index) && seeded;

            bool Parameter(FunctionDefinition target, int position)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)))
                    return false;

                if (!parameters.Add((target.Name, target.Arity, position)))
                    return true;

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    var arm = caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call));

                    return arm is not null && Proper(
                        call.Arguments[position],
                        caller,
                        arm,
                        call
                    );
                }
                );
            }

            bool Proper(
                Expr expression,
                FunctionDefinition caller,
                Clause arm,
                Expr use
            )
            {
                while (expression is Expr.List { Tail: { } tail })
                    expression = tail;

                if (expression is Expr.List { Tail: null } || IsNilExpression(expression))
                {
                    seeded = true;

                    return true;
                }

                if (expression is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard)
                    return false;

                for (int i = 0; i < arm.Patterns.Count; i++)
                {
                    if (arm.Patterns[i] is Erlang.Pattern.Variable param && param.Name == input.Name
                        || arm.Patterns[i] is Erlang.Pattern.List { Tail: Erlang.Pattern.Variable suffix } && suffix.Name == input.Name)
                        return Parameter(caller, i);
                }

                foreach (var choice in LocalFunctionEntries.Walk(arm.Body).OfType<Expr.Case>())
                {
                    if (choice.Value is not Expr.Call read)
                        continue;

                    foreach (var branch in choice.Clauses)
                    {
                        if (branch.Patterns is [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Variable payload]
                            }] && payload.Name == input.Name
                            && LocalFunctionEntries.Walk(branch.Body).Any(node => ReferenceEquals(node, use)))
                            return Carrier(read, tag);
                    }
                }

                return false;
            }

            bool Carrier(Expr.Call read, Atom tag)
            {
                if (read.Module is not null || read.DynamicRemote || owner.IsDeclaredNative((read.Function, read.Arguments.Count))
                    || !localFunctions.TryGetValue((read.Function, read.Arguments.Count), out var target))
                    return false;

                if (!results.Add((target.Name, target.Arity, tag.Name)))
                    return true;

                return target.Clauses.All(row => Terminal(row.Body, row));

                bool Terminal(Expr node, Clause row) => node switch
                {
                    Expr.Sequence { Items.Count: > 0 } block => Terminal(block.Items[^1], row),
                    Expr.Block group => Terminal(group.Body, row),
                    Expr.Case decision => decision.Clauses.All(arm => Terminal(arm.Body, row)),
                    Expr.If decision => decision.Clauses.All(arm => Terminal(arm.Body, row)),
                    Expr.Tuple { Items: [Expr.Literal kind, var payload] } => !kind.Value.Equals(tag) || Proper(
                        payload,
                        target,
                        row,
                        node
                    ),
                    Expr.Call other => Carrier(other, tag),
                    _ => false
                };
            }
        }

        private bool TryEmitClosedListPayloadLoop(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, var nil], Body: Expr.Tuple
                    {
                        Items: [
                        Expr.Literal { Value: Atom tag }, Expr.Variable done]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Call { Module: null, DynamicRemote: false } recur] }
                }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(state, head, tail) || IsWildcard(input) || input.Name != done.Name
                || !MatchesVariables(effect.Arguments, state, head) || !MatchesVariables(recur.Arguments, state, tail)
                || recur.Function != function.Name || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(recur, out _)
                || !HasClosedListPayload(function, 1))
                return false;

            int complete = Label();
            owner.EmitNonemptyList(1, complete);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 1);
            owner.EmitListParts(
                1,
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(effect, location);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(recur, 2, at);
            Mark(complete);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
