using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Common pair rows share a single split. Keep the first component
        // across the transform, then recycle its slot for the append prefix.
        private bool TryEmitPairStreamAppend(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity is not (1 or 2)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, ..],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input, var start] } read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom stop }, Erlang.Pattern.Literal special]
                            }],
                            Body: Expr.Sequence { Items: [Expr.Call { Arguments: [] } notify, var early] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom same }, Erlang.Pattern.Variable reason]
                            }],
                            Body: Expr.Sequence { Items: [Expr.Call report, var fallback] }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom done }], Body: var terminal },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                        Erlang.Pattern.Variable cursor, Erlang.Pattern.Variable data]
                            }], Body: var combine
                        }]
                    }
                } clause]
                || source.Name != input.Name || !stop.Equals(same)
                || !IndependentVariables(clause.Patterns)
                || !DistinctBindings([.. clause.Patterns.Cast<Erlang.Pattern.Variable>(), reason])
                || !DistinctBindings([.. clause.Patterns.Cast<Erlang.Pattern.Variable>(), cursor, data])
                || !MatchesVariables(report.Arguments, source, reason)
                || !TryFoldSourceConstant(early, out var fastResult) || !TryFoldSourceConstant(fallback, out var errorResult)
                || !TryFoldSourceConstant(terminal, out var endResult)
                || !BindActionCall(ref read) || !BindActionCall(ref notify) || !BindActionCall(ref report))
            {
                return false;
            }

            Term? seed = null;
            if (function.Arity == 1)
            {
                if (!TryFoldSourceConstant(start, out seed))
                {
                    return false;
                }
            }
            else if (clause.Patterns[1] is not Erlang.Pattern.Variable previous
                || start is not Expr.Variable value || previous.Name != value.Name)
            {
                return false;
            }

            Expr.Call? finish = null;
            if (combine is Expr.Call { Arguments: [var inner] } wrapper)
            {
                if (!BindActionCall(ref wrapper))
                {
                    return false;
                }

                finish = wrapper;
                combine = inner;
            }
            if (combine is not Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call transform, Right: Expr.Call next } append
                || !MatchesVariables(transform.Arguments, data) || !MatchesVariables(next.Arguments, source, cursor)
                || !BindActionCall(ref transform) || !BindActionCall(ref next)
                || ReadFiniteAtomArguments(function, 0, requireInferredAtomType: false) is not { Count: 1 } sources)
            {
                return false;
            }

            // X0 is needed by the initial call. For both later calls the
            // closed, non-escaping argument graph supplies the same atom.
            Atom known = sources.Single();
            int other = Label();
            int regular = Label();
            int scalar = Label();
            int unmatched = Label();
            EmitFrameAllocation(function.Arity, 1);
            EmitFrameInitialization(0, 1);
            if (seed is not null)
            {
                owner.EmitConstant(seed, 1);
            }

            var at = EmitBranchCall(read, location);
            EmitProjectionTest(IsTuple, 0, scalar);
            owner.Op(TestArity, LabelTag, unmatched);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 1, 0);

            owner.Op(ExactEqualTest, LabelTag, regular);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(stop);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(special.Value);
            EmitRangeTrim(1, 0);
            EmitBranchCall(notify, at);
            owner.EmitConstant(fastResult, 0);
            owner.EmitFrameReturn();

            Mark(other);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitRangeTrim(1, 0);
            owner.EmitConstant(known, 0);
            EmitBranchCall(report, at);
            owner.EmitConstant(errorResult, 0);
            owner.EmitFrameReturn();

            Mark(regular);
            var here = EmitBranchCall(transform, at);
            ReloadOutgoingY(0, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(known, 0);
            here = EmitBranchCall(next, here);
            owner.EmitOrderedTailMoves([(1, 0)], [], [(0, 0)]);
            if (finish is not null)
            {
                EmitRangeTrim(1, 0);
            }
            owner.EmitArithmeticLine(append.PreprocessorLine > 0 ? append.PreprocessorLine : append.SourceLine, ref here);
            if (finish is null)
            {
                EmitAppendTail(1);
            }
            else
            {
                EmitAppend();
                EmitBranchTail(finish, 0, here);
            }

            Mark(scalar);
            owner.EmitAtomTest(0, done.Name, unmatched);
            owner.EmitConstant(endResult, 0);
            owner.EmitFrameReturn(1);
            Mark(unmatched);
            EmitCaseEnd(at);

            return true;
        }
    }
}
