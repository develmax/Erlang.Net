using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairedStream(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom end }], Body: var empty },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable tail] },
                            Value: Expr.Call produce
                        },
                    Expr.List { Items: [Expr.Variable first], Tail: Expr.Call recurse }]
                    }
                }]
                || !IsNilExpression(empty) || !DistinctBindings(input, item, tail)
                || item.Name != first.Name || !MatchesVariables(produce.Arguments, input) || !MatchesVariables(recurse.Arguments, tail)
                || !TryResolveOrdinaryCallTarget(produce, out var producer) || !TryResolveOrdinaryCallTarget(recurse, out var consumer)
                || !HasFixedTupleCallResult(produce, 2))
            {
                return false;
            }

            int more = Label();
            owner.EmitAtomTest(0, end.Name, more);
            owner.EmitLiteralReturn(Nil.Value);
            Mark(more);
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(produce with { Module = producer }, location);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(recurse with { Module = consumer }, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool ReadContextKey(Expr expression, out Term key)
        {
            key = null!;

            return expression is Expr.Call { Function: AutoImportNames.Get, Arguments: [var argument] } get
                && owner.ResolvesErlangBif(get) && TryFoldSourceConstant(argument, out key);
        }

        private void EmitContextValue(Term key, int destination)
        {
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, destination);
        }

        private void EmitContextTriple(Term tag, int value, int context)
        {
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, value);
            owner.Operand(XRegisterTag, context);
        }

        private bool TryEmitCaughtContext(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call call }, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal error, Expr.Variable detail, var onError] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable value],
                            Body: Expr.Tuple { Items: [Expr.Literal ok, Expr.Variable data, var onResult] }
                        }]
                    }
                }]
                || !DistinctBindings(input, reason) || !DistinctBindings(input, value)
                || detail.Name != reason.Name || data.Name != value.Name || !MatchesVariables(call.Arguments, input)
                || !TryResolveOrdinaryCallTarget(call, out var module)
                || !ReadContextKey(onError, out var failureKey) || !ReadContextKey(onResult, out var resultKey))
            {
                return false;
            }

            int caught = Label();
            int normal = Label();
            EmitFrameAllocation(1, 1);
            EnterCatch(0, caught);
            EmitBranchCall(call with { Module = module }, location);
            EndCatch(0, caught);
            owner.EmitRecordTest(
                normal,
                XRegisterTag,
                0,
                tag,
                2
            );
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitContextValue(failureKey, 1);
            EmitContextTriple(error.Value, 0, 1);
            owner.EmitFrameReturn(1);
            Mark(normal);
            EmitOwnedRecordHeap(4, 1);
            EmitContextValue(resultKey, 1);
            EmitContextTriple(ok.Value, 0, 1);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
