using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedReductions(FunctionDefinition function, int failure)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            return function.Arity switch
            {
                1 when function.Clauses is [{ Guard: null } row] =>
                    TryEmitProjectedCallProduct(row) || TryEmitJoinedFieldCalls(row, failure) || TryEmitHeadSeed(row, failure),
                2 => TryEmitHeadReduction(function, failure) || TryEmitContinuationReduction(function, failure),
                3 => TryEmitReprobedCursor(function),
                _ => false
            };
        }

        private sealed record ColumnApplication(int Field, Expr.Call Call);

        // beam_ssa_opt:filter_gc_deflocs/5. When multiple projections
        // would survive a call, sink the projections, retaining the
        // aggregate as the sole root until the final extraction. Tuple
        // width must be proved at every returning exit of the producer.
        private bool TryEmitProjectedCallProduct(Clause row)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Tuple columns, Value: Expr.Call producer },
                            var product]
                    }
                }
                || IsWildcard(input) || !MatchesVariables(producer.Arguments, input)
                || !HasOrdinaryClosedTryTarget(producer) || !HasFixedTupleCallResult(producer, columns.Items.Count)
                || !IndependentVariables(columns.Items, input)
                || ReadProjectionFields(product) is not { Count: >= 3 } output)
            {
                return false;
            }

            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < columns.Items.Count; i++)
            {
                if (!IsWildcard(columns.Items[i]))
                {
                    positions.Add(((Erlang.Pattern.Variable)columns.Items[i]).Name, i);
                }
            }

            var calls = new List<ColumnApplication>();
            var fields = new List<(Term? Constant, int Result)>();
            foreach (var cell in output)
            {
                if (TryFoldSourceConstant(cell, out var literal))
                {
                    fields.Add((literal, -1));
                }
                else if (cell is Expr.Call { Arguments: [Expr.Variable argument] } call
                    && positions.Remove(argument.Name, out int field) && BindColumnCall(ref call))
                {
                    fields.Add((null, calls.Count));
                    calls.Add(new(field, call));
                }
                else
                {
                    return false;
                }
            }

            if (calls.Count < 3 || calls.Count >= FirstReservedXRegister)
            {
                return false;
            }

            int slots = calls.Count - 1;
            int root = slots - 1;
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, slots);
            var at = EmitBranchCall(producer, location);
            for (int step = 0; step < calls.Count; step++)
            {
                var part = calls[step];
                if (step == 0)
                {
                    owner.EmitTuplePart(0, part.Field, 1);
                    SaveOutgoingX(0, root);
                }
                else
                {
                    owner.EmitTuplePart(
                        root,
                        part.Field,
                        1,
                        YRegisterTag
                    );
                    SaveOutgoingX(0, ResultSlot(step - 1));
                }

                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(part.Call, at);
            }

            EmitOwnedRecordHeap(fields.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var field in fields)
            {
                if (field.Constant is { } constant)
                {
                    owner.LiteralOperand(constant);
                }
                else if (field.Result == calls.Count - 1)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, ResultSlot(field.Result));
                }
            }

            owner.EmitFrameReturn(slots);

            return true;

            int ResultSlot(int index) => index == slots - 1 ? root : root - index - 1;
        }

        // With only one field crossing a potentially recursive call
        // there is no saving from sinking it. Project both immediately
        // and reuse the saved field slot for the first call's result.
        private bool TryEmitJoinedFieldCalls(Clause row, int failure)
        {
            if (row.Patterns is not [var pattern] || ReadEventRecord(pattern) is not { Alias: null } record
                || row.Body is not Expr.Call
                {
                    Arguments: [
                        Expr.Call { Arguments: [Expr.Variable first] } left,
                        Expr.Call { Arguments: [Expr.Variable second] } right]
                } combine
                || !record.Fields.TryGetValue(first.Name, out int a) || !record.Fields.TryGetValue(second.Name, out int b)
                || first.Name == second.Name || !BindColumnCall(ref left) || left.Module == ErlangModuleNames.Module
                || !BindColumnCall(ref right) || !BindColumnCall(ref combine))
            {
                return false;
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                record.Tag,
                record.Count
            );
            EmitFrameAllocation(1, 1);
            owner.EmitTuplePart(0, a, 1);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                b,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(left, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(right, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(combine, 1, at);

            return true;
        }

        private bool TryEmitHeadSeed(Clause row, int failure)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Call forward
                }
                || !DistinctBindings(first, rest) || !MatchesVariables(forward.Arguments, rest, first)
                || !HasOrdinaryClosedTryTarget(forward))
            {
                return false;
            }

            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitPreparedTail(forward, location);

            return true;
        }

        private bool TryEmitHeadReduction(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable final], Body: Expr.Variable result },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable accumulator],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable reduced, Value: Expr.Call step }, Expr.Call next]
                    }
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(final) || final.Name != result.Name
                || !DistinctBindings(
                    head,
                    tail,
                    accumulator,
                    reduced
                )
                || !MatchesVariables(step.Arguments, head, accumulator) || !BindColumnCall(ref step)
                || !MatchesVariables(next.Arguments, tail, reduced) || next.Function != function.Name
                || !HasOrdinaryClosedTryTarget(next))
            {
                return false;
            }

            bool proper = owner.ReadOutcomeRows()?.Proves((function.Name, function.Arity), 0, nonempty: false) == true;
            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(2, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(step, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(next, 1, at);
            Mark(end);
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, 0, failure);
            }

            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // Group the tuple before the disjoint atom alternative. The
        // continuation must survive the reduction, and its now-dead slot
        // then retains the reduction result across the next producer.
        private bool TryEmitContinuationReduction(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom terminal }, Erlang.Pattern.Variable acc],
                    Body: Expr.Variable returned
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable batch, Erlang.Pattern.Variable more] },
                        Erlang.Pattern.Variable seed],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call
                            {
                                Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable initial, Expr.Variable values]
                            } reduce
                        },
                            Expr.Call { Arguments: [Expr.Call resume, Expr.Variable state] } recur]
                    }
                }]
                || IsWildcard(acc) || returned.Name != acc.Name || !DistinctBindings(
                    batch,
                    more,
                    seed,
                    updated
                )
                || seed.Name != initial.Name || values.Name != batch.Name || state.Name != updated.Name
                || !MatchesVariables(resume.Arguments, more) || !BindColumnCall(ref resume) || !BindColumnCall(ref reduce)
                || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur) || parentFunction is null)
            {
                return false;
            }

            var environment = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [batch.Name] = Nil.Value,
                [more.Name] = Nil.Value,
                [seed.Name] = Nil.Value
            };
            if (ClosureCaptures.Capture(callback, environment).Count != 0)
            {
                return false;
            }

            int done = Label();
            owner.Op(IsTuple, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(0, 2, 1);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            EmitGeneralClosure(callback, heapChecked: true, destination: 2);
            owner.EmitTuplePart(0, 0, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            var at = EmitBranchCall(reduce, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(resume, at);
            ReloadOutgoingY(0, 1);
            EmitProtectedProjectionTail(recur, 1, at);
            Mark(done);
            owner.EmitAtomTest(0, terminal.Name, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // An apparent end marker does not imply that the source is
        // exhausted. Probe again before committing to the final effect.
        // The cursor step must run before the potentially destructive read.
        // beam_ssa_type substitutes a singleton on normal return. Keep the
        // call even when its result needs no live register across another call.
        private Term? ReadNormalCursorResult(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call) || owner.ModuleOptimizationDisabled
                || !owner.SsaTypeInferenceEnabled || owner.OnLoadFunction is not null
                || localFunctions[(call.Function, call.Arguments.Count)] is not { IsInlineFailure: false } producer)
            {
                return null;
            }

            var returning = producer.Clauses.Where(clause =>
                clause.Body is not Expr.Call
                {
                    Function: AutoImportNames.Exit or AutoImportNames.Error or AutoImportNames.Throw,
                    Arguments.Count: 1
                } exit || !owner.ResolvesErlangBif(exit)).ToArray();

            var value = ReadClauses(returning);

            return value is Atom or Nil or Integer ? value : null;
        }

        private bool TryEmitReprobedCursor(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Literal sentinel, Erlang.Pattern.Variable source, Erlang.Pattern.Variable destination],
                    Body: Expr.Case
                    {
                        Value: Expr.Call probe,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal empty],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Literal closed, Value: Expr.Call finish } close,
                                    Expr.Variable result]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable current], Body: Expr.Call resume }]
                    }
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable from, Erlang.Pattern.Variable to],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call advance },
                            Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call read },
                            Expr.Match { Pattern: Erlang.Pattern.Literal written, Value: Expr.Call write } check,
                            Expr.Call recur]
                    }
                }]
                || !DistinctBindings(source, destination, current) || !DistinctBindings(
                    key,
                    from,
                    to,
                    next,
                    data
                )
                || !MatchesVariables(probe.Arguments, source) || !MatchesVariables(finish.Arguments, source)
                || result.Name != destination.Name || !MatchesVariables(
                    resume.Arguments,
                    current,
                    source,
                    destination
                )
                || !MatchesVariables(advance.Arguments, from, key) || !MatchesVariables(read.Arguments, from, key)
                || !MatchesVariables(write.Arguments, to, data) || !MatchesVariables(
                    recur.Arguments,
                    next,
                    from,
                    to
                )
                || !BindColumnCall(ref probe) || !BindColumnCall(ref finish) || !BindColumnCall(ref advance)
                || !BindColumnCall(ref read) || !BindColumnCall(ref write)
                || resume.Function != function.Name || !HasOrdinaryClosedTryTarget(resume)
                || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur))
            {
                return false;
            }

            int restart = Label();
            int step = Label();
            int badClose = Label();
            int badWrite = Label();
            EmitColumnComparison(0, sentinel.Value, step);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(probe, location);
            EmitColumnComparison(0, empty.Value, restart);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(finish, at);
            EmitColumnComparison(0, closed.Value, badClose);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(restart);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitProtectedProjectionTail(resume, 2, at);
            Mark(step);
            EmitBranchFrame(3, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(advance, location);
            Term? fixedNext = ReadNormalCursorResult(advance);
            if (fixedNext is null)
            {
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                SaveOutgoingX(0, 2);
                owner.MoveToX0(XRegisterTag, 2);
            }
            else
            {
                ReloadOutgoingY(2, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, 2);
                ReloadOutgoingY(0, 0);
            }
            at = EmitBranchCall(read, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            int targetSlot = fixedNext is null ? 0 : 1;
            ReloadOutgoingY(targetSlot, 0);
            at = EmitBranchCall(write, at);
            EmitColumnComparison(0, written.Value, badWrite);
            ReloadOutgoingY(targetSlot, 2);
            ReloadOutgoingY(1 - targetSlot, 1);
            if (fixedNext is null)
            {
                ReloadOutgoingY(2, 0);
            }
            else
            {
                owner.EmitConstant(fixedNext, 0);
            }
            EmitProtectedProjectionTail(recur, fixedNext is null ? 3 : 2, at);
            EmitColumnMatchFailure(
                badClose,
                close,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                badWrite,
                check,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
