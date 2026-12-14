using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDictionaryLookupBranch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Sequence
                                {
                                    Items: [Expr.Call { Arguments: [var a, var b] } create, var answer]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable found], Body: Expr.Call use }]
                        }
                    }]
                || !owner.ResolvesErlangBif(lookup) || !DistinctBindings(input, found) || !MatchesVariables(use.Arguments, found, input)
                || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(use, out _)
                || !TryFoldSourceConstant(a, out var first) || !TryFoldSourceConstant(b, out var second)
                || !TryFoldSourceConstant(answer, out var done))
                return false;

            int present = Label();
            owner.EmitDictionaryLookup(1, key.Value);
            owner.Op(ExactEqualTest, LabelTag, present);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(missing.Value);
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(second, 1);
            owner.EmitConstant(first, 0);
            EmitBranchCall(create, location);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn(0);
            Mark(present);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(use, location);

            return true;
        }

        private bool TryEmitBoundedDictionaryList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items: [_, .., _] cells }],
                                Body: Expr.Call { Arguments: [Expr.Literal full, Expr.List { Tail: null } bounded] } replace
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable previous], Body: Expr.Call
                                {
                                    Arguments: [Expr.Literal other,
                            Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }]
                                } extend
                            }]
                        }
                    }]
                || !owner.ResolvesErlangBif(lookup) || !DistinctBindings(input, previous) || !IndependentVariables(cells, input)
                || item.Name != input.Name || tail.Name != previous.Name || cells.Count >= FirstReservedXRegister - 2
                || !TryResolveOrdinaryCallTarget(replace, out _) || !TryResolveOrdinaryCallTarget(extend, out _))
                return false;

            var retained = cells.Take(cells.Count - 1).Cast<Erlang.Pattern.Variable>().Prepend(input).ToArray();
            if (!DistinctBindings(retained) || !MatchesVariables(bounded.Items, retained))
                return false;

            int fallback = Label();
            owner.EmitDictionaryLookup(1, key.Value);
            int cursor = 1;
            for (int i = 1; i < cells.Count; i++)
            {
                owner.EmitNonemptyList(cursor, fallback);
                owner.EmitListParts(
                    cursor,
                    XRegisterTag,
                    Slot(i),
                    XRegisterTag,
                    3
                );
                cursor = 3;
            }
            owner.EmitNonemptyList(cursor, fallback);
            owner.Op(GetTail, XRegisterTag, cursor);
            owner.Operand(XRegisterTag, cursor);
            EmitProjectionTest(IsNil, cursor, fallback);
            EmitOwnedRecordHeap(cells.Count * 2, Slot(cells.Count - 1) + 1);
            for (int i = cells.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, Slot(i)), i == cells.Count - 1 ? null : 1, 1);
            }
            owner.EmitConstant(full.Value, 0);
            EmitPreparedTail(replace, location);
            Mark(fallback);
            EmitOwnedRecordHeap(2, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(other.Value, 0);
            EmitPreparedTail(extend, location);

            return true;

            static int Slot(int i) => i < 2 ? i * 2 : i + 2;
        }

        private bool HasTupleRelay(FunctionDefinition function, int column)
        {
            var active = new HashSet<(string Name, int Arity, int Position)>();
            bool seeded = false;

            return Prove(function, column) && seeded;

            bool Seed()
            {
                seeded = true;

                return true;
            }

            bool Prove(FunctionDefinition target, int position)
            {
                var key = (target.Name, target.Arity, position);
                if (!active.Add(key))
                    return true;

                bool proved = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    if (call.Arguments[position] is Expr.Tuple)
                        return Seed();

                    if (call.Arguments[position] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard)
                        return false;

                    foreach (var arm in caller.Clauses)
                    {
                        if (!HasUnshadowedInvocation(arm, call))
                            continue;

                        if (arm.Body is Expr.Sequence block)
                        {
                            foreach (var item in block.Items)
                            {
                                if (LocalFunctionEntries.Walk(item).Any(node => ReferenceEquals(node, call)))
                                    break;

                                if (item is Expr.Match { Pattern: Erlang.Pattern.Variable destination, Value: Expr.Tuple }
                                    && destination.Name == input.Name)
                                    return Seed();
                            }
                        }

                        int index = Array.FindIndex(arm.Patterns.ToArray(),
                            pattern => pattern is Erlang.Pattern.Variable variable && variable.Name == input.Name);

                        return index >= 0 && Prove(caller, index);
                    }

                    return false;
                }
                );
                active.Remove(key);

                return proved;
            }
        }

        private bool TryEmitRelayedPairSearch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable name, Erlang.Pattern.Variable value]
                        }], Tail: { } unused
                    },
                            Erlang.Pattern.Variable key], Body: Expr.Variable result
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var dropped], Tail: Erlang.Pattern.Variable rest },
                            Erlang.Pattern.Variable token], Body: Expr.Call more
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: var end }]
                || key.Name != name.Name || result.Name != value.Name || !DistinctBindings(key, value) || !IndependentVariables([unused], key, value)
                || !DistinctBindings(rest, token) || !IndependentVariables([dropped], rest, token) || !MatchesVariables(more.Arguments, rest, token)
                || !TryResolveOrdinaryCallTarget(more, out _) || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(end, out var answer)
                || !HasTupleRelay(function, 1))
                return false;

            int done = Label();
            int miss = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(2, 2, miss);
            owner.EmitTuplePart(2, 0, 3);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 3);
            owner.EmitTuplePart(2, 1, 0);
            owner.instructions.WriteByte(Return);
            Mark(miss);
            EmitPreparedTail(more, location);
            Mark(done);
            EmitProjectionTest(IsNil, 0, failure);
            owner.EmitConstant(answer, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
