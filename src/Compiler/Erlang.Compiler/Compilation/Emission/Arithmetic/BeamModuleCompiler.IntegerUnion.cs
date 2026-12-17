using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Fold proven integer intervals into a shared exit. After the type
        // test a failed lower bound is exactly the inclusive predecessor.
        private bool ReadIntegerFloor(Expr? test, Erlang.Pattern.Variable subject, out Integer floor)
        {
            floor = null!;
            if (test is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: var check, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable source,
                        Right: Expr.Literal { Value: Integer number }
                    }
                }
                || source.Name != subject.Name || !IsUnaryEntryTest(check, AutoImportNames.IsInteger, subject))
            {
                return false;
            }

            floor = number;

            return true;
        }

        private bool ReadIntegerPairFloors(
            Erlang.Pattern pattern,
            Expr? test,
            out Integer first,
            out Integer second,
            out Erlang.Pattern.Variable? alias
        )
        {
            first = null!;
            second = null!;
            alias = null;
            switch (pattern)
            {
                case AliasPattern { Left: Erlang.Pattern.Variable input, Right: Erlang.Pattern.Tuple shape }:
                    pattern = shape;
                    alias = input;
                    break;
                case AliasPattern { Left: Erlang.Pattern.Tuple row, Right: Erlang.Pattern.Variable name }:
                    pattern = row;
                    alias = name;
                    break;
            }

            return pattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }
                && DistinctBindings(a, b) && (alias is null || DistinctBindings(alias, a, b))
                && test is Expr.Binary { Operator: ErlangOperators.AndAlso } pair
                && ReadIntegerFloor(pair.Left, a, out first) && ReadIntegerFloor(pair.Right, b, out second);
        }

        private void EmitIntegerFloor(
            int register,
            Integer bound,
            int failure,
            bool inverted = false
        )
        {
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            if (inverted)
            {
                owner.LiteralOperand(new Integer(bound.Value - 1));
                owner.EmitTypedRegister(register, IntegerTypeBits);
            }
            else
            {
                owner.EmitTypedRegister(register, IntegerTypeBits);
                owner.LiteralOperand(bound);
            }
        }

        private void EmitIntegerPairChecks(
            int input,
            int scratch,
            int failure,
            Integer lower,
            Integer other
        )
        {
            EmitTupleArityGuard(input, 2, failure);
            owner.EmitTuplePart(input, 0, scratch);
            EmitProjectionTest(IsInteger, scratch, failure);
            EmitIntegerFloor(scratch, lower, failure);
            owner.EmitTuplePart(input, 1, scratch);
            EmitProjectionTest(IsInteger, scratch, failure);
            EmitIntegerFloor(scratch, other, failure);
        }

        private bool TryEmitIntegerUnion(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [Erlang.Pattern.Variable number] } scalar, { Patterns: [var shape] } pair,
                { Guard: null, Patterns: [Erlang.Pattern.Variable other] } fallback]
                || IsWildcard(number) || IsWildcard(other)
                || !ReadIntegerFloor(scalar.Guard, number, out var bound)
                || !ReadIntegerPairFloors(
                    shape,
                    pair.Guard,
                    out var lower,
                    out var upper,
                    out var alias
                ))
            {
                return false;
            }

            Action success;
            if (scalar.Body is Expr.Variable keep && keep.Name == number.Name
                && pair.Body is Expr.Variable keepPair && alias?.Name == keepPair.Name)
            {
                success = () => owner.instructions.WriteByte(Return);
            }
            else if (TryFoldSourceConstant(scalar.Body, out var literal) && TryFoldSourceConstant(pair.Body, out var also)
                && TermOrder.Compare(literal, also, exact: true) == 0)
            {
                success = () => owner.EmitLiteralReturn(literal);
            }
            else if (alias is not null && scalar.Body is Expr.Call first && pair.Body is Expr.Call second
                && first.Function == second.Function && HasOrdinaryClosedTryTarget(first)
                && HasOrdinaryClosedTryTarget(second) && MatchesVariables(first.Arguments, number)
                && MatchesVariables(second.Arguments, alias))
            {
                success = () => EmitPreparedTail(first, location);
            }
            else
            {
                return false;
            }

            Action reject;
            if (fallback.Body is Expr.Call target
                && ReadEntryCall(target, [other.Name]) is { Module: null } entry && HasOrdinaryClosedTryTarget(target))
            {
                reject = () =>
                {
                    EmitEntryCallArguments(entry);
                    EmitPreparedTail(target, location);
                };
            }
            else if (fallback.Body is Expr.Call
            {
                Function: AutoImportNames.Error, Arguments: [
                    Expr.Literal reason, Expr.List { Items: [Expr.Variable rejected], Tail: null }]
            } error
                && rejected.Name == other.Name && owner.ResolvesErlangBif(error))
            {
                reject = () =>
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    owner.Op(PutList, XRegisterTag, 0);
                    owner.LiteralOperand(Nil.Value);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitConstant(reason.Value, 0);
                    EmitPreparedTail(error with { Module = ErlangModuleNames.Module }, location);
                };
            }
            else if (ReadUnionContinuation(fallback.Body, other) is { } tail)
            {
                reject = tail;
            }
            else
            {
                return false;
            }

            int tuple = Label();
            int accepted = Label();
            int failed = Label();
            EmitProjectionTest(IsInteger, 0, tuple);
            EmitIntegerFloor(
                0,
                bound,
                accepted,
                inverted: true
            );
            Mark(tuple);
            EmitIntegerPairChecks(
                0,
                1,
                failed,
                lower,
                upper
            );
            Mark(accepted);
            success();
            Mark(failed);
            reject();

            return true;
        }
    }
}
