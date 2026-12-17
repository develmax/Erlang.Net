using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRetainedEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (function.Clauses is [{ Patterns: [..], Body: Expr.Sequence steps } row])
            {
                if (row.Guard is not null)
                {
                    return TryEmitObservedMapping(row, steps);
                }

                if (HasUnconditionalParameters(row) && row.Patterns.All(p => p is Erlang.Pattern.Variable))
                {
                    var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();

                    return TryEmitSelfAppliedTail(parameters, steps)
                        || TryEmitChangeNotification(function, parameters, steps)
                        || TryEmitRetainedBifResult(parameters, steps);
                }
            }

            return TryEmitLoopElementProjection(function) || TryEmitCountedPoll(function);
        }

        private bool TryEmitSelfAppliedTail(Erlang.Pattern.Variable[] parameters, Expr.Sequence steps)
        {
            if (parameters is not [var first, _, ..] || !DistinctBindings(parameters)
                || steps.Items is not [
                    Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable input, Expr.Call self] } effect,
                    Expr.Call tail
                ] || first.Name != input.Name || !IsReceiverSelf(self) || !MatchesVariables(tail.Arguments, parameters[1..])
                || !TryResolveOrdinaryCallTarget(tail, out var module))
            {
                return false;
            }

            if (!TryResolveOrdinaryCallTarget(effect, out var target))
            {
                if (effect.Function != AutoImportNames.GroupLeader || !owner.ResolvesErlangBif(effect))
                {
                    return false;
                }

                target = ErlangModuleNames.Module;
            }

            int size = parameters.Length - 1;
            EmitFrameAllocation(parameters.Length, size);
            for (int i = size; i > 0; i--)
            {
                SaveOutgoingX(i, size - i);
            }

            EmitReceiverSelf(1);
            var at = EmitBranchCall(effect with { Module = target }, location);
            for (int i = size - 1; i >= 0; i--)
            {
                ReloadOutgoingY(size - i - 1, i);
            }

            EmitPreparedFrameTail(new EntryCall(
                tail,
                module,
                [],
                []
            ), at, size);

            return true;
        }

        private bool TryEmitObservedMapping(Clause row, Expr.Sequence steps)
        {
            if (row.Patterns is not [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                || row.Guard is null || !IsDirectStateBif(row.Guard, AutoImportNames.IsAtom, first.Name)
                || steps.Items is not [
                    var initial,
                    Expr.Match { Pattern: Erlang.Pattern.Variable seed, Value: Expr.Call { Arguments: [] } load },
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call transform },
                    Expr.Call { Arguments: [Expr.FunctionReference callback, Expr.Variable value] } observe,
                    Expr.Variable returned
                ] || !DistinctBindings(
                    first,
                    second,
                    seed,
                    result
                ) || value.Name != result.Name || returned.Name != result.Name
                || !MatchesVariables(
                    transform.Arguments,
                    seed,
                    first,
                    second
                )
                || !entries.TryGetValue((callback.Name, callback.Arity), out var entry)
                || !TryResolveOrdinaryCallTarget(transform, out var mapper)
                || !TryResolveOrdinaryCallTarget(load, out var reader) || !TryResolveOrdinaryCallTarget(observe, out var observer))
            {
                return false;
            }

            if (initial is Expr.Match match && IsEffectWildcard(match.Pattern))
            {
                initial = match.Value;
            }

            if (initial is not Expr.Call call || ReadEntryCall(call, []) is not { } setup)
            {
                return false;
            }

            owner.Op(IsAtom, LabelTag, owner.nextLabel - 2);
            owner.Operand(XRegisterTag, 0);
            EmitBranchFrame(2, 0);
            EmitEntryCall(setup);
            var at = EmitBranchCall(load with { Module = reader }, CallLocation(call, location));
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(1, 2);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(transform with { Module = mapper }, at);
            owner.EmitClosureAllocation(0, 1, 1);
            owner.EmitDeclaredFunctionReference(callback, entry, 1);
            SaveOutgoingX(0, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(observe with { Module = observer }, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitRetainedBifResult(Erlang.Pattern.Variable[] parameters, Expr.Sequence steps)
        {
            if (parameters is not [_, var argument] || steps.Items is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable binding,
                    Value: Expr.Call
                    {
                        Arguments: [
                        Expr.Call { DynamicRemote: false, Function: AutoImportNames.Node or AutoImportNames.Self, Arguments: [] } identity,
                        Expr.Call { Arguments: [var fixedValue, Expr.Variable input] } prepare
                    ]
                    } combine
                },
                Expr.Call use,
                Expr.Literal result
            ] || input.Name != argument.Name || !DistinctBindings([.. parameters, binding])
                || !owner.ResolvesErlangBif(identity) || !MatchesVariables(use.Arguments, binding)
                || !AttributeLiteral.TryNormalizeConstant(fixedValue, out var constant)
                || !TryResolveOrdinaryCallTarget(prepare, out var nested)
                || !TryResolveOrdinaryCallTarget(combine, out var target)
                || !TryResolveOrdinaryCallTarget(use, out var consumer))
            {
                return false;
            }

            EmitFrameAllocation(2, 1);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, identity.Function, 0));
            owner.Operand(YRegisterTag, 0);
            owner.EmitConstant(constant, 0);
            var at = EmitBranchCall(prepare with { Module = nested }, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            at = EmitBranchCall(combine with { Module = target }, at);
            EmitBranchCall(use with { Module = consumer }, at);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitLoopElementProjection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable, var nil], Body: var empty },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable index,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }
                    ],
                    Body: Expr.List
                    {
                        Items: [Expr.Call { DynamicRemote: false, Function: AutoImportNames.Element } projection],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recurse
                    }
                }
            ] || !IsNilExpression(empty) || !IsEmptyListPattern(nil) || !DistinctBindings(index, head, tail)
                || !MatchesVariables(projection.Arguments, index, head) || !owner.ResolvesErlangBif(projection)
                || recurse.Function != function.Name || !MatchesVariables(recurse.Arguments, index, tail))
            {
                return false;
            }

            Integer? value = null;
            if (!HasOnlyLocalCalls(
                function,
                2,
                (_, call) =>
                {
                    if (ReferenceEquals(call, recurse))
                    {
                        return true;
                    }

                    if (call.Arguments[0] is not Expr.Literal { Value: Integer number }
                        || value is not null && !value.Equals(number))
                    {
                        return false;
                    }

                    value = number;

                    return true;
                }
            ) || value is null)
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int done = Label();
            owner.EmitNonemptyList(1, done);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitCallLine(projection, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, projection.Function, 2));
            owner.LiteralOperand(value);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            EmitBranchCall(recurse, CallLocation(projection, location));
            ReturnSavedHead();
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 1, info);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitChangeNotification(FunctionDefinition function, Erlang.Pattern.Variable[] parameters, Expr.Sequence steps)
        {
            if (parameters is not [var receiver, var prior] || steps.Items is not [
                Expr.Call action,
                Expr.Case
                {
                    Value: Expr.Call read, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Variable equal], Body: Expr.Call { Module: null, DynamicRemote: false } same },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Variable destination, Right: Expr.Tuple
                                {
                                    Items: [
                                        Expr.Call { DynamicRemote: false, Function: AutoImportNames.Node or AutoImportNames.Self, Arguments: [] } identity,
                                        Expr.Literal label, Expr.Variable update
                                    ]
                                }
                            } send,
                            Expr.Call { Module: null, DynamicRemote: false } next
                        ]
                        }
                    }
                ]
                }
            ] || !DistinctBindings(receiver, prior, value) || prior.Name != equal.Name
                || same.Function != function.Name || next.Function != function.Name
                || !MatchesVariables(same.Arguments, parameters) || !MatchesVariables(next.Arguments, receiver, value)
                || !owner.ResolvesErlangBif(identity) || destination.Name != receiver.Name || update.Name != value.Name
                || ReadEntryCall(action, []) is not { } initial || ReadEntryCall(read, []) is not { } probe)
            {
                return false;
            }

            int changed = Label();
            EmitBranchFrame(2, 1);
            EmitEntryCall(initial);
            EmitEntryCall(probe, CallLocation(action, location));
            var at = CallLocation(read, location);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, changed);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitPreparedFrameTail(new EntryCall(
                same,
                null,
                [],
                []
            ), at, 3);
            Mark(changed);
            EmitOwnedRecordHeap(4, 0);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, identity.Function, 0));
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(label.Value);
            owner.Operand(YRegisterTag, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            ReloadOutgoingY(1, 0);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), at, 2);

            return true;
        }

        private bool TryEmitCountedPoll(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer limit }], Body: Expr.Call stop },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable counter], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call action,
                        Expr.Case
                        {
                            Value: Expr.Call read, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom retry }],
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                                        Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer step }
                                    } update]
                                } recurse
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Call next }
                        ]
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(counter, value) || previous.Name != counter.Name || recurse.Function != function.Name
                || ReadEntryCall(stop, [], allowControlTransfer: true) is not { } done
                || ReadEntryCall(action, []) is not { } initial || ReadEntryCall(read, []) is not { } probe
                || ReadEntryCall(next, [value.Name]) is not { } tail
                || !HasOnlyLocalCalls(function, 1, (_, call) =>
                    ReferenceEquals(call, recurse) || call.Arguments[0] is Expr.Literal { Value: Integer }))
            {
                return false;
            }

            int poll = Label();
            int found = Label();
            owner.Op(ExactEqualTest, LabelTag, poll);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(limit);
            EmitRegisterTailCall(done);
            Mark(poll);
            EmitBranchFrame(1, 0);
            EmitEntryCall(initial);
            EmitEntryCall(probe, CallLocation(action, location));
            var at = CallLocation(read, location);
            owner.EmitAtomTest(0, retry.Name, found);
            var arithmetic = at;
            owner.EmitArithmeticLine(update.SourceLine, ref arithmetic);
            EmitCheckedArithmetic(update.Operator, 0);
            owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                recurse,
                null,
                [],
                []
            ), arithmetic, 1);
            Mark(found);
            EmitEntryCallArguments(tail);
            EmitPreparedFrameTail(tail, at, 1);

            return true;
        }
    }
}
