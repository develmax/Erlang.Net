using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMembershipProducer(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable item],
                        Body: Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                                Arguments: [Expr.Variable target, Expr.Call { Arguments: [] } source]
                            } member, Clauses.Count: 2
                        } choice
                    }]
                || !DistinctBindings(item) || item.Name != target.Name || !BindActionCall(ref source)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                    && !ReadBooleanBranches(choice with
                    {
                        Clauses = choice.Clauses.Reverse().ToArray()
                    }, out yes, out no))
            {
                return false;
            }

            // lists:member/2 produces exactly two normal values, independent
            // of the producer. Exceptions still arise at the original call.
            bool positive = yes is not Expr.Call;
            if (!TryFoldSourceConstant(positive ? yes : no, out var result)
                || (positive ? no : yes) is not Expr.Call
                { Arguments: [Expr.Variable retained, Expr.Call { Arguments: [] } build] } next
                || retained.Name != item.Name || !BindActionCall(ref build) || !BindActionCall(ref next))
            {
                return false;
            }

            int resume = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(source, location);
            owner.EmitOrderedTailMoves([(1, 0)], [], [(0, 0)]);
            at = EmitBranchCall(member, at);
            owner.EmitAtomTest(0, positive ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False, resume);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(1);

            Mark(resume);
            at = EmitBranchCall(build, at);
            owner.EmitOrderedTailMoves([(1, 0)], [], [(0, 0)]);
            EmitBranchTail(next, 1, at);

            return true;
        }

        private bool TryEmitConstantKeyProjection(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable expected, Erlang.Pattern.Variable value] },
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                                Arguments: [Expr.Literal { Value: Atom key }, Expr.Literal { Value: Integer position }, Expr.Call get]
                            } lookup
                        } match, Expr.Variable result]
                    }
                }]
                || !DistinctBindings(input, value) || input.Name != expected.Name || value.Name != result.Name
                || position.Value != 1 || !key.Equals(ReadClosedArgumentAtom(function, 0))
                || !BindActionCall(ref get) || get.Arguments.Count >= FirstReservedXRegister
                || ReadConstantArguments(get.Arguments) is not { } arguments)
            {
                return false;
            }

            // keyfind uses numeric equality. A singleton atom at the searched
            // position implies exact equality, unlike e.g. integer 1 and 1.0.
            int mismatch = Label();
            EmitFrameAllocation(0, 0);
            for (int index = arguments.Length - 1; index >= 0; index--)
            {
                owner.EmitConstant(arguments[index], index);
            }

            var at = EmitBranchCall(get, location);
            owner.EmitConstant(position, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(key, 0);
            at = EmitBranchCall(lookup, at);
            owner.Op(IsTuple, LabelTag, mismatch);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn();

            Mark(mismatch);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
