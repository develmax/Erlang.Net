using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitClosureBuilders(FunctionDefinition function)
        {
            if (owner.receiveScratchRegisters is not null || function.IsInlineFailure || variables.Count != 0
                || recursiveClosure is not null && (function.Arity != 1 || recursiveClosure is not
                { SelfName: null, GuardFailure: null, EntryPatternFailure: false }))
            {
                return false;
            }

            if (function.Arity == 2)
            {
                return TryEmitReportedMap(function) || TryEmitPairedCaptures(function);
            }
            if (function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var body }] || IsWildcard(input))
            {
                return false;
            }

            if (body is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun { SelfName: null } literal },
                    Expr.Call { Arguments: [Expr.Variable named, Expr.Variable source] } use]
                }
                && DistinctBindings(input, callback) && named.Name == callback.Name && source.Name == input.Name
                && TryResolveOrdinaryCallTarget(use, out _) && HasClosureInputs(literal, [input]))
            {
                owner.EmitClosureAllocation(0, 1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                EmitGeneralClosure(literal, heapChecked: true);
                EmitPreparedTail(use, location);

                return true;
            }

            if (body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable field, Value: Expr.Call
                        {
                            Function: AutoImportNames.Element,
                            Arguments: [Expr.Literal index, Expr.Variable basis]
                        } get
                    },
                    Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call { Arguments: [Expr.Variable selector, Expr.Literal key] } read },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            Function: AutoImportNames.Setelement,
                            Arguments: [Expr.Literal position, Expr.Variable original, Expr.Variable value]
                        } update
                    },
                    Expr.Call { Arguments: [Expr.Variable id, Expr.Variable changed, Expr.Literal option] } finish]
                }
                && DistinctBindings(
                    input,
                    field,
                    data,
                    result
                ) && basis.Name == input.Name && original.Name == input.Name
                && selector.Name == field.Name && value.Name == data.Name && id.Name == field.Name && changed.Name == result.Name
                && owner.ResolvesErlangBif(get) && owner.ResolvesErlangBif(update)
                && TryResolveOrdinaryCallTarget(read, out _) && TryResolveOrdinaryCallTarget(finish, out _))
            {
                owner.EmitCallLine(get, location);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, get.Function, 2));
                owner.LiteralOperand(index.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitBranchFrame(2, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(key.Value, 1);
                var at = EmitBranchCall(read, CallLocation(get, location));
                ReloadOutgoingY(1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitSlotKills([1]);
                owner.EmitConstant(position.Value, 0);
                at = EmitBranchCall(update, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(option.Value, 2);
                ReloadOutgoingY(0, 0);
                EmitBranchTail(finish, 2, at);

                return true;
            }

            if (body is not Expr.Tuple { Items: [Expr.Variable retained, Expr.List { Items: [var a, var b], Tail: null }] }
                || retained.Name != input.Name || ReadProjection(a) is not { } first || ReadProjection(b) is not { } second)
            {
                return false;
            }

            EmitFrameAllocation(1, 2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(first.Key);
            var previous = EmitBranchCall(first.Call, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(second.Key);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(second.Call, previous);
            EmitOwnedRecordHeap(3 * 3 + 2 * ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(second.Label);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(first.Label);
            owner.Operand(YRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            return true;

            (Term Label, Term Key, Expr.Call Call)? ReadProjection(Expr expression) =>
                expression is Expr.Tuple
                {
                    Items: [Expr.Literal label, Expr.Call
                    {
                        Arguments: [
                    Expr.Tuple { Items: [Expr.Variable arg, Expr.Literal suffix] }]
                    } call]
                }
                && arg.Name == input.Name && TryResolveOrdinaryCallTarget(call, out _) ? (label.Value, suffix.Value, call) : null;
        }

        private static bool HasClosureInputs(Expr.Fun closure, Erlang.Pattern.Variable[] scope, params Erlang.Pattern.Variable[] required)
        {
            var bindings = scope.ToDictionary(x => x.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(closure, bindings);

            return captures.Count == required.Length && required.All(x => captures.ContainsKey(x.Name));
        }

        private bool TryEmitReportedMap(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom condition },
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable handle] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable items, Value: Expr.Call
                            {
                                Arguments: [Expr.Literal seed,
                            Expr.Call { Arguments.Count: 0 } producer]
                            } prepare
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Fun { SelfName: null } transform, Expr.Variable source]
                            } map
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable output, var literal, Expr.List
                            {
                                Tail: null, Items: [
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable values] }]
                            }]
                        } report,
                        Expr.Call { Arguments: [Expr.Fun { SelfName: null } consume, Expr.Variable remaining] } apply,
                        Expr.Call close]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Literal fallback }]
                || !IndependentVariables([a, b]) || !DistinctBindings(handle, items, mapped) || items.Name != source.Name || handle.Name != output.Name
                || values.Name != mapped.Name || items.Name != remaining.Name || !MatchesVariables(close.Arguments, handle)
                || !AttributeLiteral.TryNormalizeConstant(literal, out var format)
                || !HasClosureInputs(transform, [handle, items]) || !HasClosureInputs(consume, [handle, items, mapped], handle)
                || new[] { producer, prepare, map, report, apply, close }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int failed = Label();
            owner.EmitAtomTest(0, condition.Name, failed);
            owner.EmitCatchTagTest(1, success.Name, failed);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(producer, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(seed.Value, 0);
            at = EmitBranchCall(prepare, at);
            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(transform, heapChecked: true, destination: 1);
            SaveOutgoingX(0, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(map, at);
            EmitTaggedRegisterResult(tag, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            EmitSavedTuplePart(
                1,
                1,
                YRegisterTag,
                1
            );
            owner.EmitConstant(format, 1);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(report, at);
            owner.EmitClosureAllocation(1, 0, 1);
            variables.Add(handle.Name, 1);
            EmitGeneralClosure(consume, heapChecked: true);
            variables.Remove(handle.Name);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(apply, at);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(close, 1, at);
            Mark(failed);
            owner.EmitConstant(fallback.Value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitPairedCaptures(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected, Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Tuple { Items: [Expr.Variable input, Expr.Literal key] }]
                            } read
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable values] },
                            Value: Expr.Call { Arguments: [Expr.Fun { SelfName: null } first] } run
                        } match,
                    Expr.Call { Arguments: [Expr.Fun { SelfName: null } second, Expr.Variable source] } finish]
                    }
                }]
                || !DistinctBindings(
                    a,
                    b,
                    selected,
                    values
                ) || input.Name != b.Name || source.Name != values.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(run, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || !HasClosureInputs(
                    first,
                    [a, b, selected],
                    b,
                    selected
                )
                || !HasClosureInputs(
                    second,
                    [a, b, selected, values],
                    a,
                    b
                ))
            {
                return false;
            }

            int bad = Label();
            EmitFrameAllocation(2, 2, 3);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(key.Value);
            var at = EmitBranchCall(read, location);
            var old = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [a.Name] = 0, [b.Name] = 1, [selected.Name] = 2 };
            variables.Add(a.Name, 1);
            variables.Add(b.Name, 0);
            owner.EmitClosureAllocation(2, 1, 1);
            EmitGeneralClosure(first, heapChecked: true, x0Capture: selected.Name);
            at = EmitBranchCall(run, at);
            owner.EmitCatchTagTest(0, ok.Name, bad);
            owner.EmitClosureAllocation(2, 1, 1);
            EmitGeneralClosure(second, heapChecked: true, destination: 1);
            variables.Remove(a.Name);
            variables.Remove(b.Name);
            entryCaptureOrder = old;
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchTail(finish, 2, at);
            EmitTupleFormatFailure(bad, match, 0);

            return true;
        }
    }
}
