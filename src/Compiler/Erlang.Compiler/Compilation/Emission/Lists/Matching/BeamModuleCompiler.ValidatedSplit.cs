using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitValidatedSplit(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.SplitWith,
                            DynamicRemote: false, Arguments: [Expr.Fun { SelfName: null } test, Expr.Variable source]
                        } split,
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable key, Erlang.Pattern.List
                                {
                                    Items: [Erlang.Pattern.Literal delimiter], Tail: Erlang.Pattern.Variable rest
                                }]
                            }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactNotEqual or ErlangOperators.NumericNotEqual,
                                Left: Expr.Variable inspected, Right: Expr.List { Items.Count: 0, Tail: null }
                            },
                            Body: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable before, var option] } verify, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable unchanged],
                                    Body: Expr.Tuple
                                    {
                                        Items: [Expr.Call
                                        {
                                            Arguments: [Expr.Call
                                            {
                                                Arguments: [
                                                Expr.Variable selected, var mode]
                                            } prepare]
                                        } convert, Expr.Call finish]
                                    }
                                },
                                { Guard: null, Patterns: [var any], Body: var invalid }]
                            }
                        },
                                .., { Guard: null, Patterns: [var fallback], Body: var missing }]
                    }
                }]
                || !IsWildcard(any) || !IsWildcard(fallback) || !DistinctBindings(input, key, rest)
                || source.Name != input.Name || inspected.Name != key.Name || before.Name != key.Name
                || selected.Name != key.Name || unchanged.Name != key.Name || !MatchesVariables(finish.Arguments, rest)
                || !TryFoldSourceConstant(missing, out var absent) || !TryFoldSourceConstant(invalid, out var error)
                || !TryFoldSourceConstant(option, out var check) || !TryFoldSourceConstant(mode, out var adjustment)
                || !TryResolveOrdinaryCallTarget(verify, out _) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || ClosureCaptures.Capture(test, new Dictionary<string, Term> { [input.Name] = Nil.Value }).Count != 0)
            {
                return false;
            }
            var arms = ((Expr.Case)function.Clauses[0].Body).Clauses;
            foreach (var arm in arms.Skip(1).SkipLast(1))
            {
                if (!TryFoldSourceConstant(arm.Body, out var value) || !absent.Equals(value) || arm.Guard is not null)
                {
                    return false;
                }
            }

            int reject = Label();
            int end = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 1, 1);
            EmitFrameInitialization(0, 2);
            EmitGeneralClosure(test, heapChecked: true, destination: 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(split, location);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, end);
            owner.EmitListParts(
                1,
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.Op(ExactEqualTest, LabelTag, end);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(delimiter.Value);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                0
            );
            owner.Op(ExactNotEqualTest, LabelTag, end);
            owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(Nil.Value);
            owner.EmitConstant(check, 1);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(verify, at);
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(0, ConsTypeBits, registerTag: YRegisterTag);
            owner.EmitConstant(adjustment, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(prepare, at);
            at = EmitBranchCall(convert, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(finish, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(reject);
            owner.EmitConstant(error, 0);
            owner.EmitFrameReturn(2);
            Mark(end);
            owner.EmitConstant(absent, 0);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
