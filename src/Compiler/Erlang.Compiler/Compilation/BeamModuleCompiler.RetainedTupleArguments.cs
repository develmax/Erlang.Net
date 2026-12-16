using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitInterleavedLiteralTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable carried],
                    Body: Expr.Call
                    {
                        Arguments: [var seed, Expr.Variable data, var names, Expr.Variable saved]
                    } call
                }
                ]
                || !DistinctBindings(input, carried) || input.Name != data.Name || carried.Name != saved.Name
                || !HasOrdinaryClosedTryTarget(call)
                || !TryFoldSourceConstant(seed, out Term initial)
                || !TryFoldSourceConstant(names, out Term table) || !IsClosedNamedNumberList(table))
            {
                return false;
            }

            owner.EmitOrderedTailMoves([(1, 0), (3, 1)], [(0, initial), (2, table)]);
            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitRetainedTupleArguments(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match { Pattern: var firstDiscard, Value: Expr.Call first },
                                Expr.Match
                            {
                                Pattern: var secondDiscard,
                                Value: Expr.Call
                                {
                                    Arguments: [var prefix, Expr.Call
                                    {
                                        Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable tuple]
                                    } last]
                                } second
                            },
                                var result
                            ]
                    }
                }
                ]
                || !DistinctBindings(input) || tuple.Name != input.Name
                || !IsEffectWildcard(firstDiscard) || !IsEffectWildcard(secondDiscard)
                || !HasOrdinaryClosedTryTarget(first) || !HasOrdinaryClosedTryTarget(second)
                || index.Value.Sign <= 0 || index.Value > int.MaxValue
                || !IsElementOf(last, (int)index.Value, input.Name) || !owner.ResolvesErlangBif(last)
                || first.Arguments.Count < 2 || first.Arguments.Count >= FirstReservedXRegister
                || !TryFoldSourceConstant(prefix, out Term literal) || !TryFoldSourceConstant(result, out Term returned))
            {
                return false;
            }

            int count = first.Arguments.Count;
            for (int i = 0; i < count; i++)
            {
                if (first.Arguments[i] is not Expr.Call field || !IsElementOf(field, i + 1, input.Name)
                    || !owner.ResolvesErlangBif(field))
                {
                    return false;
                }
            }

            // Each successful element/2 establishes a tuple root. The next projection
            // can still fail at its original location if the tuple is too short.
            int import = owner.Import(ErlangModuleNames.Module, "element", 2);
            var at = location;
            for (int i = 0; i < count; i++)
            {
                var field = (Expr.Call)first.Arguments[i];
                owner.EmitCallLine(field, at);
                EmitChoiceElement(import, i + 1, i + 1);
                at = CallLocation(field, at);
            }

            EmitFrameAllocation(count + 1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitOrderedTailMoves(Enumerable.Range(0, count).Select(i => (i, i + 1)).ToList(), []);
            at = EmitBranchCall(first, at);
            owner.EmitCallLine(last, at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, import);
            owner.LiteralOperand(index);
            owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 0);
            owner.EmitConstant(literal, 0);
            EmitBranchCall(second, CallLocation(last, at));
            owner.EmitConstant(returned, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
