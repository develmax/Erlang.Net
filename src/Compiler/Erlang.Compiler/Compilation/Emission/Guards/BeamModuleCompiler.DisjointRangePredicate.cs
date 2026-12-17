using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A true lower comparison still admits non-numbers in Erlang term order.
        // Only its failure establishes a numeric upper bound at the shared exit.
        private bool TryEmitOrderedIntervals(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null
                || function.Arity != 1 || function.Clauses.Count is not (2 or 4)
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } rejected }
                })
            {
                return false;
            }

            var ranges = new List<(long Lower, long Upper)>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Variable input], Guard: { } guard,
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    }
                    || IsWildcard(input) || PredicateConjuncts(guard).ToArray() is not [var low, var high]
                    || ReadInclusiveListIntegerBound(low, input.Name, true) is not long lower
                    || ReadInclusiveListIntegerBound(high, input.Name, false) is not long upper || lower >= upper)
                {
                    return false;
                }

                ranges.Add((lower, upper));
            }

            if (ranges.Count > 1 && (ranges[0].Upper >= ranges[1].Lower || ranges[2].Upper >= ranges[0].Lower))
            {
                return false;
            }

            int later = ranges.Count > 1 ? Label() : 0;
            int earlier = ranges.Count > 1 ? Label() : 0;
            int fail = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, ranges.Count > 1 ? earlier : fail);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.I(ranges[0].Lower));
            if (ranges.Count > 1)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, later);
                owner.LiteralOperand(Term.I(ranges[0].Upper));
                owner.EmitTypedRegister(0, AnyTypeBits, lower: ranges[0].Lower);
                owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.True));
                Mark(later);
                owner.Op(IsGreaterOrEqual, LabelTag, earlier);
                owner.EmitTypedRegister(0, AnyTypeBits, lower: ranges[0].Upper);
                owner.LiteralOperand(Term.I(ranges[1].Lower));
                ReturnUpperTest(ranges[1], null);
                Mark(earlier);
                owner.Op(IsGreaterOrEqual, LabelTag, fail);
                owner.EmitTypedRegister(0, NumberTypeBits, upper: ranges[1].Lower);
                owner.LiteralOperand(Term.I(ranges[2].Lower));
                ReturnUpperTest(ranges[2], ranges[1].Lower);
            }
            else
            {
                ReturnUpperTest(ranges[0], null);
            }

            Mark(fail);
            owner.EmitLiteralReturn(rejected);

            return true;

            void ReturnUpperTest((long Lower, long Upper) bounds, long? limit)
            {
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
                owner.LiteralOperand(Term.I(bounds.Upper));
                owner.EmitTypedRegister(
                    0,
                    limit is null ? AnyTypeBits : NumberTypeBits,
                    bounds.Lower,
                    limit
                );
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitDisjointRangePredicate(FunctionDefinition function)
        {
            var clauses = function.Clauses;
            if (function.Arity != 1 || clauses.Count < 6
                || clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } rejected }
                })
            {
                return false;
            }

            var keys = new HashSet<Term>();
            foreach (Clause clause in clauses.Take(clauses.Count - 4))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer key }],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    }
                    || !keys.Add(key))
                {
                    return false;
                }
            }

            var ranges = new List<(Integer Lower, Integer Upper)>();
            foreach (Clause clause in clauses.Skip(clauses.Count - 4).Take(3))
            {
                if (clause is not
                    {
                        Guard: { } guard, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    }
                    || input.Name == VariableScopeNames.Wildcard
                    || PredicateConjuncts(guard).ToArray() is not
                    [
                        Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual,
                        Left: Expr.Variable start, Right: Expr.Literal { Value: Integer lower }
                    },
                        Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual,
                        Left: Expr.Variable end, Right: Expr.Literal { Value: Integer upper }
                    }
                    ]
                    || start.Name != input.Name || end.Name != input.Name
                    || lower.Value < long.MinValue || upper.Value > long.MaxValue
                    || lower.Value >= upper.Value || ranges.Count > 0 && ranges[^1].Upper.Value >= lower.Value)
                {
                    return false;
                }

                ranges.Add((lower, upper));
            }

            int rangeEntry = Label();
            int success = Label();
            int finalRange = Label();
            int failure = Label();
            var order = Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right, exact: true));
            owner.EmitMembershipSelect(0, rangeEntry, keys.Order(order).Select(key => (key, success)));

            Mark(rangeEntry);
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(ranges[0].Lower);
            owner.Op(IsLess, LabelTag, success);
            owner.LiteralOperand(ranges[0].Upper);
            owner.EmitTypedRegister(0, AnyTypeBits, lower: (long)ranges[0].Lower.Value);
            EmitTypedLowerBound(ranges[1].Lower, ranges[0].Upper);
            owner.Op(IsGreaterOrEqual, LabelTag, finalRange);
            owner.LiteralOperand(ranges[1].Upper);
            owner.EmitTypedRegister(0, AnyTypeBits, lower: (long)ranges[1].Lower.Value);

            Mark(success);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 0);
            owner.instructions.WriteByte(Return);
            Mark(finalRange);
            EmitTypedLowerBound(ranges[2].Lower, ranges[1].Upper);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
            owner.LiteralOperand(ranges[2].Upper);
            owner.EmitTypedRegister(0, AnyTypeBits, lower: (long)ranges[2].Lower.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(rejected, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitTypedLowerBound(Integer bound, Integer previousUpper)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, failure);
                owner.EmitTypedRegister(0, AnyTypeBits, lower: (long)previousUpper.Value);
                owner.LiteralOperand(bound);
            }
        }
    }
}
