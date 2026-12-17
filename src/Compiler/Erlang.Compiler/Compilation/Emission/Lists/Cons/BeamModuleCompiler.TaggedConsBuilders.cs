using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Split the common tagged head once. Only the singleton path can
        // drop both the original key and the tail before calling the builder.
        private bool TryEmitTaggedConsBuilders(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity != 3 || function.Clauses.Count != 3)
            {
                return false;
            }

            var rows = new List<(Atom Tag, Expr.Call Build, Expr.Call? Continue)>();
            Atom? common = null;
            Term initial = null!;
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, var collection],
                        Body: Expr.List
                        {
                            Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call build] }],
                            Tail: var suffix
                        }
                    }
                    || build.Arguments is not [Expr.Variable a, Expr.Variable b, var input]
                    || first.Name != a.Name || second.Name != b.Name || !BindActionCall(ref build))
                {
                    return false;
                }

                Erlang.Pattern.Variable? rest;
                if (rows.Count < 2)
                {
                    if (collection is not Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable item] }],
                            Tail: var tail
                        }
                        || common is not null && !common.Equals(key)
                        || input is not Expr.Variable payload || payload.Name != item.Name
                        || !DistinctBindings(first, second, item)
                        || (rows.Count == 0 ? tail is not null : tail is not Erlang.Pattern.Variable))
                    {
                        return false;
                    }

                    common = key;
                    rest = tail as Erlang.Pattern.Variable;
                    if (rest is not null && item.Name == rest.Name)
                    {
                        return false;
                    }
                }
                else
                {
                    if (collection is not Erlang.Pattern.Variable source || !TryFoldSourceConstant(input, out initial))
                    {
                        return false;
                    }

                    rest = source;
                }

                if (rest is null && suffix is null)
                {
                    rows.Add((tag, build, null));
                }
                else if (rest is not null && DistinctBindings(first, second, rest)
                    && suffix is Expr.Call next && MatchesVariables(next.Arguments, first, rest) && BindActionCall(ref next))
                {
                    rows.Add((tag, build, next));
                }
                else
                {
                    return false;
                }
            }

            int nonSingleton = Label();
            int other = Label();
            EmitProjectList(
                2,
                3,
                4,
                other
            );
            EmitDetailRecordTest(
                3,
                2,
                common!,
                other
            );
            owner.EmitTuplePart(3, 1, 2);
            EmitProjectionTest(IsNil, 4, nonSingleton);
            EmitFrameAllocation(3, 0);
            EmitBranchCall(rows[0].Build, location);
            EmitOwnedRecordHeap(5, 1);
            EmitWrappingPair(rows[0].Tag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(0);

            for (int index = 1; index < rows.Count; index++)
            {
                var row = rows[index];
                bool seed = index == 2;
                Mark(seed ? other : nonSingleton);
                var at = location;
                if (seed && owner.CoreMapCallsEnabled && initial is MapTerm { Entries.Count: 0 }
                    && row.Build is { Module: MapModuleNames.Module, Function: MapModuleNames.Put })
                {
                    // The literal map establishes the precondition. Retain
                    // maps:put/3 on all paths using an unchecked projection.
                    EmitGeneralFrame(3, 0, 1);
                    EmitMapInstruction(
                        false,
                        0,
                        null,
                        3,
                        1,
                        0,
                        YRegisterTag
                    );
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                }
                else
                {
                    EmitFrameAllocation(seed ? 3 : 5, 2);
                    SaveOutgoingX(seed ? 2 : 4, 0);
                    SaveOutgoingX(0, 1);
                    if (seed)
                    {
                        owner.EmitConstant(initial, 2);
                    }

                    at = EmitBranchCall(row.Build, at);
                    owner.Op(Swap, YRegisterTag, 1);
                    owner.Operand(XRegisterTag, 0);
                    ReloadOutgoingY(0, 1);
                    EmitRangeTrim(1, 1);
                }

                EmitBranchCall(row.Continue!, at);
                EmitOwnedRecordHeap(5, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(row.Tag);
                owner.Operand(YRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(1);
            }

            return true;
        }

        private bool TryEmitCheckedBooleanFallback(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable state],
                        Body: Expr.Case { Value: Expr.Call test } decision
                    }]
                || !DistinctBindings(key, state) || !MatchesVariables(test.Arguments, key, state)
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Call action || !MatchesVariables(action.Arguments, key, state)
                || no is not Expr.Variable unchanged || unchanged.Name != state.Name
                || !HasBooleanExit(test, []) || !BindActionCall(ref test) || !BindActionCall(ref action))
            {
                return false;
            }

            int keep = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(test, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, keep);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                action,
                action.Module,
                [],
                []
            ), at, 2);
            Mark(keep);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
