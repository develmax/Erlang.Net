using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FieldExclusions(
            Expr.Match Match,
            List<Integer> Left,
            List<Integer> Right,
            Expr.Literal Good,
            Expr.Literal Bad,
            Expr.Call Fallback
        );

        private FieldExclusions? ReadFieldExclusions(Erlang.Pattern.Variable original, Expr body)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Value: Expr.Variable tested, Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable unused, Erlang.Pattern.Variable context, Erlang.Pattern.Variable payload]
                        }
                    } match,
                    Expr.Case
                    {
                        Value: Expr.Variable input, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                                Tail: Erlang.Pattern.Variable tail
                            }], Body: Expr.If
                            {
                                Clauses: [
                                { Guard: { } all, Body: Expr.Call reject },
                                {
                                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                    Body: Expr.Tuple { Items: [Expr.Literal good, Expr.Variable result] }
                                }
                        ]
                            }
                        },
                        {
                            Guard: null, Patterns: [var any], Body: Expr.Call
                            {
                                Arguments: [Expr.Variable line,
                            Expr.Tuple { Items: [Expr.Literal bad, Expr.Variable invalid] }]
                            } fallback
                        }
                    ]
                    }
                ]
                }
                || tested.Name != original.Name || input.Name != payload.Name || result.Name != payload.Name
                || line.Name != context.Name || invalid.Name != payload.Name || !IsEffectWildcard(any)
                || !DistinctBindings(
                    original,
                    context,
                    payload,
                    first,
                    second
                )
                || !IndependentVariables(
                    [unused, tail],
                    original,
                    context,
                    payload,
                    first,
                    second
                )
                || !HasOrdinaryClosedTryTarget(fallback) || !HasOrdinaryClosedTryTarget(reject)
                || fallback.Function != reject.Function || reject.Arguments is not [Expr.Variable locationInput,
                    Expr.Tuple { Items: [Expr.Literal other, Expr.Variable value] }]
                || locationInput.Name != context.Name || value.Name != payload.Name || !other.Value.Equals(bad.Value))
            {
                return null;
            }

            List<Integer> left = [];
            List<Integer> right = [];
            foreach (var guard in PredicateConjuncts(all))
            {
                if (guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable field,
                        Right: Expr.Literal { Value: Integer literal }
                    }
                    || field.Name != first.Name && field.Name != second.Name)
                {
                    return null;
                }

                var column = field.Name == first.Name ? left : right;
                if (column.Contains(literal))
                {
                    return null;
                }

                column.Add(literal);
            }

            if (left.Count < 2 || right.Count < 2)
            {
                return null;
            }

            return new(
                match,
                left,
                right,
                good,
                bad,
                fallback
            );
        }

        // The if and case must agree on the rejection term. When all failed
        // projections run the same call the two guard columns can target
        // the same success block, with the original term still in X0.
        private bool TryEmitTwoFieldExclusions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: var body }
                ] || ReadFieldExclusions(original, body) is not { } result)
            {
                return false;
            }

            var (match, left, right, good, bad, fallback) = result;
            int wrong = Label();
            int failed = Label();
            int success = Label();
            int next = Label();
            owner.EmitTupleCheck(0, 3, wrong);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitNonemptyList(0, failed);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitNonemptyList(3, failed);
            owner.Op(GetHead, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 3);
            EmitIntegerColumn(2, next, left.Select(key => (key, success)));
            Mark(next);
            EmitIntegerColumn(3, failed, right.Select(key => (key, success)));
            Mark(success);
            Pack(good.Value, 1);
            owner.instructions.WriteByte(Return);
            Mark(failed);
            Pack(bad.Value, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(fallback, location);
            EmitColumnMatchFailure(
                wrong,
                match,
                XRegisterTag,
                0
            );

            return true;

            void Pack(Term tag, int live)
            {
                EmitOwnedRecordHeap(3, live);
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
