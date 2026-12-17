using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Retain the guard's failure label for the untrusted tail. For the
        // reverse accumulator length/1 is total after a nil seed and cons
        // updates on every back edge. A local fun reference invalidates that.
        private bool TryEmitMeasuredSeparator(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.List { Items: [], Tail: null }, Erlang.Pattern.Variable], Body: Expr.Literal { Value: Atom empty } },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal delimiter], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable previous],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Call after, Right: Expr.Literal { Value: Integer low } },
                        Right: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Call before, Right: Expr.Literal { Value: Integer bound } }
                    },
                    Body: Expr.Literal { Value: Atom success }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable acc],
                    Body: Expr.Call { Arguments: [Expr.Variable next, Expr.List { Items: [Expr.Variable saved], Tail: Expr.Variable prior }] } advance
                }
            ] || !DistinctBindings(rest, previous) || !DistinctBindings(head, tail, acc)
                || !IsUnaryBif(after, AutoImportNames.Length, rest) || !IsUnaryBif(before, AutoImportNames.Length, previous)
                || !low.Value.IsZero || !bound.Value.IsZero || advance.Function != function.Name || !HasOrdinaryClosedTryTarget(advance)
                || tail.Name != next.Name || head.Name != saved.Name || acc.Name != prior.Name
                || !HasOnlyLocalCalls(function, 2, (_, call) => ReferenceEquals(advance, call)
                    || TryFoldSourceConstant(call.Arguments[1], out var seed) && seed is Nil))
            {
                return false;
            }

            int more = Label();
            int finish = Label();
            EmitProjectList(
                0,
                2,
                0,
                finish
            );
            EmitColumnComparison(2, delimiter.Value, more);
            EmitReductionLength(
                more,
                3,
                0,
                3
            );
            Nonempty();
            owner.EmitCallLine(before, location);
            EmitMeasuredList(
                0,
                3,
                1,
                3
            );
            Nonempty();
            owner.EmitConstant(success, 0);
            owner.instructions.WriteByte(Return);
            Mark(more);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitFormatCons(
                XRegisterTag,
                2,
                XRegisterTag,
                1,
                1
            );
            EmitPreparedTail(advance, location);
            Mark(finish);
            EmitProjectionTest(IsNil, 0, failure);
            owner.EmitConstant(empty, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void Nonempty()
            {
                owner.Op(IsGreaterOrEqual, LabelTag, more);
                owner.EmitTypedRegister(
                    3,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum
                );
                owner.LiteralOperand(Term.I(1));
            }
        }
    }
}
