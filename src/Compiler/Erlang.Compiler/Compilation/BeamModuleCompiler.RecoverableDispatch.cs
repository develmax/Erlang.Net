using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecoveryArm(
            Atom Tag,
            Atom? Expected,
            Atom? Projection,
            EntryCall[] Calls,
            bool Protected
        );

        private sealed record RecoveryWide(Atom[] Fields, EntryCall Tail);

        private static Atom? ReadDiscardedException(Expr.Try attempt, Term fallback)
        {
            return attempt is
            {
                After: null, Catches: [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom kind }, var reason, var trace]
                    }],
                    Body: var body
                }]
            } && IsEffectWildcard(reason) && IsEffectWildcard(trace)
                && TryFoldSourceConstant(body, out var value) && fallback.Equals(value) ? kind : null;
        }

        private EntryCall? ReadClosedRecoveryCall(Expr expression) =>
            expression is Expr.Call call && TryReadStartConstants(call, out _) ? ReadEntryCall(call, []) : null;

        private RecoveryArm? ReadRecoveryArm(
            Erlang.Pattern.Tuple pattern,
            Expr body,
            Atom caught,
            Term fallback
        )
        {
            if (pattern.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, var field])
            {
                return null;
            }

            Atom? expected = null;
            Atom? projection = null;
            Erlang.Pattern.Variable? argument = null;
            switch (field)
            {
                case Erlang.Pattern.Literal { Value: Atom constant }:
                    expected = constant;
                    break;
                case Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value]
                } when !IsWildcard(value):
                    projection = key;
                    argument = value;
                    break;
                case Erlang.Pattern.Variable or Erlang.Pattern.Any:
                    break;
                default:
                    return null;
            }

            if (body is Expr.Try { Clauses: [] } attempt)
            {
                return projection is null && caught.Equals(ReadDiscardedException(attempt, fallback))
                    && ReadClosedRecoveryCall(attempt.Body) is { } invoke
                        ? new(
                            tag,
                            expected,
                            null,
                            [invoke],
                            true
                        ) : null;
            }

            var calls = new List<EntryCall>();
            IReadOnlyList<Expr> steps = body is Expr.Sequence sequence ? sequence.Items : [body];
            foreach (var step in steps)
            {
                if (calls.Count == 0 && argument is not null)
                {
                    if (step is not Expr.Call { Arguments: [var prefix, Expr.Variable item] } apply || item.Name != argument.Name
                        || !TryFoldSourceConstant(prefix, out var first)
                        || !TryResolveOrdinaryCallTarget(apply, out var module))
                    {
                        return null;
                    }
                    calls.Add(new(
                        apply,
                        module,
                        [],
                        [(0, first)]
                    ));
                }
                else if (ReadClosedRecoveryCall(step) is { } call)
                {
                    calls.Add(call);
                }
                else
                {
                    return null;
                }
            }

            return calls.Count > (argument is null ? 0 : 1)
                ? new(
                    tag,
                    expected,
                    projection,
                    calls.ToArray(),
                    false
                ) : null;
        }

        private static bool HasSameRecoveryTarget(EntryCall left, EntryCall right) =>
            left.Module == right.Module && left.Call.Function == right.Call.Function
            && left.Call.Arguments.Count == right.Call.Arguments.Count && left.Constants.SequenceEqual(right.Constants);

        private void EmitRecoveryTail(EntryCall target, BeamSourceLocation previous)
        {
            EmitEntryCallArguments(target);
            EmitPreparedFrameTail(target, previous, 3);
        }

        private void EmitRecoveryArm(
            RecoveryArm arm,
            int fallback,
            BeamSourceLocation previous,
            Atom caught,
            int reraised,
            int ignored
        )
        {
            if (arm.Expected is not null)
            {
                owner.EmitAtomTest(1, arm.Expected.Name, fallback);
            }
            if (arm.Projection is not null)
            {
                EmitDetailRecordTest(
                    1,
                    2,
                    arm.Projection,
                    fallback
                );
                owner.EmitTuplePart(1, 1, 1);
            }

            if (arm.Protected)
            {
                // The original try token is dead before matching of-clauses,
                // so the nested handler can reuse its slot.
                int handler = Label();
                owner.Op(TryEnter, YRegisterTag, 2);
                owner.Operand(LabelTag, handler);
                EmitEntryCall(arm.Calls[0], previous);
                EmitNormalTryReturn(2, 3, handler);
                owner.EmitAtomTest(
                    0,
                    caught.Name,
                    reraised,
                    AtomTypeBits
                );
                JumpTo(ignored);

                return;
            }

            foreach (var effect in arm.Calls.SkipLast(1))
            {
                EmitEntryCall(effect, previous);
                previous = CallLocation(effect.Call, previous);
            }
            EmitRecoveryTail(arm.Calls[^1], previous);
        }

        // Different tuple widths are disjoint. In each pair group, test the
        // tag before looking at its argument. Repeated tags need an ordered
        // decision tree rather than a value switch and are rejected here.
        private Action<int, int>? PlanRecoveryCases(
            IReadOnlyList<Clause> rows,
            Atom caught,
            Term fallback,
            BeamSourceLocation previous
        )
        {
            if (rows is not [..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom group }, Erlang.Pattern.Variable reason]
                    }], Body: var body
                }] || IsWildcard(reason) || ReadProtectedCallReport(body, reason) is not { } report)
            {
                return null;
            }

            var pairs = new SortedDictionary<Atom, RecoveryArm>(AtomDispatchOrder);
            var wide = new SortedDictionary<int, RecoveryWide>();
            foreach (var row in rows.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom outer }, Erlang.Pattern.Tuple detail]
                        }]
                    } || !group.Equals(outer))
                {
                    return null;
                }

                if (detail.Items.Count == 2)
                {
                    if (ReadRecoveryArm(
                        detail,
                        row.Body,
                        caught,
                        fallback
                    ) is not { } arm || !pairs.TryAdd(arm.Tag, arm))
                    {
                        return null;
                    }
                }
                else if (detail.Items.Count > 2 && detail.Items.All(item => item is Erlang.Pattern.Literal { Value: Atom })
                    && ReadClosedRecoveryCall(row.Body) is { } target)
                {
                    var fields = detail.Items.Cast<Erlang.Pattern.Literal>().Select(item => (Atom)item.Value).ToArray();
                    if (!wide.TryAdd(fields.Length, new(fields, target)))
                    {
                        return null;
                    }
                }
                else
                {
                    return null;
                }
            }
            if (pairs.Count < 2 || wide.Count == 0)
            {
                return null;
            }

            return (reraised, ignored) =>
            {
                int other = Label();
                int pair = Label();
                var alternatives = pairs.Select(p => (p.Key, Arm: p.Value, Destination: Label())).ToArray();
                var fixedRows = wide.Select(p => (Width: p.Key, Arm: p.Value, Destination: Label())).ToArray();
                owner.EmitTupleArityDispatch(other, [(2, pair), .. fixedRows.Select(row => (row.Width, row.Destination))], 2);
                foreach (var row in fixedRows.Reverse())
                {
                    Mark(row.Destination);
                    for (int i = 0; i < row.Arm.Fields.Length; i++)
                    {
                        owner.EmitTuplePart(2, i, 0);
                        owner.EmitAtomTest(0, row.Arm.Fields[i].Name, other);
                    }

                    // Share a complete tail, never jump into a residual
                    // field guard or across the boundary of a try.
                    var shared = alternatives.FirstOrDefault(item => item.Arm is
                    { Expected: null, Projection: null, Protected: false, Calls.Length: 1 }
                        && HasSameRecoveryTarget(item.Arm.Calls[0], row.Arm.Tail));
                    if (shared.Arm is null)
                    {
                        EmitRecoveryTail(row.Arm.Tail, previous);
                    }
                    else
                    {
                        JumpTo(shared.Destination);
                    }
                }

                Mark(pair);
                owner.EmitTuplePart(2, 0, 0);
                owner.EmitTuplePart(2, 1, 1);
                EmitAtomMatrixSelection(0, other, alternatives.Select(arm => (arm.Key, arm.Destination)));
                foreach (var arm in alternatives.Reverse())
                {
                    Mark(arm.Destination);
                    EmitRecoveryArm(
                        arm.Arm,
                        other,
                        previous,
                        caught,
                        reraised,
                        ignored
                    );
                }
                Mark(other);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(report.Call, previous);
                foreach (var follow in report.Following)
                {
                    EmitEntryCall(follow, at);
                    at = CallLocation(follow.Call, at);
                }
                owner.EmitConstant(report.Result, 0);
                owner.EmitFrameReturn(3);
            };
        }

        private bool TryEmitRecoverableDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Sequence
                        {
                            Items: [
                        ..,
                        Expr.Case
                            {
                                Value: Expr.Call { Arguments: [] } select,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom enabled }],
                                    Body: Expr.Try
                                    {
                                        Body: var initial,
                                        Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Literal { Value: Atom expected }]
                                            }],
                                            Body: var accepted
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple shape],
                                            Body: Expr.Sequence { Items: [Expr.Call notify, var next] }
                                        },
                                            ..,
                                        {
                                            Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom error }, _]
                                            }]
                                        }] rows
                                    } attempt
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom disabled }], Body: var empty },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable receiver], Body: Expr.Try other }]
                            }] steps
                        }
                    }] || !HasOrdinaryClosedTryTarget(select)
                || ReadMaskedAtomChoice(localFunctions[(select.Function, 0)]) is null
                || enabled.Equals(disabled) || ok.Equals(error)
                || !TryFoldSourceConstant(empty, out var fallback) || ReadDiscardedException(attempt, fallback) is not { } caught
                || ReadClosedRecoveryCall(initial) is not { } read || ReadClosedRecoveryCall(accepted) is not { } success
                || ReadTaggedPairProjection(shape, notify, null) is not { } projection
                || ReadClosedRecoveryCall(next) is not { } following
                || PlanProviderApply(other, receiver, null) is not { } apply)
            {
                return false;
            }

            var before = new List<EntryCall>();
            foreach (var step in steps.SkipLast(1))
            {
                if (ReadClosedRecoveryCall(step) is not { } call)
                {
                    return false;
                }
                before.Add(call);
            }

            var protectedAt = CallLocation(read.Call, location);
            if (PlanRecoveryCases(
                rows.Skip(2).ToArray(),
                caught,
                fallback,
                protectedAt
            ) is not { } recover)
            {
                return false;
            }

            int present = Label();
            int absent = Label();
            int dynamicArm = Label();
            int handler = Label();
            int unmatched = Label();
            int reraised = Label();
            int projected = Label();
            int pair = Label();
            int exact = Label();
            int grouped = Label();
            EmitGeneralFrame(0, 0, 3);
            var at = location;
            foreach (var effect in before)
            {
                EmitEntryCall(effect, at);
                at = CallLocation(effect.Call, at);
            }
            at = EmitBranchCall(select, at);
            SaveOutgoingX(0, 1);
            EmitAtomMatrixSelection(
                0,
                dynamicArm,
                new[] { (enabled, present), (disabled, absent) }.OrderBy(item => item.Item1, AtomDispatchOrder),
                AtomTypeBits
            );
            Mark(present);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, handler);
            EmitFrameInitialization(1, 2);
            EmitEntryCall(read, at);
            owner.Op(TryEnd, YRegisterTag, 2);
            owner.EmitTupleArityDispatch(unmatched, [(2, pair), (shape.Items.Count, projected)]);
            Mark(projected);
            var reported = EmitTaggedPairProjection(
                projection,
                unmatched,
                protectedAt,
                checkedWidth: true
            );
            EmitRecoveryTail(following, reported);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(
                1,
                unmatched,
                new[] { (ok, exact), (error, grouped) }.OrderBy(item => item.Item1, AtomDispatchOrder)
            );
            Mark(exact);
            owner.EmitAtomTest(2, expected.Name, unmatched);
            EmitRecoveryTail(success, protectedAt);
            Mark(grouped);
            recover(reraised, absent);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 2);
            owner.Op(ExactNotEqualTest, LabelTag, absent);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(caught);
            Mark(reraised);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(absent);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(3);
            Mark(dynamicArm);
            apply();
            Mark(unmatched);
            if (attempt.SourceLine != 0)
            {
                owner.EmitLine(new(attempt.PreprocessorFile ?? location.File, attempt.SourceLine));
            }
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
