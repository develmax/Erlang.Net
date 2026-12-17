using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitForwardedPredicates(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            if (function.Arity == 1)
            {
                return TryEmitBoundedTuplePredicate(function);
            }

            if (function.Arity < 2 || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse or ErlangOperators.AndAlso,
                        Left: Expr.Call test,
                        Right: Expr.Call next
                    } connect
                } clause]
                || !IndependentVariables(clause.Patterns)
                || !IsExhaustiveLocalBooleanSelector(test) || !HasOrdinaryClosedTryTarget(test)
                || !HasOrdinaryClosedTryTarget(next))
            {
                return false;
            }

            var args = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(args) || !MatchesVariables(test.Arguments, args) || !MatchesVariables(next.Arguments, args))
            {
                return false;
            }

            // The first target has only true and false exits. The second
            // remains a tail call and may return any term or raise.
            int count = args.Length;
            int evaluate = Label();
            EmitFrameAllocation(count, count);
            for (int i = count - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, count - i - 1);
            }

            var at = EmitBranchCall(test, location);
            owner.EmitAtomTest(0, connect.Operator == ErlangOperators.OrElse ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False, evaluate);
            owner.EmitFrameReturn(count);
            Mark(evaluate);
            for (int i = count - 1; i >= 0; i--)
            {
                ReloadOutgoingY(count - i - 1, i);
            }

            EmitProtectedProjectionTail(next, count, at);

            return true;
        }

        private bool TryEmitBoundedTuplePredicate(FunctionDefinition function)
        {
            if (function.Clauses is not [var first, var second,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable or Erlang.Pattern.Any],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                }])
            {
                return false;
            }

            if (IsEmptyListPattern(first.Patterns[0]))
            {
                (first, second) = (second, first);
            }

            if (second is not
                {
                    Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                } || !IsEmptyListPattern(nil)
                || first is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable rest }],
                    Guard: { } guard, Body: Expr.Call recur
                }
                || !IndependentVariables(tuple.Items, rest) || tuple.Items.Count < 2
                || IsWildcard(rest) || !HasOrdinaryClosedTryTarget(recur)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, rest))
            {
                return false;
            }

            var tests = new List<(int Field, byte Test)>();
            var terms = PredicateConjuncts(guard).ToArray();
            var columns = first with
            {
                Patterns = tuple.Items
            };
            foreach (var term in terms.SkipLast(1))
            {
                if (ReadEntryTypeGuard(columns, term) is not { } test)
                {
                    return false;
                }

                tests.Add((test.Register, test.Opcode));
            }

            if (tests.Count == 0 || tests[^1].Test != IsInteger
                || tuple.Items[tests[^1].Field] is not Erlang.Pattern.Variable value
                || ReadInclusiveListIntegerBound(terms[^1], value.Name, lower: true) is not long lower)
            {
                return false;
            }

            // A rejected cons can never reach the nil alternative. Keep
            // the tail in X0 and release the tuple at its final projection.
            int rejected = Label();
            int end = Label();
            EmitProjectList(
                0,
                1,
                0,
                end
            );
            owner.EmitTupleCheck(1, tuple.Items.Count, rejected);
            for (int i = 0; i < tests.Count; i++)
            {
                int register = i + 1 == tests.Count ? 1 : 2;
                owner.EmitTuplePart(1, tests[i].Field, register);
                EmitProjectionTest(tests[i].Test, register, rejected);
            }

            owner.Op(IsGreaterOrEqual, LabelTag, rejected);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(new Integer(lower));
            EmitPreparedTail(recur, location);
            Mark(rejected);
            owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.False));
            Mark(end);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
