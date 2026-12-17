using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Both a constructor and its continuation consume distinct
        // projections of the same validated record. Keep the field, not
        // the complete record, across the constructor. Its slot is free
        // for the result as soon as the continuation gets that field.
        private bool TryEmitProjectedResourceScope(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple outer,
                    Erlang.Pattern.Variable unused, var state], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value,
                            Value: Expr.Call { Arguments: [Expr.Variable source] } make
                        },
                    Expr.Call { Arguments: [Expr.Variable supplied, Expr.Variable other] } use,
                    Expr.Call release, Expr.Literal answer]
                    }
                    }]
                || !HasTupleTag(outer, out var tag) || ReadEventRecord(state) is not { Alias: null } fields
                || !fields.Fields.TryGetValue(source.Name, out int first)
                || !fields.Fields.TryGetValue(other.Name, out int second) || first == second
                || !IsWildcard(unused) && (fields.Fields.ContainsKey(unused.Name) || unused.Name == value.Name)
                || IsWildcard(value) || fields.Fields.ContainsKey(value.Name) || supplied.Name != value.Name
                || !MatchesVariables(release.Arguments, value) || !TryResolveOrdinaryCallTarget(make, out _)
                || !TryResolveOrdinaryCallTarget(use, out _) || !TryResolveOrdinaryCallTarget(release, out _))
            {
                return false;
            }

            int field = Array.FindIndex(outer.Items.ToArray(), part => part is Erlang.Pattern.Tuple);
            if (field <= 0 || ReadEventRecord(outer.Items[field]) is not { Alias: null, Fields.Count: 0 } nested
                || outer.Items.Where((_, i) => i != 0 && i != field).Any(part => !IsWildcard(part)))
            {
                return false;
            }

            EmitDetailRecordTest(
                0,
                outer.Items.Count,
                tag,
                failure
            );
            owner.EmitTuplePart(0, field, 3);
            EmitDetailRecordTest(
                3,
                nested.Count,
                nested.Tag,
                failure
            );
            EmitDetailRecordTest(
                2,
                fields.Count,
                fields.Tag,
                failure
            );
            EmitFrameAllocation(3, 1);
            owner.EmitTuplePart(2, first, 0);
            SaveRequestField(2, second, 0);
            var at = EmitBranchCall(make, location);
            ReloadOutgoingY(0, 1);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(use, at);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(release, at);
            owner.EmitConstant(answer.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private sealed record ComputedPairInputs(
            Expr.Call Left,
            Expr.Call Right,
            int Pair,
            int Auxiliary,
            IReadOnlyList<(int Index, Term Value)> Constants
        );

        // Read the two nested calls left to right. Other operands must be
        // literals or the two retained values, so no effect or failure can
        // move across a call during argument setup.
        private ComputedPairInputs? ReadComputedPairInputs(
            Expr.Call call,
            Erlang.Pattern.Variable receiver,
            Erlang.Pattern.Variable auxiliary,
            Erlang.Pattern.Variable source
        )
        {
            if (call.Arguments is not [Expr.Variable target, ..] || target.Name != receiver.Name
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            int pair = -1;
            int extra = -1;
            Expr.Call? first = null;
            Expr.Call? last = null;
            var constants = new List<(int, Term)>();
            for (int i = 1; i < call.Arguments.Count; i++)
            {
                var argument = call.Arguments[i];
                if (argument is Expr.Variable input && extra < 0 && input.Name == auxiliary.Name)
                {
                    extra = i;
                }
                else if (argument is Expr.Tuple { Items: [Expr.Call left, Expr.Call right] } && pair < 0
                    && MatchesVariables(left.Arguments, source) && MatchesVariables(right.Arguments, source)
                    && TryResolveOrdinaryCallTarget(left, out _) && TryResolveOrdinaryCallTarget(right, out _))
                {
                    pair = i;
                    first = left;
                    last = right;
                }
                else if (TryFoldSourceConstant(argument, out var literal))
                {
                    constants.Add((i, literal));
                }
                else
                {
                    return null;
                }
            }

            return extra > 0 && first is not null && last is not null
                ? new(
                    first,
                    last,
                    pair,
                    extra,
                    constants
                ) : null;
        }

        private void EmitComputedPairInputs(ComputedPairInputs inputs, int left, int auxiliary)
        {
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, inputs.Pair);
            owner.Operand(YRegisterTag, left);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(auxiliary, inputs.Auxiliary);
            foreach (var (index, constant) in inputs.Constants)
            {
                owner.EmitConstant(constant, index);
            }
        }

        private bool TryEmitPairedReceiverCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable seed, Erlang.Pattern.Variable source, Erlang.Pattern.Variable callback],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call acquire },
                    var a, var b, Expr.Call combine, Expr.Call releaseSecond, Expr.Call releaseFirst]
                    }
                }]
                || !MatchesVariables(acquire.Arguments, source) || !TryResolveOrdinaryCallTarget(acquire, out _)
                || (a as Expr.Apply ?? b as Expr.Apply) is not
                {
                    Function: Expr.Variable invoke,
                    Arguments: [Expr.Variable argument]
                } apply || invoke.Name != callback.Name || argument.Name != first.Name
                || (a as Expr.Match ?? b as Expr.Match) is not
                {
                    Pattern: Erlang.Pattern.Variable second,
                    Value: Expr.Call make
                } || !MatchesVariables(make.Arguments, seed)
                || !DistinctBindings(
                    seed,
                    source,
                    callback,
                    first,
                    second
                )
                || !TryResolveOrdinaryCallTarget(make, out _) || !MatchesVariables(releaseSecond.Arguments, second)
                || !MatchesVariables(releaseFirst.Arguments, first)
                || !TryResolveOrdinaryCallTarget(releaseSecond, out _) || !TryResolveOrdinaryCallTarget(releaseFirst, out _)
                || ReadComputedPairInputs(
                    combine,
                    second,
                    first,
                    source
                ) is not { } pair)
            {
                return false;
            }

            bool before = a is Expr.Apply;
            bool proven = HasOnlyLocalCalls(function, function.Arity, TakesUnaryFunction);
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(acquire, location);
            if (!before)
            {
                // Exchange the dead constructor input for the first result.
                owner.Op(Swap, YRegisterTag, 3);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(make, at);
            }

            SaveOutgoingX(0, 0);
            if (!before)
            {
                ReloadOutgoingY(3, 0);
            }

            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 3);
            bool added = proven && owner.provenCallbackSites.Add(apply);
            EmitFunctionValueCallOpcode(apply);
            if (added)
            {
                owner.provenCallbackSites.Remove(apply);
            }

            if (before)
            {
                ReloadOutgoingY(2, 0);
                ClearDetailSlots(2);
                at = EmitBranchCall(make, at);
                SaveOutgoingX(0, 2);
            }

            int receiver = before ? 2 : 0;
            int auxiliary = before ? 0 : 2;
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(pair.Left, at);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(pair.Right, at);
            EmitComputedPairInputs(pair, 1, auxiliary);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            ReloadOutgoingY(receiver == 0 ? 0 : receiver - 1, 0);
            at = EmitBranchCall(combine, at);
            ReloadOutgoingY(receiver == 0 ? 0 : receiver - 1, 0);
            if (auxiliary == 0)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
            }

            EmitRangeTrim(1, 1);
            at = EmitBranchCall(releaseSecond, at);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(releaseFirst, 1, at);

            return true;

            static bool TakesUnaryFunction(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments[^1] is Expr.Fun direct)
                {
                    return IsUnary(direct);
                }

                if (call.Arguments[^1] is not Expr.Variable arg)
                {
                    return false;
                }

                // Only use a dominating binding from the exact clause.
                // Never follow an identically named variable into a new scope.
                foreach (var clause in caller.Clauses)
                {
                    if (clause.Body is not Expr.Sequence sequence)
                    {
                        continue;
                    }

                    bool known = false;
                    foreach (var item in sequence.Items)
                    {
                        if (ReferenceEquals(item, call))
                        {
                            return known;
                        }

                        if (item is Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun bound }
                            && binding.Name == arg.Name && IsUnary(bound))
                        {
                            known = true;
                        }
                    }
                }

                return false;

                static bool IsUnary(Expr.Fun closure) => closure.Clauses.Count > 0
                    && closure.Clauses.All(clause => clause.Patterns.Count == 1);
            }
        }

        private bool TryEmitCaughtPairInputs(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable source],
                    Body: Expr.Try
                    {
                        After: null, Clauses: [], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable auxiliary, Value: Expr.Call acquire },
                        Expr.Call combine, Expr.Call release]
                        },
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom kind },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Tuple reason, var rest] }, var trace]
                                }],
                                Body: Expr.Literal fallback
                            }]
                    }
                }]
                || !DistinctBindings(receiver, source, auxiliary) || !MatchesVariables(acquire.Arguments, source)
                || !MatchesVariables(release.Arguments, auxiliary) || !TryResolveOrdinaryCallTarget(acquire, out _)
                || !TryResolveOrdinaryCallTarget(release, out _) || !IsWildcard(rest) || !IsWildcard(trace)
                || ReadEventRecord(reason) is not { Alias: null, Fields.Count: 0 } tag
                || ReadComputedPairInputs(
                    combine,
                    receiver,
                    auxiliary,
                    source
                ) is not { } pair)
            {
                return false;
            }

            int handler = Label();
            int fail = Label();
            EmitFrameAllocation(2, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.Op(TryEnter, YRegisterTag, 4);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(acquire, location);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(pair.Left, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 0);
            ClearDetailSlots(2);
            at = EmitBranchCall(pair.Right, at);
            EmitComputedPairInputs(pair, 0, 1);
            ReloadOutgoingY(3, 0);
            ClearDetailSlots(0, 3);
            at = EmitBranchCall(combine, at);
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1);
            EmitBranchCall(release, at);
            owner.Op(TryEnd, YRegisterTag, 4);
            owner.EmitFrameReturn(5);

            // Leave X1 and the raw trace X2 untouched until all tests pass.
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 4);
            owner.Op(ExactEqualTest, LabelTag, fail);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            EmitTupleArityGuard(1, 2, fail);
            owner.EmitTuplePart(1, 0, 0);
            EmitDetailRecordTest(
                0,
                tag.Count,
                tag.Tag,
                fail
            );
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(5);
            EmitPropagatedCatch(fail);

            return true;
        }
    }
}
