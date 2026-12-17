using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private long? ReadIncrementSeeds(FunctionDefinition function, int column, params Expr.Call[] edges)
        {
            long? minimum = null;
            bool closed = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, invocation) =>
            {
                if (edges.Any(edge => ReferenceEquals(invocation, edge)))
                {
                    return invocation.Arguments[column] is Expr.Binary
                    {
                        Operator: ErlangOperators.Plus,
                        Right: Expr.Literal { Value: Integer step }
                    } && step.Value.Sign >= 0;
                }

                if (invocation.Arguments[column] is not Expr.Literal { Value: Integer seed }
                    || seed.Value.Sign < 0 || seed.Value > long.MaxValue)
                {
                    return false;
                }

                minimum = Math.Min(minimum ?? long.MaxValue, (long)seed.Value);

                return true;
            }
            );

            return closed ? minimum : null;
        }

        private void EmitSeededIncrement(
            Expr.Binary operation,
            int live,
            int inputTag,
            int input,
            int output,
            long minimum
        )
        {
            var previous = owner.lastEmittedLine;
            owner.EmitArithmeticLine(operation.SourceLine, ref previous);
            EmitCheckedArithmetic(operation.Operator, live);
            owner.EmitTypedRegister(
                input,
                IntegerTypeBits,
                minimum,
                registerTag: inputTag
            );
            owner.LiteralOperand(((Expr.Literal)operation.Right).Value);
            owner.Operand(XRegisterTag, output);
        }

        private static bool IsFoldedConsPair(Expr expression, Erlang.Pattern.Variable? acc, Erlang.Pattern.Variable item) =>
            expression is Expr.List { Tail: null } list
                && (acc is null ? MatchesVariables(list.Items, item) : MatchesVariables(list.Items, acc, item));

        private bool TryEmitPackedListReduction(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity is not (1 or 3)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: >= 2, Tail: Erlang.Pattern.Variable suffix } vector, ..] initial,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Binary expression },
                            Expr.Call { Arguments: [Expr.Variable tail, var output, var count] } recur]
                    }
                },
                    ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable remaining, ..] rest, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable spare, Erlang.Pattern.Variable value] },
                            Value: Expr.Call { Arguments: [Expr.Variable source, var baseArg, var init] } finish
                        },
                        Expr.Tuple { Items: [var total, Expr.Variable unused, var payload] }]
                    }
                }]
                || initial.Count + vector.Items.Count >= FirstReservedXRegister
                || !IndependentVariables(vector.Items.Concat(initial.Skip(1)), suffix, result)
                || !IndependentVariables(rest, spare, value) || !DistinctBindings(suffix, result) || !DistinctBindings(remaining, spare, value)
                || tail.Name != suffix.Name || unused.Name != spare.Name || source.Name != remaining.Name
                || !HasOrdinaryClosedTryTarget(recur) || !HasOrdinaryClosedTryTarget(finish) || !HasFixedTupleCallResult(finish, 2)
                || !TryFoldSourceConstant(baseArg, out var basis) || !TryFoldSourceConstant(init, out var seed))
            {
                return false;
            }

            bool step = function.Arity == 3;
            var operations = new List<Expr> { expression, tail };
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal) { [suffix.Name] = function.Arity + 1 };
            Expr.Binary? advance = null;
            Expr.Binary? increase = null;
            Term? start = null;
            Term? small = null;
            Term? nil = null;
            long minimum = 0;
            if (step)
            {
                if (function.Clauses is not [_,
                    {
                        Guard: null, Patterns: [var empty, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable length],
                        Body: Expr.Tuple { Items: [Expr.Variable returned, var zero, Expr.Variable retained] }
                    }, _]
                    || !IsEmptyListPattern(empty) || !DistinctBindings(acc, length) || length.Name != returned.Name
                    || acc.Name != retained.Name || !TryFoldSourceConstant(zero, out nil)
                    || initial is not [_, Erlang.Pattern.Variable aggregate, Erlang.Pattern.Variable position]
                    || rest is not [_, Erlang.Pattern.Variable carry, Erlang.Pattern.Variable index]
                    || !DistinctBindings(aggregate, position) || !DistinctBindings(carry, index)
                    || !IsFoldedConsPair(output, aggregate, result) || !IsFoldedConsPair(payload, carry, value)
                    || recur.Function != function.Name || ReadKeyedPairArithmetic(count, position) is not { Operator: ErlangOperators.Plus } add
                    || ReadKeyedPairArithmetic(total, index) is not { Operator: ErlangOperators.Plus } sum
                    || ReadIncrementSeeds(function, 2, recur) is not long lower)
                {
                    return false;
                }

                minimum = lower;
                advance = add;
                increase = sum;
                inputs.Add(aggregate.Name, 1);
                inputs.Add(position.Name, 2);
                operations.Add(new Expr.Variable(aggregate.Name));
                operations.Add(new Expr.Variable(position.Name));
            }
            else if (function.Clauses.Count != 2 || !TryFoldSourceConstant(count, out start) || !TryFoldSourceConstant(total, out small)
                || !IsFoldedConsPair(output, null, result) || !IsFoldedConsPair(payload, null, value))
            {
                return false;
            }

            int cursor = function.Arity + 1;
            int[] heads = new int[vector.Items.Count];
            for (int i = 0; i < heads.Length; i++)
            {
                heads[i] = i == heads.Length - 1 ? 0 : i == 0 ? function.Arity : cursor + i;
                if (vector.Items[i] is not Erlang.Pattern.Variable variable || IsWildcard(variable)
                    || !inputs.TryAdd(variable.Name, heads[i]))
                {
                    return false;
                }
            }

            if (PlanRegisterArithmetic(
                operations,
                inputs,
                function.Arity + heads.Length,
                true,
                reuseLowestAvailable: true
            )
                    is not { Steps.Count: > 0 } plan
                || plan.Outputs[0].Register != 0)
            {
                return false;
            }

            int exhausted = Label();
            int partialInput = step ? Label() : exhausted;
            for (int i = 0; i < heads.Length; i++)
            {
                int current = i == 0 ? 0 : cursor;
                owner.EmitNonemptyList(current, i == 0 ? exhausted : partialInput);
                owner.EmitListParts(
                    current,
                    XRegisterTag,
                    heads[i],
                    XRegisterTag,
                    cursor
                );
            }

            var at = EmitRegisterArithmetic(plan, location);
            if (step)
            {
                EmitSeededIncrement(
                    advance!,
                    cursor + 1,
                    XRegisterTag,
                    2,
                    2,
                    minimum
                );
            }

            EmitOwnedRecordHeap(step ? 4 : 2, cursor + 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                step ? 0 : 1
            );
            if (step)
            {
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    1
                );
            }

            owner.MoveToX0(XRegisterTag, cursor);
            if (!step)
            {
                owner.EmitConstant(start!, 2);
            }

            EmitPreparedTail(recur, at);
            Mark(exhausted);
            if (step)
            {
                owner.EmitNilTest(XRegisterTag, 0, partialInput);
                EmitOwnedRecordHeap(4, 3);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(nil!);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
                Mark(partialInput);
            }

            EmitFrameAllocation(function.Arity, function.Arity - 1);
            if (step)
            {
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
            }

            owner.EmitConstant(seed, 2);
            owner.EmitConstant(basis, 1);
            EmitBranchCall(finish, owner.lastEmittedLine);
            if (step)
            {
                EmitSeededIncrement(
                    increase!,
                    1,
                    YRegisterTag,
                    0,
                    1,
                    minimum
                );
            }

            EmitOwnedRecordHeap(step ? 8 : 6, step ? 2 : 1);
            owner.EmitTuplePart(0, 0, step ? 2 : 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            if (step)
            {
                EmitFormatCons(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    0
                );
            }

            owner.EmitTupleHeader(XRegisterTag, 3);
            if (step)
            {
                owner.Operand(XRegisterTag, 1);
            }
            else
            {
                owner.LiteralOperand(small!);
            }

            owner.Operand(XRegisterTag, step ? 2 : 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(function.Arity - 1);

            return true;
        }
    }
}
