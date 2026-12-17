using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRecordModeCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 4
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable item,
                    Erlang.Pattern.Variable state, Erlang.Pattern.Variable check], Body: Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable input } selector, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom identity }], Body: Expr.Variable result },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom before }], Body: Expr.Sequence applyFirst },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom after }], Body: Expr.Sequence applyLast }]
                    } decision
                    }]
                || RangeExpressions(applyFirst) is not [var leftModule, var leftOption, Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call left
                }, Expr.Call verify]
                || RangeExpressions(applyLast) is not [Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable validated,
                    Value: Expr.Call prepare
                }, var rightModule, var rightOption, Expr.Call right]
                || input.Name != state.Name || result.Name != item.Name || new[] { identity, before, after }.Distinct().Count() != 3
                || !MatchesVariables(verify.Arguments, mapped, check) || !HasOrdinaryClosedTryTarget(verify)
                || !MatchesVariables(prepare.Arguments, item, check) || !HasOrdinaryClosedTryTarget(prepare)
                || Parse(
                    leftModule,
                    leftOption,
                    left,
                    item,
                    mapped
                ) is not { } first
                || Parse(
                    rightModule,
                    rightOption,
                    right,
                    validated,
                    validated
                ) is not { } last
                || !HasProvenRecordInput(
                    function,
                    2,
                    selector.Name,
                    selector.Arity
                ))
            {
                return false;
            }

            int same = Label();
            int post = Label();
            int pre = Label();
            int reject = Label();
            owner.EmitTuplePart(2, selector.Index, 4);
            owner.EmitMembershipSelect(
                4,
                reject,
                new[] { ((Term)identity, same), ((Term)before, post), ((Term)after, pre) }
                .OrderBy(entry => (Atom)entry.Item1, MapKeyOrder)
            );
            Mark(same);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            Mark(post);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            owner.EmitTuplePart(2, first.Module, 3);
            owner.EmitTuplePart(2, first.Option, 2);
            owner.EmitConstant(first.Function, 4);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var previous = EmitPreparedApply(
                left,
                3,
                null,
                location
            );
            ReloadOutgoingY(0, 1);
            EmitProtectedProjectionTail(verify, 1, previous);

            Mark(pre);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            previous = EmitBranchCall(prepare, location);
            EmitSavedRecordField(0, last.Module, 1);
            EmitSavedRecordField(0, last.Option, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                3
            );
            owner.EmitConstant(last.Function, 4);
            ReloadOutgoingY(1, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedApply(
                right,
                3,
                2,
                previous
            );
            EmitBinaryCaseFailure(decision, reject, 4);

            return true;

            (int Module, int Option, Atom Function)? Parse(
                Expr module,
                Expr option,
                Expr.Call call,
                Erlang.Pattern.Variable argument,
                Erlang.Pattern.Variable additional
            )
            {
                if (module is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable target,
                        Value: Expr.RecordAccess { Value: Expr.Variable a } moduleField
                    }
                    || option is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable value,
                        Value: Expr.RecordAccess { Value: Expr.Variable b } optionField
                    }
                    || call is not
                    {
                        DynamicRemote: true, Module: ErlangModuleNames.Module,
                        Function: AutoImportNames.Apply, Arguments: [Expr.Variable mod, Expr.Literal { Value: Atom operation },
                            Expr.List { Tail: null } args]
                    }
                    || !DistinctBindings(
                        key,
                        item,
                        state,
                        check,
                        target,
                        value,
                        additional
                    )
                    || a.Name != state.Name || b.Name != state.Name || mod.Name != target.Name
                    || moduleField.Name != selector.Name || moduleField.Arity != selector.Arity
                    || optionField.Name != selector.Name || optionField.Arity != selector.Arity
                    || !MatchesVariables(
                        args.Items,
                        value,
                        key,
                        argument
                    ))
                {
                    return null;
                }

                return (moduleField.Index, optionField.Index, operation);
            }
        }

        private bool TryEmitRecordModePair(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || !CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable state], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.RecordAccess { Value: Expr.Variable input } selector,
                        Right: Expr.Literal condition
                    }, Body: Expr.Call
                    {
                        Arguments: [var prefix, Expr.Variable supplied, Expr.Variable data, var extra]
                    } tail
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom keep },
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                    }, var ignored], Body: var retained
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom transform },
                        Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                    }, Erlang.Pattern.Variable context], Body: var mapped
                }]
                || !DistinctBindings(item, state) || input.Name != state.Name || supplied.Name != item.Name || data.Name != state.Name
                || !TryFoldSourceConstant(prefix, out var key) || !TryFoldSourceConstant(extra, out var suffix)
                || !HasOrdinaryClosedTryTarget(tail) || !DistinctBindings(a, b) || !IndependentVariables([ignored], a, b)
                || ReadProviderTuple(retained) is not { Items: [Expr.Literal original, Expr.Variable x, Expr.Variable y] }
                || !original.Value.Equals(keep) || x.Name != a.Name || y.Name != b.Name || transform.Equals(keep)
                || !DistinctBindings(left, right, context)
                || ReadProviderTuple(mapped) is not { Items: [Expr.Literal final, Expr.Call first, Expr.Call second] }
                || !MatchesVariables(first.Arguments, left, context) || !MatchesVariables(second.Arguments, right, context)
                || !HasOrdinaryClosedTryTarget(first) || !HasOrdinaryClosedTryTarget(second)
                || !HasProvenRecordInput(
                    function,
                    1,
                    selector.Name,
                    selector.Arity
                ))
            {
                return false;
            }

            int invoke = Label();
            int identical = Label();
            int fallback = Label();
            owner.EmitTuplePart(1, selector.Index, 2);
            EmitColumnComparison(2, condition.Value, fallback);
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 2, 3);
            owner.EmitMembershipSelect(2, failure, new[] { ((Term)keep, identical), ((Term)transform, invoke) }
                .OrderBy(entry => (Atom)entry.Item1, MapKeyOrder));
            Mark(invoke);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(0, 1, 0);
            var previous = EmitBranchCall(first, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(second, previous);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(final.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(identical);
            owner.instructions.WriteByte(Return);
            Mark(fallback);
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
                1
            );
            owner.EmitConstant(suffix, 3);
            owner.EmitConstant(key, 0);
            EmitPreparedTail(tail, location);

            return true;
        }
    }
}
