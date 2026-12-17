using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPreparedEffects(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                3 => TryEmitStagedReport(function),
                4 => TryEmitCapturedCursor(function, failure),
                5 => TryEmitProtectedTransfer(function),
                _ => false
            };
        }

        private bool TryEmitStagedReport(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                Erlang.Pattern.Variable input, Erlang.Pattern.Variable key, Erlang.Pattern.Variable options], Body: Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable temporary, Value: Expr.Binary
                        { Operator: ErlangOperators.Append, Left: Expr.Variable source, Right: var suffix } append
                    },
                    Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y, Expr.Variable z] } write,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom first }], Body: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable from, Expr.Variable to] } publish, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }], Body: Expr.Literal result },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var rejected }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason] }],
                            Body: var failed
                        }]
                    } choice]
                }
                }]
                || !DistinctBindings(
                    input,
                    key,
                    options,
                    temporary,
                    other
                ) || !DistinctBindings(
                    input,
                    key,
                    options,
                    temporary,
                    reason
                )
                || source.Name != key.Name || x.Name != input.Name || y.Name != temporary.Name || z.Name != options.Name
                || from.Name != temporary.Name || to.Name != key.Name || !success.Equals(result.Value)
                || !AttributeLiteral.TryNormalizeConstant(suffix, out Term end) || !TryResolveOrdinaryCallTarget(write, out _)
                || !TryResolveOrdinaryCallTarget(publish, out _) || ReadListConsumer(failed) is not { } early
                || ReadListConsumer(rejected) is not { } late || !CanReport(early, key, reason) || !CanReport(late, key, other))
            {
                return false;
            }

            int atom = Label();
            int report = Label();
            int invalid = Label();
            EmitBranchFrame(3, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(end, 1);
            var previous = location;
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            EmitAppend();
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(0, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitSlotKills([0]);
            previous = EmitBranchCall(write, previous);
            EmitCheckedPairSelector(tag, atom, invalid);
            Report(early, true);
            Mark(atom);
            owner.EmitAtomTest(0, first.Name, invalid);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([2]);
            EmitBranchCall(publish, previous);
            owner.EmitAtomTest(0, success.Name, report);
            owner.EmitFrameReturn(3);
            Mark(report);
            Report(late, false);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            bool CanReport(ListConsumer plan, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b) =>
                plan.Values is [Expr.Variable file, Expr.Variable detail] && file.Name == a.Name && detail.Name == b.Name
                && plan.Call.Module is null && entries.ContainsKey((plan.Call.Function, 2));

            void Report(ListConsumer plan, bool project)
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                if (project)
                {
                    owner.EmitTuplePart(0, 1, 0);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                owner.EmitConstant(plan.Constant, 0);
                EmitTailLocal(owner.LocalCallTarget(plan.Call.Function, 2, entries[(plan.Call.Function, 2)]), 2, 3);
            }
        }

        private bool TryEmitCapturedCursor(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom finish }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b,
                    Erlang.Pattern.Variable final], Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [Expr.Variable handle] } dispose,
                        Expr.Literal closed]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom advance }, Erlang.Pattern.Variable cursor, Erlang.Pattern.Variable source,
                    Erlang.Pattern.Variable target], Body: Expr.Case
                    {
                        Value: Expr.Call
                        { Arguments: [Expr.Variable id, Expr.Variable current] } read, Clauses: [
                        { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable original },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom eof }], Body: Expr.Sequence
                            { Items: [Expr.Call { Arguments: [Expr.Variable output] } close, Expr.Literal end] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable next, Erlang.Pattern.Variable values] }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable continuation,
                                    Value: Expr.Fun
                                    {
                                        SelfName: null, Clauses: [
                                            {
                                                Patterns: [Erlang.Pattern.Variable arg], Guard: null,
                                                Body: Expr.Call
                                                {
                                                    Arguments: [Expr.Variable input, Expr.Variable token, Expr.Variable left,
                                        Expr.Variable right]
                                                } resume
                                            }]
                                    } closure
                                },
                                Expr.Tuple { Items: [Expr.Variable data, Expr.Variable fun] }]
                            }
                        }]
                    } decision
                }]
                || !TryReadPatternAlias(alias, out var returned, out var pattern)
                || pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom error }, var ignored] }
                || !IsWildcard(ignored) || returned.Name != original.Name || finish.Equals(advance)
                || !DistinctBindings(
                    cursor,
                    source,
                    target,
                    returned
                ) || !DistinctBindings(
                    cursor,
                    source,
                    target,
                    next,
                    values,
                    continuation,
                    arg
                )
                || IsWildcard(final) || final.Name == a.Name || final.Name == b.Name || !IsWildcard(a) && a.Name == b.Name
                || handle.Name != final.Name || id.Name != source.Name || current.Name != cursor.Name || output.Name != target.Name
                || input.Name != arg.Name || token.Name != next.Name || left.Name != source.Name || right.Name != target.Name
                || data.Name != values.Name || fun.Name != continuation.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(dispose, out _) || !TryResolveOrdinaryCallTarget(close, out _)
                || !TryResolveOrdinaryCallTarget(resume, out _))
            {
                return false;
            }

            bool descending = CompareAtoms(advance, finish) > 0;
            int done = descending ? 0 : Label();
            int step = Label();
            int more = Label();
            int atom = Label();
            if (descending)
            {
                done = Label();
            }

            int invalid = Label();
            owner.EmitAtomSelection(
                0,
                failure,
                descending ? finish.Name : advance.Name,
                descending ? done : step,
                descending ? advance.Name : finish.Name,
                descending ? step : done
            );
            if (!descending)
            {
                Finish();
            }

            Mark(step);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var previous = EmitBranchCall(read, location);
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, error.Name, more);
            owner.EmitFrameReturn(2);
            Mark(more);
            owner.EmitClosureAllocation(6, 2, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitMixedCapture(
                closure,
                next.Name,
                1,
                1,
                XRegisterTag,
                (source.Name, 1),
                (target.Name, 0)
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(atom);
            owner.EmitAtomTest(0, eof.Name, invalid);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(close, previous);
            owner.EmitConstant(end.Value, 0);
            owner.EmitFrameReturn();
            if (descending)
            {
                Finish();
            }

            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            void Finish()
            {
                Mark(done);
                EmitFrameAllocation(4, 0);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(dispose, location);
                owner.EmitConstant(closed.Value, 0);
                owner.EmitFrameReturn();
            }
        }

        private void EmitMixedCapture(
            Expr.Fun closure,
            string local,
            int register,
            int destination,
            int tag,
            params (string Name, int Slot)[] inputs
        )
        {
            var previous = variables;
            var order = entryCaptureOrder;
            variables = inputs.ToDictionary(pair => pair.Name, pair => pair.Slot, StringComparer.Ordinal);
            entryCaptureOrder = inputs.Select((pair, i) => (pair.Name, i)).ToDictionary(p => p.Name, p => p.i);
            EmitGeneralClosure(
                closure,
                heapChecked: true,
                destination: destination,
                destinationTag: tag,
                captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal) { [local] = register }
            );
            entryCaptureOrder = order;
            variables = previous;
        }

        private bool TryEmitProtectedTransfer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable id, Erlang.Pattern.Variable name, Erlang.Pattern.Variable dir,
                Erlang.Pattern.Variable type, Erlang.Pattern.Variable key], Body: Expr.Sequence
                {
                    Items: [
                    var entryLog,
                    Expr.Match { Pattern: Erlang.Pattern.Variable path, Value: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b] } join },
                    var pathLog,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable alias, Value: Expr.Call
                        {
                            Arguments: [Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Call { Arguments: [Expr.Variable source] } convert,
                                Right: var ending
                            } append]
                        } transform
                    },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable arguments, Value: Expr.List
                        {
                            Tail: null, Items: [
                        Expr.Tuple { Items: [Expr.Literal k1, Expr.Variable v1] },
                        Expr.Tuple { Items: [Expr.Literal k2, Expr.Variable v2] },
                        Expr.Tuple { Items: [Expr.Literal k3, Expr.Variable v3] }]
                        }
                    },
                    Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y] } open,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable handle] }],
                            Body: Expr.Sequence
                            {
                                Items: [var createdLog,
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun
                                    {
                                        SelfName: null, Clauses: [
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Variable arg],
                                                Body: Expr.Call { Arguments: [Expr.Variable input, Expr.Literal, Expr.Variable left, Expr.Variable right] }
                                            }]
                                    } closure
                                },
                                    Expr.Call { Arguments: [Expr.Variable held, Expr.Literal before] } acquire,
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                    {
                                        Arguments: [Expr.Variable copy,
                                        Expr.Variable fun, var options]
                                    } visit
                                },
                                    Expr.Call { Arguments: [Expr.Variable released, Expr.Literal after] } release,
                                    var finalLog, Expr.Variable saved]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Sequence
                            {
                                Items: [
                                var failedLog, Expr.Variable rejected]
                            }
                        }]
                    }]
                }
                }]
                || !DistinctBindings(
                    id,
                    name,
                    dir,
                    type,
                    key,
                    path,
                    alias,
                    arguments,
                    error
                )
                || !DistinctBindings(
                    id,
                    name,
                    dir,
                    type,
                    key,
                    path,
                    alias,
                    arguments,
                    handle,
                    callback,
                    result,
                    arg
                )
                || a.Name != dir.Name || b.Name != name.Name || source.Name != id.Name || v1.Name != path.Name
                || v2.Name != type.Name || v3.Name != key.Name || x.Name != alias.Name || y.Name != arguments.Name
                || arg.Name != input.Name || left.Name != id.Name || right.Name != handle.Name
                || held.Name != id.Name || released.Name != id.Name || copy.Name != alias.Name || callback.Name != fun.Name
                || saved.Name != result.Name || rejected.Name != error.Name
                || ReadDictionaryNotice(entryLog) is not { } start || !start.Arguments.SequenceEqual([id.Name, name.Name, dir.Name, type.Name, key.Name])
                || ReadDictionaryNotice(pathLog) is not { Arguments: [var file] } ready || file != path.Name
                || ReadDictionaryNotice(createdLog) is not { Arguments.Length: 0 } created
                || ReadDictionaryNotice(finalLog) is not { Arguments: [var outName] } done || outName != result.Name
                || ReadDictionaryNotice(failedLog) is not { Arguments: [var failed] } failure || failed != error.Name
                || !TryResolveOrdinaryCallTarget(join, out _) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(transform, out _) || !TryResolveOrdinaryCallTarget(open, out _)
                || !TryResolveOrdinaryCallTarget(acquire, out _) || !TryResolveOrdinaryCallTarget(visit, out _)
                || !TryResolveOrdinaryCallTarget(release, out _) || !AttributeLiteral.TryNormalizeConstant(ending, out Term suffix)
                || !AttributeLiteral.TryNormalizeConstant(options, out Term flags))
            {
                return false;
            }

            int other = Label();
            EmitFrameAllocation(5, 5, 5 * ConsHeapWords);
            for (int i = 4; i >= 0; i--)
            {
                SaveOutgoingX(i, 4 - i);
            }

            owner.EmitDictionaryLookup(0, start.Key);
            for (int i = 4; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(i > 1 ? XRegisterTag : YRegisterTag, i > 1 ? i : 4 - i),
                    i == 4 ? null : 1, i == 0 ? 4 : 1);
            }

            var previous = Write(start, location);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([2, 3]);
            previous = EmitBranchCall(join, previous);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitDictionaryLookup(1, ready.Key);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 4);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(ready.Subject, 2);
            owner.EmitConstant(ready.Format, 3);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(ready.Level, 1);
            previous = EmitBranchCall(ready.Call, previous);
            ReloadOutgoingY(4, 0);
            previous = EmitBranchCall(convert, previous);
            owner.EmitConstant(suffix, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            EmitAppend();
            previous = EmitBranchCall(transform, previous);
            EmitOwnedRecordHeap(3 * (3 + ConsHeapWords), 1);
            Prepend(k3.Value, 0, true);
            Prepend(k2.Value, 1, false);
            Prepend(k1.Value, 3, false);
            SaveOutgoingX(0, 3);
            owner.EmitSlotKills([0, 1]);
            previous = EmitBranchCall(open, previous);
            SaveOutgoingX(0, 2);
            owner.EmitCatchTagTest(0, ok.Name, other);
            owner.EmitDictionaryLookup(0, created.Key);
            owner.EmitConstant(created.Format, 3);
            owner.EmitConstant(created.Subject, 2);
            owner.EmitConstant(Nil.Value, 4);
            owner.EmitConstant(created.Level, 1);
            previous = EmitBranchCall(created.Call, previous);
            owner.EmitClosureAllocation(2, 0, 1);
            EmitSavedTuplePart(
                2,
                1,
                XRegisterTag,
                0
            );
            EmitMixedCapture(
                closure,
                handle.Name,
                0,
                2,
                YRegisterTag,
                (id.Name, 4)
            );
            owner.EmitConstant(before.Value, 1);
            ReloadOutgoingY(4, 0);
            previous = EmitBranchCall(acquire, previous);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(flags, 2);
            ReloadOutgoingY(3, 0);
            EmitRangeTrim(4, 1);
            previous = EmitBranchCall(visit, previous);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(after.Value, 1);
            previous = EmitBranchCall(release, previous);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitShortNotice(done, 0, previous);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(other);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.EmitDictionaryLookup(0, failure.Key);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 4);
            owner.EmitConstant(failure.Subject, 2);
            owner.EmitConstant(failure.Format, 3);
            owner.EmitConstant(failure.Level, 1);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 1);
            EmitBranchCall(failure.Call, location);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;

            void Prepend(Term tag, int slot, bool first)
            {
                int target = first ? 1 : 2;
                owner.EmitTupleHeader(XRegisterTag, 2, target);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, slot);
                EmitBranchCons(() => owner.Operand(XRegisterTag, target), first ? null : 1, 1);
            }

            BeamSourceLocation Write(DictionaryNotice notice, BeamSourceLocation at)
            {
                owner.EmitConstant(notice.Subject, 2);
                owner.EmitConstant(notice.Format, 3);
                owner.EmitConstant(notice.Level, 1);

                return EmitBranchCall(notice.Call, at);
            }
        }

        private bool TryEmitOptionalRecordEffects(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity is not (1 or 2))
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple row, ..], Body: Expr.Sequence
                    { Items: [var first, ..] } sequence
                } only]
                && ReadSingleTupleField(row) is { Field: Erlang.Pattern.Variable item } field && !IsWildcard(item)
                && ReadDictionaryNotice(first) is { } notice)
            {
                return TryEmitProjectedChoice(
                    only,
                    row,
                    field.Tag,
                    field.Index,
                    item,
                    notice,
                    sequence,
                    failure
                );
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Tuple a, ..], Body: var body } absent,
                { Guard: null, Patterns: [Erlang.Pattern.Tuple b, ..], Body: Expr.Sequence { Items: [var message, ..] } actions } present]
                || a.Items.Count != b.Items.Count || b.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                || a.Items[0] is not Erlang.Pattern.Literal { Value: Atom other } || !other.Equals(tag)
                || ReadDictionaryNotice(message) is not { Arguments: [var subject, ..] } log
                || b.Items.Skip(1).Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            int tested = -1;
            int shared = -1;
            int extra = -1;
            Atom? marker = null;
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 1; i < b.Items.Count; i++)
            {
                var v = (Erlang.Pattern.Variable)b.Items[i];
                if (IsWildcard(v))
                {
                    if (!IsWildcard(a.Items[i]))
                    {
                        return false;
                    }

                    continue;
                }

                if (!names.Add(v.Name))
                {
                    return false;
                }

                if (v.Name == subject)
                {
                    shared = i;
                }
                else if (a.Items[i] is Erlang.Pattern.Literal { Value: Atom key } && tested < 0)
                {
                    marker = key;
                    tested = i;
                }
                else if (IsWildcard(a.Items[i]) && extra < 0)
                {
                    extra = i;
                }
                else
                {
                    return false;
                }
            }

            if (shared < 1 || tested <= shared || marker is null || extra >= 0 && extra <= tested)
            {
                return false;
            }

            string selected = ((Erlang.Pattern.Variable)b.Items[tested]).Name;
            string? optional = extra < 0 ? null : ((Erlang.Pattern.Variable)b.Items[extra]).Name;
            if (body is Expr.Sequence { Items: [var shortLog, Expr.Call { Arguments: [Expr.Variable shortInput] } shortCall] }
                && a.Items[shared] is Erlang.Pattern.Variable fieldId && !IsWildcard(fieldId)
                && function.Arity == 1 && shortInput.Name == fieldId.Name && log.Arguments.Length == 1
                && ReadDictionaryNotice(shortLog) is { Arguments: [var direct] } simple && direct == fieldId.Name
                && actions.Items is [_, Expr.Call effect, Expr.Call { Arguments: [Expr.Variable id] } finish]
                && id.Name == subject && TryResolveOrdinaryCallTarget(effect, out _)
                && TryResolveOrdinaryCallTarget(shortCall, out var firstTarget) && firstTarget is not null
                && TryResolveOrdinaryCallTarget(finish, out var finalTarget) && finalTarget is not null
                && (optional is null && effect.Arguments is [Expr.Variable value] && value.Name == selected
                    || optional is not null && effect.Arguments is [Expr.Variable x, Expr.Variable y, Expr.Variable z]
                        && x.Name == subject && y.Name == selected && z.Name == optional))
            {
                int full = Label();
                int slots = optional is null ? 2 : 3;
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    a.Items.Count
                );
                owner.EmitTuplePart(0, shared, 1);
                owner.EmitTuplePart(0, tested, optional is null ? 0 : 2);
                if (optional is not null)
                {
                    owner.EmitTuplePart(0, extra, 0);
                }

                owner.EmitAtomTest(optional is null ? 0 : 2, marker.Name, full);
                EmitFrameAllocation(2, 1, ConsHeapWords);
                SaveOutgoingX(1, 0);
                var at = Report(simple);
                ReloadOutgoingY(0, 0);
                EmitBranchTail(shortCall, 1, at);
                Mark(full);
                EmitFrameAllocation(slots, slots, ConsHeapWords);
                SaveOutgoingX(1, 0);
                if (optional is not null)
                {
                    SaveOutgoingX(2, 1);
                }

                SaveOutgoingX(0, slots - 1);
                at = Report(log);
                for (int i = 1; i < slots; i++)
                {
                    ReloadOutgoingY(i, optional is null ? 0 : i);
                }

                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    slots - 1
                );
                EmitRangeTrim(slots - 1, 1);
                if (optional is not null)
                {
                    ReloadOutgoingY(0, 0);
                }

                at = EmitBranchCall(effect, at);
                ReloadOutgoingY(0, 0);
                EmitBranchTail(finish, 1, at);

                return true;

                BeamSourceLocation Report(DictionaryNotice call)
                {
                    owner.EmitDictionaryLookup(0, call.Key);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 4);
                    owner.EmitConstant(call.Subject, 2);
                    owner.EmitConstant(call.Format, 3);
                    owner.EmitConstant(call.Level, 1);

                    return EmitBranchCall(call.Call, location);
                }
            }

            if (optional is null || !IsWildcard(a.Items[shared]) || !AttributeLiteral.TryNormalizeConstant(body, out Term initial))
            {
                return false;
            }

            Expr.Call? prepare = null;
            Expr.Call? transform = null;
            Term? unchanged = null;
            Expr.Call call;
            if (function.Arity == 1 && log.Arguments.Length == 1 && actions.Items is [_, Expr.Call directCall])
            {
                call = directCall;
            }
            else if (absent.Patterns is [_, Erlang.Pattern.Variable] && present.Patterns is [_, Erlang.Pattern.Variable argument]
                && !IsWildcard(argument) && names.Add(argument.Name) && log.Arguments is [_, var logged] && logged == argument.Name
                && actions.Items is [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable local, Value: Expr.Call
                    { Arguments: [Expr.Variable basis] } read
                },
                    Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable left, Expr.Variable right] } combine, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: var result },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable changed], Body: Expr.Call next }]
                }]
                && basis.Name == selected && left.Name == argument.Name && right.Name == local.Name && same.Name == selected
                && DistinctBindings(local, changed) && names.Add(local.Name) && names.Add(changed.Name)
                && TryResolveOrdinaryCallTarget(read, out _) && TryResolveOrdinaryCallTarget(combine, out _)
                && AttributeLiteral.TryNormalizeConstant(result, out Term answer))
            {
                prepare = read;
                transform = combine;
                unchanged = answer;
                call = next;
                selected = changed.Name;
            }
            else
            {
                return false;
            }

            if (call is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable p, Expr.Variable q, Expr.Variable r] }
                || p.Name != subject || q.Name != selected || r.Name != optional || !entries.TryGetValue((call.Function, 3), out int entry))
            {
                return false;
            }

            int normal = Label();
            int count = function.Arity + 2;
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                a.Items.Count
            );
            owner.EmitTuplePart(0, tested, function.Arity);
            owner.EmitTuplePart(0, extra, function.Arity + 1);
            owner.EmitAtomTest(function.Arity, marker.Name, normal);
            owner.EmitLiteralReturn(initial);
            Mark(normal);
            EmitFrameAllocation(count, count, log.Arguments.Length * ConsHeapWords);
            SaveOutgoingX(function.Arity, 1);
            SaveOutgoingX(function.Arity + 1, 2);
            if (prepare is not null)
            {
                SaveOutgoingX(1, 3);
            }

            SaveRequestField(0, shared, 0);
            var previous = EmitShortNotice(log, 0, location);
            if (prepare is not null)
            {
                int forward = Label();
                ReloadOutgoingY(1, 0);
                previous = EmitBranchCall(prepare, previous);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(3, 0);
                owner.EmitSlotKills([3]);
                EmitBranchCall(transform!, previous);
                EmitReceiveCompare(
                    0,
                    1,
                    forward,
                    reference: false
                );
                owner.EmitConstant(unchanged!, 0);
                owner.EmitFrameReturn(count);
                Mark(forward);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            else
            {
                ReloadOutgoingY(1, 1);
            }

            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(call.Function, 3, entry), 3, count);

            return true;
        }

        private bool TryEmitProjectedChoice(
            Clause clause,
            Erlang.Pattern.Tuple row,
            Atom tag,
            int index,
            Erlang.Pattern.Variable item,
            DictionaryNotice notice,
            Expr.Sequence sequence,
            int failure
        )
        {
            if (notice.Arguments is not [var name, ..] || name != item.Name)
            {
                return false;
            }

            if (clause.Patterns.Count == 1 && notice.Arguments.Length == 1 && sequence.Items is [
                _, Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call { Arguments: [Expr.Variable key, var kind] } read },
                Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable argument] } test, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }],
                        Body: Expr.Call { Arguments: [Expr.Variable result] } end
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable other }]
                }]
                && DistinctBindings(item, saved, error) && item.Name == key.Name && item.Name == argument.Name
                && result.Name == saved.Name && other.Name == error.Name && TryResolveOrdinaryCallTarget(test, out _)
                && TryResolveOrdinaryCallTarget(read, out _) && TryResolveOrdinaryCallTarget(end, out var target) && target is not null
                && AttributeLiteral.TryNormalizeConstant(kind, out Term selector))
            {
                int keep = Label();
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    row.Items.Count
                );
                EmitFrameAllocation(1, 1, ConsHeapWords);
                SaveRequestField(0, index, 0);
                var at = EmitShortNotice(notice, 0, location);
                owner.EmitConstant(selector, 1);
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(read, at);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(test, at);
                owner.EmitAtomTest(0, ok.Name, keep);
                ReloadOutgoingY(0, 0);
                EmitBranchTail(end, 1, at);
                Mark(keep);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (clause.Patterns is not [_, Erlang.Pattern.Variable extra] || notice.Arguments is not [_, var logged] || logged != extra.Name
                || sequence.Items is not [_, Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable id, var option] } lookup,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: var first },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable input] } project, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: var second },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Call { Arguments: [Expr.Variable u, var x] } one },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Call { Arguments: [Expr.Variable v, var y] } two },
                                    Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable p,
                                        Expr.Call { Arguments: [Expr.Variable source] } convert, Expr.Variable q,
                                        Expr.Variable left, Expr.Variable right]
                                    } tail]
                                }
                            }]
                        }
                    }]
                }]
                || !DistinctBindings(
                    item,
                    extra,
                    value,
                    a,
                    b
                ) || !IsWildcard(any) || id.Name != item.Name
                || value.Name != input.Name || source.Name != value.Name || same.Name != extra.Name || q.Name != extra.Name
                || u.Name != item.Name || v.Name != item.Name || p.Name != item.Name || left.Name != a.Name || right.Name != b.Name
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(project, out _)
                || !TryResolveOrdinaryCallTarget(one, out _) || !TryResolveOrdinaryCallTarget(two, out _)
                || !TryResolveOrdinaryCallTarget(convert, out _) || !entries.TryGetValue((tail.Function, 5), out int entry)
                || !AttributeLiteral.TryNormalizeConstant(option, out Term mode)
                || !AttributeLiteral.TryNormalizeConstant(first, out Term noValue)
                || !AttributeLiteral.TryNormalizeConstant(second, out Term unchanged)
                || !AttributeLiteral.TryNormalizeConstant(x, out Term firstKey)
                || !AttributeLiteral.TryNormalizeConstant(y, out Term secondKey))
            {
                return false;
            }

            int found = Label();
            int proceed = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                row.Items.Count
            );
            EmitFrameAllocation(2, 4, 2 * ConsHeapWords);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 3);
            SaveRequestField(0, index, 2);
            var previous = EmitShortNotice(notice, 2, location);
            owner.EmitConstant(mode, 1);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(lookup, previous);
            SaveOutgoingX(0, 1);
            owner.EmitAtomTest(0, missing.Name, found);
            owner.EmitConstant(noValue, 0);
            owner.EmitFrameReturn(4);
            Mark(found);
            previous = EmitBranchCall(project, previous);
            EmitReceiveCompare(
                0,
                3,
                proceed,
                reference: false
            );
            owner.EmitConstant(unchanged, 0);
            owner.EmitFrameReturn(4);
            Mark(proceed);
            owner.EmitConstant(firstKey, 1);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(one, previous);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 0);
            owner.EmitConstant(secondKey, 1);
            previous = EmitBranchCall(two, previous);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(convert, previous);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(3, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 4);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 5, entry), 5, 4);

            return true;
        }
    }
}
