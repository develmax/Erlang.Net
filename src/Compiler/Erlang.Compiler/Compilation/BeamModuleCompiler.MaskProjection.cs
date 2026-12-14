using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful fold always supplies at least one mask. Compare
        // its head using the inferred interval and the rest as a single
        // literal. Keep separate call lines even for identical consumers.
        private bool TryEmitMaskProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, _, _, _, _] } select,
                        Clauses: [var exact, var any]
                    }
                }]
                || IsWildcard(input) || input.Name != source.Name || !HasOrdinaryClosedTryTarget(select)
                || !ReadSplitConstants(select, out var constants)
                || exact.Patterns is not [Erlang.Pattern.Tuple
                {
                    Items: [_, _, Erlang.Pattern.List
                    { Items: [Erlang.Pattern.Literal { Value: Integer head }, _, ..] fields, Tail: null }]
                }]
                || fields.Any(item => item is not Erlang.Pattern.Literal { Value: Integer })
                || any.Patterns is not [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Variable a,
                    Erlang.Pattern.Variable b, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable token],
                        Tail: Erlang.Pattern.Variable tail
                    }]
                }]
                || !DistinctBindings(
                    input,
                    a,
                    b,
                    token,
                    tail
                )
                || ReadArm(exact, input) is not { } yes || ReadArm(any, input) is not { } no
                || ReadMaskFold(localFunctions[(select.Function, 5)]) is not { } flow)
            {
                return false;
            }

            var remaining = Term.List(fields.Skip(1).Cast<Erlang.Pattern.Literal>().Select(item => item.Value).ToArray());
            int other = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitIndependentCallMoves(constants);
            var at = EmitBranchCall(select, location);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                flow.Maximum
            );
            owner.LiteralOperand(head);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.LiteralOperand(remaining);
            Finish(yes);
            Mark(other);
            Finish(no);

            return true;

            (Expr.Call Inner, Expr.Call Outer)? ReadArm(Clause arm, Erlang.Pattern.Variable parameter)
            {
                if (arm is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, _] }],
                        Body: Expr.Tuple { Items: [Expr.Variable original, Expr.Call { Arguments: [Expr.Call inner] } outer] }
                    }
                    || !DistinctBindings(parameter, left, right) || left.Name != original.Name
                    || !MatchesVariables(inner.Arguments, right) || !BindColumnCall(ref inner) || !BindColumnCall(ref outer))
                {
                    return null;
                }

                return (inner, outer);
            }

            void Finish((Expr.Call Inner, Expr.Call Outer) arm)
            {
                owner.MoveToX0(XRegisterTag, 1);
                var next = EmitBranchCall(arm.Inner, at);
                EmitBranchCall(arm.Outer, next);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
                owner.EmitFrameReturn(1);
            }
        }
    }
}
