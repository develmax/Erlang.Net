using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectionFoldEffects(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
                return false;

            if (recursiveClosure is { SelfName: null, GuardFailure: not null, CaptureCount: 3 })
                return TryEmitProjectedIndexedEffect(function);

            return recursiveClosure is { SelfName: null, GuardFailure: null, CaptureCount: 1 }
                && TryEmitIndexedEffect(function);
        }

        private bool TryEmitIndexedEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable count, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, var literal] } start,
                    Expr.Call { Arguments: [Expr.Variable c, Expr.Variable d, Expr.Variable e, var seed] } use,
                    Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer step } } add]
                    }
                }] || !DistinctBindings(input, count, context) || a.Name != context.Name || b.Name != count.Name
                || c.Name != context.Name || d.Name != count.Name || e.Name != input.Name || previous.Name != count.Name
                || !TryResolveOrdinaryCallTarget(start, out _) || !TryResolveOrdinaryCallTarget(use, out _)
                || !TryFoldSourceConstant(literal, out var value) || !TryFoldSourceConstant(seed, out var initial))
                return false;

            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitConstant(value, 2);
            var at = EmitBranchCall(start, location);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(initial, 3);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(use, at);
            EmitIndexResult(add, step, at);

            return true;
        }

        private void EmitIndexResult(Expr.Binary add, Integer step, BeamSourceLocation previous)
        {
            owner.EmitArithmeticLine(add.SourceLine, ref previous);
            EmitCheckedArithmetic(add.Operator, 0);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        private bool TryEmitProjectedIndexedEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, Erlang.Pattern.Variable z] },
                    Erlang.Pattern.Variable index, Erlang.Pattern.Variable ownerValue, Erlang.Pattern.Variable handle, Erlang.Pattern.Variable scale],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call first, Expr.Call second, Expr.Call third,
                    Expr.Call
                        {
                            Arguments: [Expr.Variable context, Expr.Variable key,
                        Expr.Binary { Operator: ErlangOperators.Multiply, Left: Expr.Variable v, Right: Expr.Variable factor } product]
                        } last,
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable counted,
                            Right: Expr.Literal { Value: Integer step }
                        } add]
                    }
                }] || !DistinctBindings(
                    x,
                    y,
                    z,
                    index,
                    ownerValue,
                    handle,
                    scale
                )
                || !MatchesVariables(first.Arguments, handle, x) || !MatchesVariables(second.Arguments, handle, y)
                || !MatchesVariables(
                    third.Arguments,
                    ownerValue,
                    index,
                    handle
                )
                || context.Name != ownerValue.Name || key.Name != index.Name || v.Name != z.Name || factor.Name != scale.Name
                || counted.Name != index.Name || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryResolveOrdinaryCallTarget(third, out _) || !TryResolveOrdinaryCallTarget(last, out _))
                return false;

            int fail = Label();
            EmitTupleArityGuard(0, 3, fail);
            EmitFrameAllocation(5, 5);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            SaveOutgoingX(1, 4);
            owner.EmitTuplePart(0, 0, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(first, location);
            owner.EmitTuplePart(
                3,
                1,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(second, at);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(4, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 4);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(third, at);
            owner.EmitTuplePart(
                2,
                2,
                0,
                YRegisterTag
            );
            owner.EmitArithmeticLine(product.SourceLine, ref at);
            EmitCheckedArithmetic(product.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(3, 1);
            at = EmitBranchCall(last, at);
            EmitIndexResult(add, step, at);
            Mark(fail);
            EmitClosureFailureCall(2);

            return true;
        }

        private bool TryEmitFoldProvider(FunctionDefinition function, int failure)
        {
            if (ReadPairProvider(function) is not { } plan
                || plan.Binding.Pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable result] }
                || plan.Body.Items is not [_, Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.List { Tail: null } list]
                } again]
                || again.Function != function.Name || !MatchesVariables(list.Items, plan.Owner, result)
                || !DistinctBindings(plan.Owner, plan.Provider, result)
                || plan.Alternate.Items is not [
                    Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: var basis },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable style,
                    Value: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.All, DynamicRemote: false,
                            Arguments: [Expr.Fun { SelfName: null } check, Expr.Variable elements]
                        } all,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var positive },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var negative }]
                    }
                },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable context, Value: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable parent, Expr.List
                        {
                            Tail: null, Items: [Expr.Tuple
                            {
                                Items: [
                            Expr.Literal { Value: Atom option }, Expr.Variable selected]
                            }]
                        }]
                    } create
                },
                    Expr.Match { Pattern: Erlang.Pattern.Variable item, Value: Expr.Call { Arguments: [] } acquire },
                    Expr.Match { Pattern: Erlang.Pattern.Variable factor, Value: Expr.Call { Arguments: [] } get },
                    Expr.Match { Pattern: Erlang.Pattern.Variable cb, Value: Expr.Fun { SelfName: null } callback },
                    Expr.Call { Arguments: [Expr.Variable a, var start, Expr.Variable columns] } first,
                    Expr.Call release,
                    Expr.Match { Pattern: Erlang.Pattern.Variable cb2, Value: Expr.Fun { SelfName: null } callback2 },
                    Expr.Call { Arguments: [Expr.Variable b, var from, Expr.Variable rows] } second,
                    Expr.Tuple { Items: [Expr.Variable ownerResult, var state] }]
                || !DistinctBindings([plan.Context, .. plan.Fields, initial, style, context, item, factor, cb, cb2])
                || elements.Name != plan.Fields[0].Name || columns.Name != elements.Name || rows.Name != plan.Fields[1].Name
                || selected.Name != style.Name || parent.Name != plan.Context.Name || a.Name != cb.Name || b.Name != cb2.Name
                || ownerResult.Name != context.Name || !MatchesVariables(release.Arguments, item)
                || ReadProviderTuple(state) is not { Items: [Expr.Literal { Value: Atom stateTag }, Expr.Variable tail] }
                || tail.Name != plan.Fields[2].Name || !TryFoldSourceConstant(basis, out var baseValue)
                || !TryFoldSourceConstant(start, out var seed) || !TryFoldSourceConstant(from, out var otherSeed)
                || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(acquire, out _)
                || !TryResolveOrdinaryCallTarget(get, out _) || !TryResolveOrdinaryCallTarget(first, out _)
                || !TryResolveOrdinaryCallTarget(release, out _) || !TryResolveOrdinaryCallTarget(second, out _))
                return false;

            Erlang.Pattern.Variable[] scope = [plan.Context, .. plan.Fields, initial];
            Erlang.Pattern.Variable[] extended = [.. scope, style, context, item, factor];
            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal) { [initial.Name] = baseValue };
            if (!HasClosureInputs(check, scope) || !HasClosureInputs(
                callback,
                extended,
                context,
                item,
                factor
            )
                || !HasClosureInputs(callback2, [.. extended, cb], context)
                || !TryFoldSourceConstant(SubstituteConstants(positive, bindings), out var yes)
                || !TryFoldSourceConstant(SubstituteConstants(negative, bindings), out var no))
                return false;

            int alternative = Label();
            int other = Label();
            int join = Label();
            int bad = Label();
            EmitProviderHead(
                plan,
                failure,
                alternative,
                1
            );
            EmitDetailRecordTest(
                0,
                2,
                tag,
                bad
            );
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitProtectedProjectionTail(again, 1, location);

            Mark(alternative);
            EmitTupleArityGuard(3, plan.Fields.Length, failure);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 4);
            owner.EmitClosureHeap(0, 4, 1);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            EmitGeneralClosure(check, heapChecked: true);
            SaveRequestField(3, 0, 1);
            ReloadOutgoingY(1, 1);
            var at = EmitBranchCall(all, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, other);
            owner.EmitConstant(yes, 0);
            JumpTo(join);
            Mark(other);
            owner.EmitConstant(no, 0);
            Mark(join);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3 + ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(option);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(3, 0);
            EmitFrameInitialization(3, 4);
            at = EmitBranchCall(create, at);
            SaveOutgoingX(0, 3);
            at = EmitBranchCall(acquire, at);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(get, at);
            owner.EmitClosureAllocation(3, 1, 1);
            EmitMixedCapture(
                callback,
                factor.Name,
                0,
                0,
                XRegisterTag,
                (context.Name, 3),
                (item.Name, 0)
            );
            ReloadOutgoingY(1, 2);
            owner.EmitConstant(seed, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 3);
            at = EmitBranchCall(first, at);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(release, at);
            owner.EmitClosureAllocation(1, 0, 1);
            EmitOrderedCapture(callback2, 0, (context.Name, 1));
            owner.EmitTuplePart(
                0,
                1,
                2,
                YRegisterTag
            );
            owner.EmitConstant(otherSeed, 1);
            EmitBranchCall(second, at);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3 + 3);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitTuplePart(
                0,
                2,
                0,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(stateTag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 1), (XRegisterTag, 0));
            owner.EmitFrameReturn(2);
            EmitProviderFailure(plan, bad);

            return true;
        }
    }
}
