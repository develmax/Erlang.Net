using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Prepare a value outside the catch and keep its live range
        // separate from the recursive counter and the catch tag.
        private bool TryEmitCountedCaughtCall(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable counter],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Call
                                {
                                    Arguments: [Expr.List { Items: [.., Expr.Variable source], Tail: null } parts]
                                } build]
                            } convert
                        },
                            Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable request, Expr.Call seed] } effect },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }],
                                Body: Expr.Variable returned
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                                Erlang.Pattern.Literal { Value: Atom outer },
                                                Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom inner }, var ignored]
                                    }]
                                }],
                                Body: Expr.Call
                                {
                                    Arguments: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Variable current,
                                        Right: Expr.Literal { Value: Integer }
                                    } increment]
                                } recur
                            }]
                        } choice]
                    }
                }]
                || !DistinctBindings(counter, value) || source.Name != counter.Name || current.Name != counter.Name
                || request.Name != value.Name || returned.Name != value.Name || !IsWildcard(ignored)
                || !IsImmediateBif(seed) || !BindColumnCall(ref build) || !BindColumnCall(ref convert)
                || ResolveProtectedPair(effect, AutoImportNames.Register) is not { } invoke
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || ReadConstantArguments(parts.Items.SkipLast(1)) is not { } prefix
                || ReadIncrementSeeds(function, 0, recur) is not long minimum)
            {
                return false;
            }

            int handled = Label();
            int scalar = Label();
            int failed = Label();
            EmitFrameAllocation(1, 3, ConsHeapWords * parts.Items.Count);
            EmitFrameInitialization(2, 3, 0);
            SaveOutgoingX(0, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int index = prefix.Length - 1; index >= 0; index--)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix[index]), 0, 0);
            }

            var at = EmitBranchCall(build, location);
            at = EmitBranchCall(convert, at);
            EmitNullaryValue(seed, 1);
            SaveOutgoingX(0, 0);
            owner.Op(CatchEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, handled);
            at = EmitBranchCall(invoke, at);
            Mark(handled);
            owner.Op(CatchEnd, YRegisterTag, 2);

            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                2,
                outer,
                failed,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitDetailRecordTest(
                1,
                2,
                inner,
                failed
            );
            EmitSeededIncrement(
                increment,
                0,
                YRegisterTag,
                1,
                0,
                minimum
            );
            EmitProtectedProjectionTail(recur, 3, at);

            Mark(scalar);
            owner.EmitAtomTest(0, success.Name, failed);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(3);
            EmitBinaryCaseFailure(choice, failed, 0);

            return true;
        }
    }
}
