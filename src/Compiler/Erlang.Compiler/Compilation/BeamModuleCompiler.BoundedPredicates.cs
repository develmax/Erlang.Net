using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDirectPredicate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable arg], Body: var body }]
                || IsWildcard(arg))
            {
                return false;
            }

            if (body is Expr.Call call && IsPredicate(call))
            {
                EmitUnaryPredicate(call.Function);

                return true;
            }

            if (body is not Expr.Binary { Operator: ErlangOperators.OrElse, Left: Expr.Call left, Right: Expr.Call right }
                || !IsPredicate(left) || !IsPredicate(right) || left.Function == right.Function)
            {
                return false;
            }

            int alternative = Label();
            EmitProjectionTest(TypeGuardOpcode(left), 0, alternative);
            owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.True));
            Mark(alternative);
            EmitUnaryPredicate(right.Function);

            return true;

            bool IsPredicate(Expr.Call term) =>
                term is { Arguments: [Expr.Variable input], DynamicRemote: false }
                && input.Name == arg.Name && owner.ResolvesErlangBif(term) && TypeGuardOpcode(term) != 0;
        }

        private bool TryEmitPairProjectionFallback(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable selected] } shape], Body: Expr.Variable item } first,
                { Patterns: [Erlang.Pattern.Variable number], Body: Expr.Literal missing } second,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call call, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }], Body: Expr.Variable field },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Literal fallback }]
                    }
                }]
                || !ReadIntegerPairFloors(
                    shape,
                    first.Guard,
                    out var lower,
                    out var upper,
                    out _
                )
                || !ReadIntegerFloor(second.Guard, number, out var floor) || IsWildcard(number)
                || selected.Name != item.Name || field.Name != b.Name || IsWildcard(b) || !IndependentVariables([a, b])
                || IsWildcard(input) || !MatchesVariables(call.Arguments, input)
                || new[] { a, b, other }.Any(p => p.Name == input.Name) || !HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            int scalar = Label();
            int slow = Label();
            int noPair = Label();
            EmitIntegerPairChecks(
                0,
                1,
                scalar,
                lower,
                upper
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(scalar);
            EmitProjectionTest(IsInteger, 0, slow);
            EmitIntegerFloor(0, floor, slow);
            owner.EmitLiteralReturn(missing.Value);
            Mark(slow);
            EmitFrameAllocation(1, 0);
            EmitBranchCall(call, location);
            EmitTupleArityGuard(0, 2, noPair);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn(0);
            Mark(noPair);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private sealed record TestExit(
            Expr.Call? Invoke = null,
            Atom? Literal = null,
            bool Boolean = false,
            Integer? Scalar = null,
            Integer? First = null,
            Integer? Second = null
        );

        private bool TryEmitSharedPredicateRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                _, _, _, ..,
                {
                    Guard: null, Patterns: [var x, var y],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } rejected }
                }]
                || !IsWildcard(x) || !IsWildcard(y))
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, int>(AtomDispatchOrder);
            var groups = new List<TestExit>();
            for (int i = 0; i < function.Clauses.Count - 1; i++)
            {
                var row = function.Clauses[i];
                if (row.Patterns is not [Erlang.Pattern.Literal { Value: Atom key }, var pattern])
                {
                    return false;
                }

                TestExit action;
                if (row.Guard is null && pattern is Erlang.Pattern.Variable argument && row.Body is Expr.Call invoke
                    && !IsWildcard(argument) && MatchesVariables(invoke.Arguments, argument) && HasOrdinaryClosedTryTarget(invoke))
                {
                    action = new(Invoke: invoke);
                }
                else if (row.Body is not Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } })
                {
                    return false;
                }
                else if (row.Guard is null && pattern is Erlang.Pattern.Literal { Value: Atom expected })
                {
                    action = new(Literal: expected);
                }
                else if (pattern is Erlang.Pattern.Variable flag && !IsWildcard(flag)
                    && row.Guard is Expr.GuardAlternatives
                    {
                        Items: [Expr.Variable positive,
                        Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable negative }]
                    }
                    && flag.Name == positive.Name && flag.Name == negative.Name)
                {
                    action = new(Boolean: true);
                }
                else if (pattern is Erlang.Pattern.Variable scalar && !IsWildcard(scalar)
                    && ReadIntegerFloor(row.Guard, scalar, out var scalarFloor)
                    && function.Clauses[++i] is
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom repeated }, var tuple],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    } pair && repeated.Equals(key)
                    && ReadIntegerPairFloors(
                        tuple,
                        pair.Guard,
                        out var lower,
                        out var upper,
                        out _
                    ))
                {
                    action = new(Scalar: scalarFloor, First: lower, Second: upper);
                }
                else
                {
                    return false;
                }

                int target = groups.FindIndex(t => t == action);
                if (target < 0)
                {
                    target = groups.Count;
                    groups.Add(action);
                }

                if (!rows.TryAdd(key, target))
                {
                    return false;
                }
            }

            if (!groups.Any(t => t.Scalar is not null) || rows.Count < 3)
            {
                return false;
            }

            var order = rows.Values.Distinct().Reverse().ToArray();
            var labels = order.ToDictionary(slot => slot, slot => (Entry: Label(), Pair: groups[slot].Scalar is null ? 0 : Label()));
            int miss = Label();
            EmitAtomMatrixSelection(
                0,
                miss,
                rows.Select(p => (p.Key, labels[p.Value].Entry)),
                HasForwardedScanFact(function, 0, positive: false) ? AtomTypeBits : 0
            );
            foreach (int slot in order)
            {
                var plan = groups[slot];
                Mark(labels[slot].Entry);
                if (plan.Invoke is { } call)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    EmitPreparedTail(call, location);
                }
                else if (plan.Boolean)
                {
                    EmitUnaryPredicate(AutoImportNames.IsBoolean, 1);
                }
                else if (plan.Literal is { } literal)
                {
                    owner.Op(BifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(literal);
                    owner.Operand(XRegisterTag, 0);
                    owner.instructions.WriteByte(Return);
                }
                else
                {
                    EmitProjectionTest(IsInteger, 1, labels[slot].Pair);
                    EmitIntegerFloor(1, plan.Scalar!, labels[slot].Pair);
                    owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.True));
                    Mark(labels[slot].Pair);
                    EmitTupleArityGuard(1, 2, miss);
                    owner.EmitTuplePart(1, 0, 0);
                    EmitProjectionTest(IsInteger, 0, miss);
                    EmitIntegerFloor(0, plan.First!, miss);
                    owner.EmitTuplePart(1, 1, 0);
                    EmitProjectionTest(IsInteger, 0, miss);
                    owner.Op(BifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                    owner.LiteralOperand(plan.Second!);
                    owner.Operand(XRegisterTag, 0);
                    owner.instructions.WriteByte(Return);
                }
            }
            Mark(miss);
            owner.EmitLiteralReturn(rejected);

            return true;
        }
    }
}
