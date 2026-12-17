using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Values produced by unary external calls are opaque. Only a
        // successful guard in this function justifies a binary operand.
        private bool IsOpaqueUnaryCall(Expr.Call call, Erlang.Pattern.Variable source) =>
            MatchesVariables(call.Arguments, source)
            && (TryResolveOrdinaryCallTarget(call, out _) || call is { Module: ErlangModuleNames.Module, DynamicRemote: false }
                && !IsControlTransfer(call.Function, 1));

        private sealed record CheckedBinaryChoice(
            Expr.Call Read,
            Expr.Call Convert,
            Expr Accepted,
            Term Mismatch,
            Term Other
        );

        private CheckedBinaryChoice? ReadCheckedBinaryChoice(
            Expr expression,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable value,
            params Erlang.Pattern.Variable[] extra
        )
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call lookup, Clauses: [
                    {
                        Guard: var guard, Patterns: [Erlang.Pattern.Variable found], Body: Expr.Case
                        {
                            Value: Expr.Call convert,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Variable expected], Body: var accepted },
                            { Guard: null, Patterns: [var other], Body: var rejected }]
                        }
                    },
                    { Guard: null, Patterns: [var ignored], Body: var missing }]
                }
                || !IsWildcard(other) || !IsWildcard(ignored) || !DistinctBindings([state, key, value, found, .. extra])
                || !IsUnaryEntryTest(guard, AutoImportNames.IsBinary, found) || found.Name != expected.Name
                || !MatchesVariables(lookup.Arguments, state, key) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !IsOpaqueUnaryCall(convert, value) || !TryFoldSourceConstant(rejected, out var mismatch)
                || !TryFoldSourceConstant(missing, out var fallback))
                return null;

            return new(
                lookup,
                convert,
                accepted,
                mismatch,
                fallback
            );
        }

        private BeamSourceLocation EmitBinaryChoice(
            CheckedBinaryChoice choice,
            int failType,
            int mismatch,
            Action prepare
        )
        {
            var at = EmitBranchCall(choice.Read, location);
            SaveOutgoingX(0, 0);
            EmitProjectionTest(IsBinary, 0, failType);
            prepare();
            at = EmitBranchCall(choice.Convert, at);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(
                0,
                MatchableTypeBits,
                registerTag: YRegisterTag,
                unit: BitSyntaxDefaults.BinaryUnit
            );

            return at;
        }

        private bool TryEmitCheckedBinaryLookup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable ignored],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: var literal }, Body: var skip
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable arg, Erlang.Pattern.Variable state, Erlang.Pattern.Variable key], Body: var body }]
                || !IndependentVariables([first, unused, ignored]) || IsWildcard(first) || tested.Name != first.Name
                || !TryFoldSourceConstant(literal, out var sentinel) || !TryFoldSourceConstant(skip, out var skipped)
                || ReadCheckedBinaryChoice(
                    body,
                    state,
                    key,
                    arg
                ) is not { } choice
                || !TryFoldSourceConstant(choice.Accepted, out var success) || !choice.Mismatch.Equals(choice.Other))
                return false;

            int next = Label();
            int denied = Label();
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel);
            owner.EmitConstant(skipped, 0);
            owner.instructions.WriteByte(Return);
            Mark(next);
            EmitFrameAllocation(3, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitBinaryChoice(
                choice,
                denied,
                denied,
                () =>
            {
                ReloadOutgoingY(1, 0);
                ClearDetailSlots(1);
            }
            );
            owner.EmitConstant(success, 0);
            owner.EmitFrameReturn(2);
            Mark(denied);
            owner.EmitConstant(choice.Other, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitDeferredReceiverLookup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [{ Guard: null } row]
                || !HasUnconditionalParameters(row))
                return false;

            if (row is
                {
                    Patterns: [Erlang.Pattern.Variable root, Erlang.Pattern.Variable parameter], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable receiver } field, Expr.Variable request] } select,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: null }], Body: Expr.Variable chosen },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: var otherwise }]
                    }
                }
                && DistinctBindings(root, parameter) && IndependentVariables(tuple.Items, root, parameter)
                && IndependentVariables([any], root, parameter) && receiver.Name == root.Name && request.Name == parameter.Name
                && chosen.Name != VariableScopeNames.Wildcard && tuple.Items.Any(p => p is Erlang.Pattern.Variable v && v.Name == chosen.Name)
                && TryResolveOrdinaryCallTarget(select, out _) && TryFoldSourceConstant(otherwise, out var missing))
            {
                int empty = Label();
                int bad = Label();
                int index = tuple.Items.ToList().FindIndex(p => p is Erlang.Pattern.Variable variable && variable.Name == chosen.Name);
                owner.EmitRecordTest(
                    bad,
                    XRegisterTag,
                    0,
                    Term.A(field.Name),
                    field.Arity
                );
                EmitFrameAllocation(2, 0);
                owner.EmitTuplePart(0, field.Index, 0);
                var at = EmitBranchCall(select, location);
                EmitSingletonTupleCheck(tuple.Items.Count, empty, empty);
                owner.EmitTuplePart(1, index, 0);
                owner.EmitFrameReturn(0);
                Mark(empty);
                owner.EmitConstant(missing, 0);
                owner.EmitFrameReturn(0);
                BadRecordAt(
                    bad,
                    0,
                    field,
                    at
                );

                return true;
            }

            if (row is
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable value, Erlang.Pattern.Variable state],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.RecordAccess { Value: Expr.Variable record } access, Expr.Tuple
                        {
                            Items: [
                        Expr.Variable item, Expr.Call convert]
                        }]
                    } send
                }
                && DistinctBindings(input, value, state) && record.Name == state.Name && item.Name == input.Name
                && IsOpaqueUnaryCall(convert, value) && TryResolveOrdinaryCallTarget(send, out _))
            {
                int bad = Label();
                owner.EmitRecordTest(
                    bad,
                    XRegisterTag,
                    2,
                    Term.A(access.Name),
                    access.Arity
                );
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(convert, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTagMatchTuple(1, (YRegisterTag, 1), (XRegisterTag, 0));
                owner.EmitTuplePart(
                    0,
                    access.Index,
                    0,
                    YRegisterTag
                );
                EmitProtectedProjectionTail(send, 2, at);
                BadRecordAt(
                    bad,
                    2,
                    access,
                    CallLocation(send, at)
                );

                return true;
            }

            return false;

            void BadRecordAt(
                int label,
                int register,
                Expr.RecordAccess projection,
                BeamSourceLocation previous
            )
            {
                Mark(label);
                var origin = new BeamSourceLocation(projection.PreprocessorFile ?? location.File, projection.SourceLine);
                if (origin.Line > 0 && origin != previous)
                    owner.EmitLine(origin);

                owner.Op(BadRecord, XRegisterTag, register);
            }
        }

        private void EmitSingletonTupleCheck(
            int width,
            int scalar,
            int invalid,
            int rest = 0
        )
        {
            owner.EmitNonemptyList(0, scalar);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                rest
            );
            EmitTupleArityGuard(1, width, invalid);
            EmitProjectionTest(IsNil, rest, invalid);
        }

        private bool TryEmitPreservedProbeInputs(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 1 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null } row] || !IndependentVariables(row.Patterns) || row.Patterns.Any(IsWildcard))
                return false;

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int n = args.Length;
            if (row.Body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable named, Value: Expr.Call source },
                Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal precondition], Body: var fixedValue },
                        { Guard: null, Patterns: [var any], Body: Expr.Catch { Operand: Expr.Call stop } }]
                    }]
                }
                && DistinctBindings([named, .. args]) && IsWildcard(any) && MatchesVariables(source.Arguments, args)
                && MatchesVariables(query.Arguments, named) && MatchesVariables(stop.Arguments, args)
                && TryFoldSourceConstant(fixedValue, out var empty)
                && new[] { source, query, stop }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
            {
                int more = Label();
                int caught = Label();
                EmitFrameAllocation(n, n + 1);
                EmitFrameInitialization(n, n + 1);
                for (int i = n - 1; i >= 0; i--)
                    SaveOutgoingX(i, n - 1 - i);

                var at = EmitBranchCall(source, location);
                at = EmitBranchCall(query, at);
                owner.Op(ExactEqualTest, LabelTag, more);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(precondition.Value);
                owner.EmitConstant(empty, 0);
                owner.EmitFrameReturn(n + 1);
                Mark(more);
                owner.Op(CatchEnter, YRegisterTag, n);
                owner.Operand(LabelTag, caught);
                ReloadAll(n);
                EmitFrameInitialization(0, n);
                EmitBranchCall(stop, at);
                Mark(caught);
                owner.Op(CatchEnd, YRegisterTag, n);
                owner.EmitFrameReturn(n + 1);

                return true;
            }

            if (row.Body is not Expr.Case
                {
                    Value: Expr.Call lookup, Clauses: [
                    { Guard: var guard, Patterns: [Erlang.Pattern.Variable data], Body: var result },
                    { Guard: null, Patterns: [var shape], Body: Expr.Call send }]
                }
                || !DistinctBindings([data, .. args]) || !IsUnaryEntryTest(guard, AutoImportNames.IsBinary, data)
                || ReadEventRecord(shape) is not { Alias: null, Fields.Count: 0 } record
                || !TryFoldSourceConstant(result, out var literal) || !MatchesVariables(send.Arguments, args)
                || !TryResolveOrdinaryCallTarget(send, out _) || lookup.Arguments.Count >= FirstReservedXRegister
                || ReadEntryCall(lookup, args.Select(arg => arg.Name).ToArray()) is not { } step)
                return false;

            int accept = Label();
            int invalid = Label();
            EmitFrameAllocation(n, n);
            for (int i = n - 1; i >= 0; i--)
                SaveOutgoingX(i, n - 1 - i);

            EmitEntryCall(step);
            EmitProjectionTest(IsBinary, 0, accept);
            owner.EmitConstant(literal, 0);
            owner.EmitFrameReturn(n);
            Mark(accept);
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                invalid
            );
            ReloadAll(n);
            EmitProtectedProjectionTail(send, n, CallLocation(lookup, location));
            Mark(invalid);
            EmitCaseEnd(null);

            return true;

            void ReloadAll(int count)
            {
                for (int i = 0; i < count; i++)
                    ReloadOutgoingY(i, count - 1 - i);
            }
        }
    }
}
