using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DictionaryNotice(
            Expr.Call Call,
            Term Key,
            Term Level,
            Term Subject,
            Term Format,
            string[] Arguments
        );

        private DictionaryNotice? ReadDictionaryNotice(Expr expression)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [
                Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } read,
                var level, var subject, var format, Expr.List { Tail: null, Items: var values }]
                } call
                || !owner.ResolvesErlangBif(read) || !TryResolveOrdinaryCallTarget(call, out _)
                || !AttributeLiteral.TryNormalizeConstant(level, out Term severity)
                || !AttributeLiteral.TryNormalizeConstant(subject, out Term topic)
                || !AttributeLiteral.TryNormalizeConstant(format, out Term message)
                || values.Any(v => v is not Expr.Variable))
            {
                return null;
            }

            return new(
                call,
                key.Value,
                severity,
                topic,
                message,
                values.Cast<Expr.Variable>().Select(v => v.Name).ToArray()
            );
        }

        private BeamSourceLocation EmitShortNotice(
            DictionaryNotice notice,
            int slot,
            BeamSourceLocation previous,
            bool lastUse = false
        )
        {
            owner.EmitDictionaryLookup(lastUse ? 1 : 0, notice.Key);
            if (notice.Arguments.Length == 2)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            }

            EmitBranchCons(() => owner.Operand(lastUse ? XRegisterTag : YRegisterTag, slot),
                notice.Arguments.Length == 2 ? 1 : null, 4);
            owner.EmitConstant(notice.Subject, 2);
            owner.EmitConstant(notice.Format, 3);
            if (lastUse)
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

            owner.EmitConstant(notice.Level, 1);

            return EmitBranchCall(notice.Call, previous);
        }

        private void EmitOrderedCapture(Expr.Fun closure, int destination, params (string Name, int Slot)[] saved)
        {
            var before = variables;
            var order = entryCaptureOrder;
            variables = saved.ToDictionary(item => item.Name, item => item.Slot, StringComparer.Ordinal);
            entryCaptureOrder = saved.Select((item, i) => (item.Name, i)).ToDictionary(item => item.Name, item => item.i);
            EmitGeneralClosure(closure, heapChecked: true, destination: destination);
            entryCaptureOrder = order;
            variables = before;
        }

        private bool TryEmitReportedRecordCalls(FunctionDefinition function, int fail)
        {
            if (owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (recursiveClosure is not null)
            {
                return TryEmitCapturedResultVisit(function);
            }

            if (function.Clauses is not [{ Guard: null, Body: Expr.Sequence { Items: [var log, ..] } sequence } clause]
                || ReadDictionaryNotice(log) is not { } notice)
            {
                return false;
            }

            if (clause.Patterns is [var unused] && IsWildcard(unused) && notice.Arguments.Length == 0
                && sequence.Items is [_, Expr.Literal constant])
            {
                EmitFrameAllocation(0, 0);
                owner.EmitDictionaryLookup(0, notice.Key);
                owner.EmitConstant(notice.Format, 3);
                owner.EmitConstant(notice.Subject, 2);
                owner.EmitConstant(Nil.Value, 4);
                owner.EmitConstant(notice.Level, 1);
                EmitBranchCall(notice.Call, location);
                owner.EmitConstant(constant.Value, 0);
                owner.EmitFrameReturn();

                return true;
            }

            if (clause.Patterns is [AliasPattern alias] && TryReadPatternAlias(alias, out var retained, out var shape)
                && shape is Erlang.Pattern.Tuple tuple && ReadSingleTupleField(tuple) is { Field: Erlang.Pattern.Variable id } field
                && DistinctBindings(id, retained) && notice.Arguments is [var logged] && logged == id.Name
                && sequence.Items is [_, Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input, var option] } tail]
                && input.Name == retained.Name && entries.TryGetValue((tail.Function, 2), out int entry))
            {
                bool direct = AttributeLiteral.TryNormalizeConstant(option, out Term argument);
                if (!direct && (option is not Expr.Call { Arguments: [Expr.Variable source, var key] } read
                    || !TryResolveOrdinaryCallTarget(read, out _) || source.Name != id.Name
                    || !AttributeLiteral.TryNormalizeConstant(key, out argument)))
                {
                    return false;
                }

                owner.EmitRecordTest(
                    fail,
                    XRegisterTag,
                    0,
                    field.Tag,
                    tuple.Items.Count
                );
                EmitFrameAllocation(1, direct ? 1 : 2, ConsHeapWords);
                SaveOutgoingX(0, direct ? 0 : 1);
                if (direct)
                {
                    owner.EmitTuplePart(0, field.Index, 0);
                }
                else
                {
                    SaveRequestField(0, field.Index, 0);
                }

                var previous = EmitShortNotice(
                    notice,
                    0,
                    location,
                    lastUse: direct
                );
                owner.EmitConstant(argument, 1);
                if (!direct)
                {
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 1);
                    EmitBranchCall((Expr.Call)option, previous);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                ReloadOutgoingY(0, 0);
                EmitTailLocal(owner.LocalCallTarget(tail.Function, 2, entry), 2, 1);

                return true;
            }

            if (clause.Patterns is not [Erlang.Pattern.Tuple record, Erlang.Pattern.Variable extra]
                || ReadSingleTupleField(record) is not { Field: Erlang.Pattern.Variable member } selected
                || !DistinctBindings(extra, member) || notice.Arguments is not [var name, ..] || name != member.Name
                || notice.Arguments.Length > 2 || notice.Arguments.Length == 2 && notice.Arguments[1] != extra.Name)
            {
                return false;
            }

            if (sequence.Items is [_, Expr.Case
                {
                    Value: Expr.Catch
                    {
                        Operand: Expr.Call
                        { Arguments: [Expr.Variable key1, Expr.Variable key2] } query
                    }, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest }],
                        Body: Expr.Tuple { Items: [Expr.Literal found, Expr.Variable item] }
                    },
                    { Guard: null, Patterns: [var any], Body: Expr.Literal missing }]
                }]
                && key1.Name == member.Name && key2.Name == extra.Name && IsWildcard(any) && IsWildcard(rest)
                && head.Name == item.Name && DistinctBindings(extra, member, head) && TryResolveOrdinaryCallTarget(query, out _))
            {
                int handler = Label();
                int empty = Label();
                var previous = Begin(3);
                EnterCatch(2, handler);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0, 1]);
                EmitBranchCall(query, previous);
                EndCatch(2, handler);
                owner.Op(IsNonemptyList, LabelTag, empty);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordHeap(3, 1);
                owner.Op(GetHead, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(found.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(3);
                Mark(empty);
                owner.EmitConstant(missing.Value, 0);
                owner.EmitFrameReturn(3);

                return true;
            }

            if (sequence.Items is not [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable deferred,
                    Value: Expr.Fun { SelfName: null, Clauses: [{ Patterns: [] }, ..] } closure
                },
                Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable argumentName] } run,
                    Clauses: [
                    {
                        Guard: null, Patterns: [AliasPattern rejected],
                        Body: Expr.Tuple { Items: [Expr.Literal wrapper, Expr.Variable returned] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable payload] }],
                        Body: var success
                    }]
                } decision]
                || !DistinctBindings(member, extra, deferred) || argumentName.Name != deferred.Name
                || !TryResolveOrdinaryCallTarget(run, out _) || !TryReadPatternAlias(rejected, out var rejectedValue, out var pair)
                || pair is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason] }
                || ok.Equals(error) || returned.Name != rejectedValue.Name || !DistinctBindings(
                    member,
                    extra,
                    deferred,
                    rejectedValue
                )
                || !IsWildcard(reason) && !DistinctBindings(
                    member,
                    extra,
                    deferred,
                    rejectedValue,
                    reason
                )
                || !IsWildcard(payload) && !DistinctBindings(
                    member,
                    extra,
                    deferred,
                    payload
                )
                || !(success is Expr.Literal || success is Expr.Variable v && !IsWildcard(payload) && v.Name == payload.Name)
                || ClosureCaptures.Capture(closure, new Dictionary<string, Term>
                { [member.Name] = Nil.Value, [extra.Name] = Nil.Value }).Count != 2)
            {
                return false;
            }

            int high = Label();
            int low = Label();
            int invalid = Label();
            var at = Begin(2);
            owner.EmitClosureAllocation(2, 0, 1);
            // Entry arguments precede values extracted from their patterns.
            EmitOrderedCapture(
                closure,
                0,
                (extra.Name, 1),
                (member.Name, 0)
            );
            owner.EmitSlotKills([0, 1]);
            at = EmitBranchCall(run, at);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            bool ordered = CompareAtoms(ok, error) > 0;
            owner.EmitAtomSelection(
                1,
                invalid,
                ordered ? error.Name : ok.Name,
                low,
                ordered ? ok.Name : error.Name,
                high
            );
            foreach (int label in new[] { high, low })
            {
                Mark(label);
                if ((label == high) == ordered)
                {
                    if (success is Expr.Literal value)
                    {
                        owner.EmitConstant(value.Value, 0);
                    }
                    else
                    {
                        owner.EmitTuplePart(0, 1, 0);
                    }
                }
                else
                {
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(wrapper.Value);
                    owner.Operand(XRegisterTag, 0);
                }

                owner.EmitFrameReturn(2);
            }

            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision) is { } sourceLocation && sourceLocation != at ? sourceLocation : null);

            return true;

            BeamSourceLocation Begin(int size)
            {
                owner.EmitRecordTest(
                    fail,
                    XRegisterTag,
                    0,
                    selected.Tag,
                    record.Items.Count
                );
                EmitFrameAllocation(2, size, notice.Arguments.Length * ConsHeapWords);
                EmitFrameInitialization(2, size);
                SaveOutgoingX(1, 1);
                SaveRequestField(0, selected.Index, 0);

                return EmitShortNotice(notice, 0, location);
            }
        }

        private bool TryEmitCapturedResultVisit(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, GuardFailure: null }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable arg, Erlang.Pattern.Variable resource],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Variable x, Expr.Variable y, Expr.Literal mode]
                                } read
                            },
                        Expr.Call { Arguments: [Expr.Fun { SelfName: null } visit, Expr.Variable collection] } consume,
                        Expr.Variable returned]
                        }
                    }]
                || !DistinctBindings(arg, resource, result) || x.Name != resource.Name || y.Name != arg.Name
                || returned.Name != result.Name || collection.Name != result.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(consume, out _)
                || !ClosureCaptures.Capture(visit, new Dictionary<string, Term>
                {
                    [arg.Name] = Nil.Value,
                    [resource.Name] = Nil.Value,
                    [result.Name] = Nil.Value
                }).Keys.SequenceEqual([resource.Name]))
            {
                return false;
            }

            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitConstant(mode.Value, 2);
            SwapInputs();
            var previous = EmitBranchCall(read, location);
            owner.EmitClosureAllocation(1, 1, 1);
            EmitOrderedCapture(visit, 1, (resource.Name, 0));
            SaveOutgoingX(0, 0);
            SwapInputs();
            EmitBranchCall(consume, previous);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;

            void SwapInputs()
            {
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }
        }


        private bool TryEmitSelectedPairState(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable a, Pattern.Variable b], Tail: null }],
                        Body: Expr.Sequence
                        {
                            Items: [..,
                        Expr.Match
                            {
                                Pattern: Pattern.Variable first, Value: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [] } test,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom mode }, Pattern.Variable any] }],
                                        Body: Expr.Call { Arguments: [Expr.Variable argument] } create
                                    },
                                    {
                                        Guard: null, Patterns: [Pattern.Variable bad], Body: Expr.Call
                                        {
                                            Arguments: [
                                    Expr.Tuple { Items: [Expr.Literal error, Expr.Variable reason] }]
                                        } reject
                                    }]
                                }
                            },
                        Expr.Match
                            {
                                Pattern: Pattern.Variable second, Value: Expr.Case
                                {
                                    Value: Expr.Variable choice,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom tag },
                                Pattern.Literal { Value: Atom selector }, Pattern.List { Items: [Pattern.Variable old], Tail: null }]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [Expr.Match { Pattern: Pattern.Variable item, Value: Expr.Call request },
                                    Expr.Tuple
                                            {
                                                Items: [Expr.Literal resultTag, Expr.Literal resultKey,
                                        Expr.List { Items: [Expr.Variable value], Tail: null }]
                                            }]
                                        }
                                    },
                                    { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable identity }]
                                }
                            },
                        Expr.Tuple { Items: [Expr.Literal success, var state] }]
                        } sequence
                    }]
                || !DistinctBindings(
                    a,
                    b,
                    first,
                    second
                ) || argument.Name != a.Name || choice.Name != b.Name || identity.Name != b.Name
                || !IsWildcard(any) && !DistinctBindings(a, b, any) || !DistinctBindings(a, b, bad) || reason.Name != bad.Name
                || !DistinctBindings(
                    a,
                    b,
                    first,
                    item
                ) || !IsWildcard(old) && !DistinctBindings(
                    a,
                    b,
                    first,
                    item,
                    old
                )
                || !IsWildcard(other) && !DistinctBindings(
                    a,
                    b,
                    first,
                    other
                )
                || value.Name != item.Name || !tag.Equals(resultTag.Value) || !selector.Equals(resultKey.Value)
                || ReadProjectionFields(state) is not [Expr.Literal name, Expr.Variable left, Expr.Variable right]
                || first.Name != left.Name || second.Name != right.Name
                || !TryResolveOrdinaryCallTarget(test, out _) || !TryResolveOrdinaryCallTarget(create, out _)
                || reject.Function != AutoImportNames.Exit || !owner.ResolvesErlangBif(reject)
                || !TryResolveOrdinaryCallTarget(request, out _) || ReadConstantArguments(request.Arguments) is not { Length: > 0 } parameters)
            {
                return false;
            }

            var effects = new List<(Expr.Call Call, Term[] Arguments)>();
            foreach (var expression in sequence.Items.SkipLast(3))
            {
                if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _)
                    && !(call.Function == AutoImportNames.ProcessFlag && call.Arguments.Count == 2 && owner.ResolvesErlangBif(call))
                    || ReadConstantArguments(call.Arguments) is not { } args)
                {
                    return false;
                }

                effects.Add((call, args));
            }

            int unchanged = Label();
            int join = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            var at = location;
            foreach (var effect in effects)
            {
                for (int i = effect.Arguments.Length - 1; i >= 0; --i)
                {
                    owner.EmitConstant(effect.Arguments[i], i);
                }

                at = EmitBranchCall(effect.Call, at);
            }

            at = EmitBranchCall(test, at);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                0,
                mode,
                2
            );
            owner.MoveToX0(YRegisterTag, 1);
            EmitFrameInitialization(1, 2);
            var current = EmitBranchCall(create, at);
            SaveOutgoingX(0, 1);
            owner.EmitRecordTest(
                unchanged,
                YRegisterTag,
                0,
                tag,
                3
            );
            owner.EmitTuplePart(
                0,
                1,
                0,
                YRegisterTag
            );
            owner.EmitAtomTest(0, selector.Name, unchanged);
            owner.EmitTuplePart(
                0,
                2,
                0,
                YRegisterTag
            );
            owner.EmitNonemptyList(0, unchanged);
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitNilTest(XRegisterTag, 0, unchanged);
            for (int i = parameters.Length - 1; i > 0; --i)
            {
                owner.EmitConstant(parameters[i], i);
            }

            EmitFrameInitialization(0, 1);
            owner.EmitConstant(parameters[0], 0);
            EmitBranchCall(request, current);
            EmitOwnedRecordHeap(ConsHeapWords + 4, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            owner.LiteralOperand(selector);
            owner.Operand(XRegisterTag, 0);
            owner.Op(Jump, LabelTag, join);
            Mark(unchanged);
            owner.MoveToX0(YRegisterTag, 0);
            Mark(join);
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(name.Value);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(success.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(invalid);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(error.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(reject, 2, at);

            return true;
        }
    }
}
