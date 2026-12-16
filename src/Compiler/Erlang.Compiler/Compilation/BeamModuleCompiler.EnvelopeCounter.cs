using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MessageFailure(ColumnListCall Report, Expr.Call Release, Term Error);

        private MessageFailure? ReadMessageFailure(Expr body, Erlang.Pattern.Variable reason, Erlang.Pattern.Variable handle)
        {
            if (body is not Expr.Sequence
                {
                    Items: [var effect, Expr.Call cancel, Expr.Tuple
                    {
                        Items: [
                    Expr.Literal tag, Expr.Variable returned]
                    }]
                } || returned.Name != reason.Name
                || ReadColumnList(effect, 1, 1) is not { } report || !MatchesVariables(report.Values, reason)
                || !MatchesVariables(cancel.Arguments, handle) || !TryResolveOrdinaryCallTarget(cancel, out _))
            {
                return null;
            }

            return new(report, cancel, tag.Value);
        }

        private sealed record FailureRoutes(
            Atom Signal,
            Atom Detail,
            MessageFailure Nested,
            MessageFailure Other,
            MessageFailure Direct
        );

        private FailureRoutes? ReadFailureRoutes(
            Clause signal,
            Clause reply,
            Erlang.Pattern.Variable child,
            Erlang.Pattern.Variable[] args
        )
        {
            if (signal is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom label }, Erlang.Pattern.Variable sender, Erlang.Pattern.Variable reason]
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable subject, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable why]
                            }], Body: var first
                        },
                        { Guard: null, Patterns: [var any], Body: var second }]
                    }
                }
                || reply is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable same, Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom error },
                        Erlang.Pattern.Variable value]
                        }]
                    }], Body: var third
                }
                || sender.Name != child.Name || same.Name != child.Name || subject.Name != reason.Name || !IsWildcard(any)
                || !DistinctBindings([.. args, child, reason, why]) || !DistinctBindings([.. args, child, value])
                || ReadMessageFailure(first, why, args[6]) is not { } nested || ReadMessageFailure(second, reason, args[6]) is not { } other
                || ReadMessageFailure(third, value, args[6]) is not { } direct || !direct.Error.Equals(error))
            {
                return null;
            }

            return new(
                label,
                tag,
                nested,
                other,
                direct
            );
        }

        private sealed record EnvelopeStep(
            ColumnListCall Effect,
            Expr.Call? Project,
            Expr.Binary Display,
            Expr.Call Drop,
            EnvelopeColumn Envelope,
            Expr.Binary Advance,
            Expr.Binary Increment,
            Expr.Call Tail
        );

        private static Expr.Binary? ReadCounterAdd(Expr value, Erlang.Pattern.Variable counter) =>
            value is Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable source, Right: Expr.Literal { Value: Integer } } add
                && source.Name == counter.Name ? add : null;

        private EnvelopeStep? ReadEnvelopeStep(
            FunctionDefinition ownerFunction,
            Erlang.Pattern.Variable[] args,
            Erlang.Pattern.Variable child,
            Erlang.Pattern.Variable result,
            Atom selected,
            Expr body,
            Erlang.Pattern.Variable? computed = null
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [var report, Expr.Call
                    {
                        Arguments: [
                    Expr.Literal, Expr.Literal, Expr.Variable options]
                    } drop, .., var setup,
                    Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable first, Expr.Literal key, var step, Expr.Variable data, Expr.Variable more,
                        Expr.Variable updated, Expr.Variable handle, Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable rest }]
                    } tail]
                } sequence
                || sequence.Items.Count != (computed is null ? 4 : 5)
                || tail.Function != ownerFunction.Name || !selected.Equals(key.Value)
                || first.Name != args[0].Name || data.Name != args[3].Name || more.Name != args[4].Name
                || options.Name != args[5].Name || handle.Name != args[6].Name || head.Name != result.Name || rest.Name != args[7].Name
                || ReadCounterAdd(step, args[2]) is not { Right: Expr.Literal { Value: Integer increment } } next || increment.Value < 0
                || ReadColumnList(report, 1, 2) is not { } effect || !TryResolveOrdinaryCallTarget(drop, out _))
            {
                return null;
            }

            Expr.Match? materialized = sequence.Items.Count == 5 ? sequence.Items[2] as Expr.Match : null;
            if (ReadEnvelopeColumn(setup, args[5], materialized) is not { } envelope || updated.Name != envelope.Result.Name
                || !DistinctBindings([.. args, child, result, envelope.Result]))
            {
                return null;
            }
            Expr.Call? project = null;
            Expr.Binary display;
            Expr.Binary advance;
            if (computed is null)
            {
                if (effect.Values is not [var number, Expr.Variable original] || original.Name != args[3].Name
                    || ReadCounterAdd(number, args[2]) is not { } shown
                    || envelope.Contents.Items is not [Expr.Literal, var update, Expr.Variable same] || same.Name != args[3].Name
                    || ReadCounterAdd(update, args[2]) is not { } added)
                {
                    return null;
                }
                display = shown;
                advance = added;
            }
            else
            {
                if (materialized?.Pattern is not Erlang.Pattern.Variable local
                    || !DistinctBindings([.. args, child, result, computed, local, envelope.Result])
                    || effect.Values is not [Expr.Call convert, var number] || !MatchesVariables(convert.Arguments, computed)
                    || !TryResolveOrdinaryCallTarget(convert, out _) || ReadCounterAdd(number, args[2]) is not { } shown
                    || envelope.Contents.Items is not [Expr.Literal, Expr.Variable original, Expr.Variable other, var update]
                    || original.Name != args[3].Name || other.Name != args[4].Name || ReadCounterAdd(update, args[2]) is not { } added)
                {
                    return null;
                }
                project = convert;
                display = shown;
                advance = added;
            }

            return new(
                effect,
                project,
                display,
                drop,
                envelope,
                advance,
                next,
                tail
            );
        }

        private sealed record EnvelopeRoutes(
            Atom DirectTag,
            Atom MeasuredTag,
            EnvelopeStep Direct,
            Expr.Call Compute,
            long Bound,
            Term Limit,
            Expr.Call Project,
            ColumnListCall Log,
            Expr.Call Cancel,
            Expr.Call Finish,
            EnvelopeStep Measured
        );

        private EnvelopeRoutes? ReadEnvelopeRoutes(
            FunctionDefinition function,
            Clause reply,
            Erlang.Pattern.Variable child,
            Erlang.Pattern.Variable[] args
        )
        {
            if (reply is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable sender, Erlang.Pattern.Variable value] }],
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.Variable first, Right: Expr.Literal { Value: Atom a }
                            }, Body: var direct
                        },
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.Variable second, Right: Expr.Literal { Value: Atom b }
                            },
                            Body: Expr.Case
                            {
                                Value: Expr.Call read, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal limit], Body: Expr.Sequence
                                    {
                                        Items: [
                                    var effect, Expr.Call release, Expr.Call
                                        {
                                            Arguments: [Expr.List
                                            {
                                                Items: [Expr.Variable head], Tail: Expr.Variable tail
                                            }]
                                        } finish]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable computed], Body: var dynamicRow }]
                            }
                        }]
                    }
                }
                || sender.Name != child.Name || a.Equals(b) || first.Name != args[1].Name || second.Name != args[1].Name
                || !DistinctBindings([.. args, child, value, computed]) || !MatchesVariables(read.Arguments, args[4])
                || ReadDeltaFloor(read) is not long bound || !MatchesVariables(release.Arguments, args[6])
                || ReadColumnList(effect, 1, 1) is not { Values: [Expr.Call convert] } log || !MatchesVariables(convert.Arguments, args[3])
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(release, out _)
                || head.Name != value.Name || tail.Name != args[7].Name || !TryResolveOrdinaryCallTarget(finish, out _)
                || ReadEnvelopeStep(
                    function,
                    args,
                    child,
                    value,
                    a,
                    direct
                ) is not { } basic
                || ReadEnvelopeStep(
                    function,
                    args,
                    child,
                    value,
                    b,
                    dynamicRow,
                    computed
                ) is not { } measured)
            {
                return null;
            }

            return new(
                a,
                b,
                basic,
                read,
                bound,
                limit.Value,
                convert,
                log,
                release,
                finish,
                measured
            );
        }

        private bool ReturnsSpawnedPid(Expr.Call call)
        {
            if (call.Module is not null || call.DynamicRemote || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var source)
                || owner.IsDeclaredNative((source.Name, source.Arity)) || source.Clauses.Count == 0)
            {
                return false;
            }

            return source.Clauses.All(row =>
                (row.Body is Expr.Sequence sequence ? sequence.Items[^1] : row.Body) is Expr.Call
                {
                    Function: AutoImportNames.Spawn or AutoImportNames.SpawnLink, Arguments.Count: 1
                } spawn && owner.ResolvesErlangBif(spawn));
        }

        private (long Counter, long Data)? ReadEnvelopeBounds(FunctionDefinition function, EnvelopeRoutes routes)
        {
            long? counter = null;
            long? data = null;
            if (owner.IsDeclaredNative((function.Name, function.Arity)) || !HasOnlyLocalCalls(
                function,
                8,
                (caller, site) =>
                {
                    if (ReferenceEquals(caller, function))
                    {
                        return ReferenceEquals(site, routes.Direct.Tail) || ReferenceEquals(site, routes.Measured.Tail);
                    }
                    if (site.Arguments[2] is not Expr.Literal { Value: Integer start } || TermOrderLowerBound(start) is not long floor
                        || ReadSearchSelection(caller) is not { } branch)
                    {
                        return false;
                    }

                    long minimum;
                    if (ReferenceEquals(site, branch.Direct.Start) && branch.Direct.Tag.Equals(routes.DirectTag)
                        && TermOrderLowerBound(new Integer(branch.Floor.Value + 1)) is long bound)
                    {
                        minimum = bound;
                    }
                    else if (ReferenceEquals(site, branch.Dynamic.Selected.Start) && branch.Dynamic.Selected.Tag.Equals(routes.MeasuredTag))
                    {
                        minimum = branch.Dynamic.Minimum;
                    }
                    else
                    {
                        return false;
                    }
                    counter = Math.Min(counter ?? floor, floor);
                    data = Math.Min(data ?? minimum, minimum);

                    return true;
                }
            ) || counter is null || data is null)
            {
                return null;
            }

            return (counter.Value, data.Value);
        }

        private void EmitReplyFailure(
            MessageFailure plan,
            BeamSourceLocation at,
            bool project = false,
            bool retained = false
        )
        {
            EmitOwnedRecordHeap(ConsHeapWords, retained ? 1 : 0);
            if (project)
            {
                EmitSavedTupleField(
                    YRegisterTag,
                    8,
                    1,
                    8
                );
            }
            if (retained)
            {
                SaveOutgoingX(0, 8);
                owner.EmitTuplePart(0, 1, 0);
                owner.instructions.WriteByte(RemoveMessage);
            }
            EmitBranchCons(() => owner.Operand(retained ? XRegisterTag : YRegisterTag, retained ? 0 : 8), null, 1);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                7
            );
            EmitRangeTrim(7, 2);
            owner.EmitConstant(plan.Report.Prefix[0], 0);
            at = EmitBranchCall(plan.Report.Call, at);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(plan.Release, at);
            if (retained)
            {
                ReloadOutgoingY(0, 0);
            }
            else
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(plan.Error);
                owner.Operand(YRegisterTag, 0);
            }
            owner.EmitFrameReturn(1);
        }

        private void EmitEnvelopeStep(EnvelopeStep plan, long minimum, BeamSourceLocation at)
        {
            int trim = plan.Project is null ? 1 : 0;
            if (plan.Project is { } project)
            {
                at = EmitBranchCall(project, at);
                Add(
                    plan.Display,
                    6,
                    1,
                    ref at
                );
                EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
                EmitColumnList(plan.Effect, (XRegisterTag, 0), (XRegisterTag, 1));
            }
            else
            {
                Add(
                    plan.Display,
                    6,
                    0,
                    ref at
                );
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 5), null, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    7
                );
                EmitRangeTrim(1, 8);
                owner.EmitConstant(plan.Effect.Prefix[0], 0);
            }
            at = EmitBranchCall(plan.Effect.Call, at);
            owner.EmitConstant(((Expr.Literal)plan.Drop.Arguments[1]).Value, 1);
            ReloadOutgoingY(3 - trim, 2);
            owner.EmitConstant(((Expr.Literal)plan.Drop.Arguments[0]).Value, 0);
            at = EmitBranchCall(plan.Drop, at);
            Add(
                plan.Advance,
                6 - trim,
                0,
                ref at
            );
            EmitOwnedRecordHeap(plan.Envelope.Contents.Items.Count + 4 + 2 * ConsHeapWords, 1);
            int source = 5 - trim;
            EmitEnvelopeColumn(
                plan.Envelope,
                3 - trim,
                0,
                0,
                field =>
            {
                if (field is Expr.Binary)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, source--);
                }
            }
            );
            Add(
                plan.Increment,
                6 - trim,
                1,
                ref at
            );
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.Op(PutList, YRegisterTag, trim != 0 ? 6 : 0);
            owner.Operand(YRegisterTag, 1 - trim);
            owner.Operand(XRegisterTag, 7);
            ReloadOutgoingY(4 - trim, 4);
            ReloadOutgoingY(5 - trim, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                5
            );
            owner.EmitConstant(((Expr.Literal)plan.Tail.Arguments[1]).Value, 1);
            ReloadOutgoingY(2 - trim, 6);
            ReloadOutgoingY(8 - trim, 0);
            EmitBranchTail(plan.Tail, 9 - trim, at);

            void Add(
                Expr.Binary increment,
                int slot,
                int target,
                ref BeamSourceLocation previous
            )
            {
                owner.EmitArithmeticLine(increment.SourceLine, ref previous);
                EmitCheckedArithmetic(increment.Operator, target);
                owner.EmitTypedRegister(
                    slot,
                    IntegerTypeBits,
                    lower: minimum,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(((Expr.Literal)increment.Right).Value);
                owner.Operand(XRegisterTag, target);
            }
        }

        private void EmitEnvelopeRoutes(EnvelopeRoutes routes, long minimum, BeamSourceLocation at)
        {
            int remaining = Label();
            int more = Label();
            owner.Op(ExactEqualTest, LabelTag, remaining);
            owner.EmitTypedRegister(7, AtomTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(routes.DirectTag);
            EmitEnvelopeStep(routes.Direct, minimum, at);
            Mark(remaining);
            owner.EmitSlotKills([7]);
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(routes.Compute, at);
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.EmitTypedRegister(0, NumberTypeBits, lower: routes.Bound);
            owner.LiteralOperand(routes.Limit);
            ReloadOutgoingY(5, 0);
            for (int i = 0; i < 3; ++i)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    i,
                    YRegisterTag,
                    8 - i
                );
            }
            EmitRangeTrim(6, 3);
            var previous = EmitBranchCall(routes.Project, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitColumnList(routes.Log, (XRegisterTag, 0));
            previous = EmitBranchCall(routes.Log.Call, previous);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            previous = EmitBranchCall(routes.Cancel, previous);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(routes.Finish, 2, previous);
            Mark(more);
            EmitEnvelopeStep(routes.Measured, minimum, at);
        }

        private bool TryEmitEnvelopeCounter(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var a, Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable counter,
                        Erlang.Pattern.Variable total, var b, var c, var d, Erlang.Pattern.Variable items], Body: Expr.Call end
                },
                {
                    Guard: null, Patterns: { Count: 8 } parameters, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable pid, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable initial, Expr.Call self, Expr.Variable input]
                            } launch
                        },
                        Expr.Receive { Timeout: null, After: null, Clauses: [var signal, var error, var success] }]
                    }
                }]
                || IsWildcard(counter) || counter.Name != total.Name || IsWildcard(items) || !IndependentVariables([a, b, c, d], items, counter)
                || !MatchesVariables(end.Arguments, items) || !TryResolveOrdinaryCallTarget(end, out _) || !IsReceiverSelf(self)
                || !IndependentVariables(parameters, pid) || parameters.Any(IsWildcard) || IsWildcard(pid)
                || !TryResolveOrdinaryCallTarget(launch, out _))
            {
                return false;
            }

            var args = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (initial.Name != args[0].Name || input.Name != args[5].Name
                || ReadFailureRoutes(
                    signal,
                    error,
                    pid,
                    args
                ) is not { } failures
                || ReadEnvelopeRoutes(
                    function,
                    success,
                    pid,
                    args
                ) is not { } routes
                || ReadEnvelopeBounds(function, routes) is not { } bounds)
            {
                return false;
            }

            bool typedPid = ReturnsSpawnedPid(launch);
            int start = Label();
            int scan = Label();
            int wide = Label();
            int other = Label();
            int narrow = Label();
            int regular = Label();
            int skip = owner.nextLabel + 2;
            int wait = skip + 1;
            owner.EmitAtomTest(
                1,
                key.Name,
                start,
                AtomTypeBits
            );
            owner.Op(ExactEqualTest, LabelTag, start);
            owner.EmitTypedRegister(3, NumberTypeBits, lower: bounds.Data);
            owner.EmitTypedRegister(2, IntegerTypeBits, lower: bounds.Counter);
            owner.MoveToX0(XRegisterTag, 7);
            EmitPreparedTail(end, location);
            Mark(start);
            EmitBranchFrame(8, 1);
            EmitReceiverSelf(1);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                2
            );
            var at = EmitBranchCall(launch, location);
            SaveOutgoingX(0, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, narrow), (3, wide)]);
            Mark(wide);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, failures.Signal.Name, skip);
            VerifySender(2);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                2,
                8
            );
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitRecordTest(
                other,
                YRegisterTag,
                8,
                failures.Detail,
                2
            );
            EmitReplyFailure(failures.Nested, at, project: true);
            Mark(other);
            EmitReplyFailure(failures.Other, at);
            Mark(narrow);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitRecordTest(
                regular,
                XRegisterTag,
                0,
                (Atom)failures.Direct.Error,
                2
            );
            VerifySender(1);
            EmitReplyFailure(failures.Direct, at, retained: true);
            Mark(regular);
            VerifySender(1);
            SaveOutgoingX(0, 0);
            owner.instructions.WriteByte(RemoveMessage);
            EmitEnvelopeRoutes(routes, bounds.Counter, at);
            Mark(Label());
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(Label());
            owner.Op(Wait, LabelTag, scan);

            return true;

            void VerifySender(int inputRegister)
            {
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, inputRegister);
                if (typedPid)
                {
                    owner.EmitTypedRegister(0, PidTypeBits, registerTag: YRegisterTag);
                }
                else
                {
                    owner.Operand(YRegisterTag, 0);
                }
            }
        }
    }
}
