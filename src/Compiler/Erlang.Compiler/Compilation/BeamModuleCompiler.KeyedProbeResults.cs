using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record KeyedProbe(
            Expr.Call Call,
            Term Key,
            Atom Tag,
            Atom? Missing,
            Term? Default
        );

        private Atom? ReadProbeFailure(Expr.Call call, Atom tag)
        {
            Atom? error = null;
            bool tuple = false;
            if (call.DynamicRemote || !HasFixedCallResult(
                call,
                result =>
            {
                if (result is Expr.Literal { Value: Atom atom } && (error is null || atom.Equals(error)))
                {
                    error = atom;

                    return true;
                }
                if (result is Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, _] } && key.Equals(tag))
                {
                    tuple = true;

                    return true;
                }

                return false;
            }
            ))
            {
                return null;
            }

            return tuple ? error : null;
        }

        private KeyedProbe? ReadKeyedProbe(Expr expression, string input, Atom tag)
        {
            if (expression is not Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [
                    Expr.Literal key, Expr.Variable source, ..]
                } call || source.Name != input)
            {
                return null;
            }
            if (call.Arguments.Count == 2)
            {
                return ReadProbeFailure(call, tag) is { } missing ? new(
                    call,
                    key.Value,
                    tag,
                    missing,
                    null
                ) : null;
            }
            if (call.Arguments.Count != 3 || !TryFoldSourceConstant(call.Arguments[2], out var seed)
                || !localFunctions.TryGetValue((call.Function, 3), out var wrapper) || owner.IsDeclaredNative((call.Function, 3))
                || wrapper.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable values,
                        Erlang.Pattern.Variable fallback], Body: Expr.Case
                        {
                            Value: Expr.Call lookup, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable alternative] }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable found], Body: Expr.Variable same }]
                        }
                    }]
                || !DistinctBindings(
                    first,
                    values,
                    fallback,
                    found
                ) || !MatchesVariables(lookup.Arguments, first, values)
                || !tag.Equals(success) || same.Name != found.Name || alternative.Name != fallback.Name
                || ReadProbeFailure(lookup, tag) is not { } error || !error.Equals(absent))
            {
                return null;
            }

            return new(
                call,
                key.Value,
                tag,
                null,
                seed
            );
        }

        private sealed record ProbeGroup(
            KeyedProbe Selector,
            Erlang.Pattern.Variable Input,
            Erlang.Pattern.Variable Binding,
            Expr[] Steps,
            ColumnListCall Report,
            Term Success,
            ColumnListCall Otherwise,
            Term Failure
        );

        private ProbeGroup? ReadProbeGroup(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: var select, Clauses: [
                        {
                            Guard: var check, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Variable values]
                            }], Body: Expr.Sequence { Items: [.., var emit, var pass] } actions
                        },
                        { Guard: null, Patterns: [var any], Body: Expr.Sequence { Items: [var missing, var fail] } }]
                    }
                }]
                || !DistinctBindings(input, values) || !IsWildcard(any) || !IsUnaryEntryTest(check, AutoImportNames.IsList, values)
                || ReadKeyedProbe(select, input.Name, tag) is not { Missing: not null } selector
                || ReadColumnList(emit, 1, actions.Items.Count - 2) is not { } report
                || ReadColumnList(missing, 1, 0) is not { } otherwise
                || !TryFoldSourceConstant(pass, out var result) || !TryFoldSourceConstant(fail, out var fallback))
            {
                return null;
            }

            return new(
                selector,
                input,
                values,
                actions.Items.SkipLast(2).ToArray(),
                report,
                result,
                otherwise,
                fallback
            );
        }

        private BeamSourceLocation EmitKeyedProbe(
            KeyedProbe probe,
            int? slot,
            BeamSourceLocation at,
            bool kill = false,
            bool save = false
        )
        {
            if (slot is int index)
            {
                ReloadOutgoingY(index, 1);
                if (save)
                {
                    SaveOutgoingX(0, index);
                }
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            if (probe.Default is { } value)
            {
                owner.EmitConstant(value, 2);
            }
            if (kill)
            {
                owner.EmitSlotKills([slot!.Value]);
            }
            owner.EmitConstant(probe.Key, 0);

            return EmitBranchCall(probe.Call, at);
        }

        private BeamSourceLocation EmitProbeEntry(ProbeGroup plan, int frame, int failure)
        {
            EmitFrameAllocation(1, frame);
            EmitFrameInitialization(0, frame);
            var at = EmitKeyedProbe(plan.Selector, null, location);
            owner.Op(IsTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                frame - 1
            );
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(YRegisterTag, frame - 1);

            return at;
        }

        private void EmitProbeReturn(
            ColumnListCall call,
            Term value,
            int frame,
            BeamSourceLocation at
        )
        {
            if (call.Values.Count == 0)
            {
                owner.EmitConstant(Nil.Value, 1);
            }
            else
            {
                EmitRangeTrim(frame, 0);
                frame = 0;
            }
            owner.EmitConstant(call.Prefix[0], 0);
            EmitBranchCall(call.Call, at);
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitProbePair(FunctionDefinition function)
        {
            if (ReadProbeGroup(function) is not
                {
                    Steps: [
                    Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom a }, Erlang.Pattern.Variable left] }, Value: var one },
                    Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom b }, Erlang.Pattern.Variable right] }, Value: var two }]
                } group
                || !DistinctBindings(
                    group.Input,
                    group.Binding,
                    left,
                    right
                ) || !MatchesVariables(group.Report.Values, left, right)
                || ReadKeyedProbe(one, group.Binding.Name, a) is not { Default: not null } first
                || ReadKeyedProbe(two, group.Binding.Name, b) is not { Default: not null } second)
            {
                return false;
            }
            int failure = Label();
            var at = EmitProbeEntry(group, 1, failure);
            at = EmitKeyedProbe(first, 0, at);
            at = EmitKeyedProbe(
                second,
                0,
                at,
                save: true
            );
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            EmitProbeReturn(
                group.Report,
                group.Success,
                1,
                at
            );
            Mark(failure);
            EmitProbeReturn(
                group.Otherwise,
                group.Failure,
                1,
                location
            );

            return true;
        }

        private sealed record GuardedProbe(
            KeyedProbe Entry,
            byte Test,
            Expr.Call? Convert,
            Term Fallback
        );

        private GuardedProbe? ReadGuardedProbe(
            Expr.Case choice,
            bool protect,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable[] bound
        )
        {
            if (choice.Clauses is not [
                {
                    Guard: var check, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                    }], Body: var supplied
                },
                { Guard: null, Patterns: [var skip], Body: var fallback }]
                || !IsWildcard(skip) || !TryFoldSourceConstant(fallback, out var constant)
                || !DistinctBindings([.. bound, value]) || protect != (choice.Value is Expr.Catch))
            {
                return null;
            }
            var query = choice.Value is Expr.Catch guarded ? guarded.Operand : choice.Value;
            if (ReadKeyedProbe(query, input.Name, tag) is not { Missing: not null } entry)
            {
                return null;
            }
            if (IsUnaryEntryTest(check, AutoImportNames.IsList, value) && supplied is Expr.Variable same && same.Name == value.Name)
            {
                return new(
                    entry,
                    IsList,
                    null,
                    constant
                );
            }
            if (supplied is not Expr.Call transform || !MatchesVariables(transform.Arguments, value)
                || !TryResolveOrdinaryCallTarget(transform, out var module))
            {
                return null;
            }
            byte opcode = IsUnaryEntryTest(check, AutoImportNames.IsInteger, value) ? IsInteger
                : IsUnaryEntryTest(check, AutoImportNames.IsAtom, value) ? IsAtom : (byte)0;

            return opcode == 0 ? null : new(
                entry,
                opcode,
                transform with { Module = module },
                constant
            );
        }

        private bool TryEmitGuardedProbeList(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable source] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable first, Value: Expr.Case
                            {
                                Value: Expr.Catch { Operand: Expr.Call invoke }, Clauses: [
                                { Guard: var isList, Patterns: [Erlang.Pattern.Variable values], Body: Expr.Case inner },
                                { Guard: null, Patterns: [var missing], Body: var fallback }]
                            }
                        }, .., var emit, var output]
                    } body
                }]
                || !DistinctBindings(receiver, source, first) || !DistinctBindings(receiver, source, values)
                || !IsUnaryEntryTest(isList, AutoImportNames.IsList, values) || !IsWildcard(missing)
                || ReadFixedApply(invoke) is not (Expr.Variable from, Expr.Literal { Value: Atom member }, []) || from.Name != receiver.Name
                || ReadGuardedProbe(
                    inner,
                    true,
                    values,
                    [receiver, source, values]
                ) is not { } initial
                || !TryFoldSourceConstant(fallback, out var empty) || !empty.Equals(initial.Fallback)
                || !TryFoldSourceConstant(output, out var result) || ReadColumnList(emit, 1, body.Items.Count - 1) is not { } report)
            {
                return false;
            }
            int count = body.Items.Count - 2;
            if (count < 3 || count >= FirstReservedXRegister)
            {
                return false;
            }
            var bound = new List<Erlang.Pattern.Variable> { receiver, source, first };
            var entries = new List<GuardedProbe> { initial };
            for (int i = 1; i < count; ++i)
            {
                if (body.Items[i] is not Expr.Match { Pattern: Erlang.Pattern.Variable bind, Value: Expr.Case choice }
                    || !DistinctBindings([.. bound, bind]) || ReadGuardedProbe(
                        choice,
                        false,
                        source,
                        bound.ToArray()
                    ) is not { } probe)
                {
                    return false;
                }
                bound.Add(bind);
                entries.Add(probe);
            }

            int frame = count + 1;
            int left = count - 2;
            int right = count - 3;
            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [receiver.Name] = left };
            for (int i = 0; i < count; ++i)
            {
                slots.Add(bound[i + 2].Name, i == count - 1 ? -1 : i < 2 ? count - i : count - i - 2);
            }
            if (report.Values.Any(value => value is not Expr.Variable input || !slots.ContainsKey(input.Name)))
            {
                return false;
            }
            var layout = report.Values.Cast<Expr.Variable>().Select(value => slots[value.Name]).ToArray();
            if (layout[^1] >= 0 || layout.SkipLast(1).Any(index => index < 0))
            {
                return false;
            }
            int outer = Label();
            int nested = Label();
            owner.EmitTupleCheck(0, 2, failure);
            EmitFrameAllocation(1, frame);
            owner.EmitSlotKills([.. Enumerable.Range(0, right), count - 1]);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                left
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                right
            );
            EnterCatch(count, outer);
            owner.EmitConstant(member, 1);
            ReloadOutgoingY(left, 0);
            var at = EmitPreparedApply(
                invoke,
                0,
                null,
                location
            );
            EndCatch(count, outer);

            for (int i = 0; i < count; ++i)
            {
                int absent = Label();
                int join = Label();
                int target = slots[bound[i + 2].Name];
                var probe = entries[i];
                if (i == 0)
                {
                    owner.Op(IsList, LabelTag, absent);
                    owner.Operand(XRegisterTag, 0);
                    EnterCatch(count - 1, nested);
                    at = EmitKeyedProbe(probe.Entry, null, at);
                    EndCatch(count - 1, nested);
                    owner.EmitRecordTest(
                        absent,
                        XRegisterTag,
                        0,
                        probe.Entry.Tag,
                        2
                    );
                }
                else
                {
                    at = EmitKeyedProbe(
                        probe.Entry,
                        right,
                        at,
                        kill: i == count - 1
                    );
                    owner.Op(IsTuple, LabelTag, absent);
                    owner.EmitTypedRegister(0, LocalAtomOrTupleType);
                }
                owner.EmitTuplePart(0, 1, 0);
                owner.Op(probe.Test, LabelTag, absent);
                owner.Operand(XRegisterTag, 0);
                if (probe.Convert is { } convert)
                {
                    at = EmitBranchCall(convert, at);
                }
                if (target >= 0)
                {
                    SaveOutgoingX(0, target);
                }
                JumpTo(join);
                Mark(absent);
                owner.EmitConstant(probe.Fallback, Math.Max(0, target), target < 0 ? XRegisterTag : YRegisterTag);
                Mark(join);
            }
            EmitOwnedRecordHeap(layout.Length * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int i = layout.Length - 2; i >= 0; --i)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, layout[i]), 0, i == 0 ? 1 : 0);
            }
            EmitProbeReturn(
                report,
                result,
                frame,
                at
            );

            return true;
        }
    }
}
