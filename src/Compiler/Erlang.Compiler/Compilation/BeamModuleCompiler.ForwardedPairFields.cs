using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ForwardedPair(Expr.Call Produce, Expr.Call Consume, Term Head);

        // Tuple unboxing is safe only if all normal exits, including the
        // recursive component, agree. An unknown result must keep badmatch.
        private ForwardedPair? ReadForwardedPair(
            Expr body,
            Erlang.Pattern.Variable cursor,
            Erlang.Pattern.Variable state,
            params Erlang.Pattern.Variable[] outer
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                        Value: Expr.Call { Arguments: [Expr.Variable input, var update] } producer
                    },
                Expr.Call consumer]
                }
                || !DistinctBindings([.. outer, cursor, state, a, b])
                || input.Name != cursor.Name || !MatchesVariables(consumer.Arguments, a, b)
                || !HasOrdinaryClosedTryTarget(producer) || !HasOrdinaryClosedTryTarget(consumer)
                || !HasFixedTupleCallResult(producer, 2))
            {
                return null;
            }

            return update switch
            {
                Expr.List { Items: [var head], Tail: Expr.Variable tail }
                    when tail.Name == state.Name && TryFoldSourceConstant(head, out var key) => new(producer, consumer, key),
                Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable tail }
                    when tail.Name == state.Name && TryFoldSourceConstant(prefix, out var list)
                        && list is Cons { Head: var key, Tail: Nil } => new(producer, consumer, key),
                _ => null
            };
        }

        private void EmitProjectedPairTail(ForwardedPair plan, BeamSourceLocation previous)
        {
            EmitBranchCall(plan.Produce, previous);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            SwapPairInputs();
            EmitTerminalCallTail(
                plan.Consume,
                null,
                true,
                0
            );
        }

        private void SwapPairInputs()
        {
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
        }

        private bool TryEmitPrefixPairContinuation(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var prefix, Erlang.Pattern.Variable state], Body: var entry },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable acc],
                    Body: Expr.Case
                    {
                        Value: Expr.Call select, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var inner, Erlang.Pattern.Variable part] }], Body: var again },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                            Body: Expr.Tuple result
                        }]
                    }
                }]
                || ReadRetainedPrefix(prefix) is not { Prefix: [var key], Tail: var tail }
                || ReadRetainedPrefix(inner) is not { Prefix: [var nextKey], Tail: var rest }
                || !DistinctBindings(
                    source,
                    acc,
                    a,
                    b
                ) || !MatchesVariables(result.Items, a, b)
                || !MatchesVariables(select.Arguments, source, acc) || !HasOrdinaryClosedTryTarget(select)
                || !HasFixedTupleCallResult(select, 2)
                || ReadForwardedPair(entry, tail, state) is not { } first
                || ReadForwardedPair(
                    again,
                    rest,
                    part,
                    source,
                    acc
                ) is not { } next)
            {
                return false;
            }

            // The two calls have disjoint return paths. Allocate at the
            // first call of each path, after the prefix tests.
            int other = Label();
            int keep = Label();
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitExactInput(2, key, other);
            EmitFrameAllocation(4, 0, ConsHeapWords);
            EmitBranchCons(() => owner.LiteralOperand(first.Head), 1, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitProjectedPairTail(first, location);

            Mark(other);
            EmitFrameAllocation(2, 0);
            var at = EmitBranchCall(select, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitNonemptyList(1, keep);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitExactInput(2, nextKey, keep);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCons(() => owner.LiteralOperand(next.Head), 0, 0);
            SwapPairInputs();
            EmitProjectedPairTail(next, at);
            Mark(keep);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitAccumulatedPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable acc],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, var seed] } select, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var first, Erlang.Pattern.Variable field] }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable suffix, Expr.List
                                { Items: [var prefix, Expr.Variable element], Tail: Expr.Variable state }]
                            } next
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Variable original, Expr.Call
                                {
                                    Arguments: [
                            Expr.Call { Arguments: [Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable tail }] } combine]
                                } finish]
                            }
                        }]
                    }
                }]
                || ReadRetainedPrefix(first) is not { Prefix: [var key], Tail: var rest }
                || !DistinctBindings(
                    input,
                    acc,
                    field,
                    rest
                ) || !DistinctBindings(
                    input,
                    acc,
                    left,
                    right
                )
                || source.Name != input.Name || rest.Name != suffix.Name || field.Name != element.Name
                || state.Name != acc.Name || tail.Name != acc.Name || left.Name != original.Name || right.Name != value.Name
                || !TryFoldSourceConstant(seed, out var initial) || !TryFoldSourceConstant(prefix, out var marker)
                || !HasOrdinaryClosedTryTarget(select) || !HasFixedTupleCallResult(select, 2)
                || !HasOrdinaryClosedTryTarget(next) || !BindColumnCall(ref combine) || !BindColumnCall(ref finish))
            {
                return false;
            }

            int done = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(initial, 1);
            var at = EmitBranchCall(select, location);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(IsNonemptyList, LabelTag, done);
            owner.Operand(YRegisterTag, 0);
            owner.Op(GetList, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitExactInput(1, key, done);
            Prepend(2, 3);
            EmitBranchCons(() => owner.LiteralOperand(marker), 0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitTerminalCallTail(
                next,
                null,
                true,
                2
            );

            Mark(done);
            Prepend(1, 1);
            owner.Op(Move, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(combine, at);
            EmitBranchCall(finish, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;

            void Prepend(int cells, int live)
            {
                EmitOwnedRecordHeap(cells * ConsHeapWords, live);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
