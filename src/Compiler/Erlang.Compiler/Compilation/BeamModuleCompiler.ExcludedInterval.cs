using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Follow both direct and projected calls. A numeric annotation is
        // valid only when every normal exit checks the very same two bounds.
        private bool ReturnsCheckedInterval(Expr.Call entry)
        {
            HashSet<(string, int)> active = [];

            return Check(entry);

            bool Check(Expr.Call call)
            {
                var signature = (call.Function, call.Arguments.Count);
                if (call.Module is not null || call.DynamicRemote || owner.IsDeclaredNative(signature)
                    || !localFunctions.TryGetValue(signature, out var function)
                    || function.Clauses is not [{ Patterns: [_, Erlang.Pattern.Variable low, Erlang.Pattern.Variable high, ..], Body: var body }]
                    || !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()
                    || !active.Add(signature))
                {
                    return false;
                }

                bool proved = CheckExits(body);
                active.Remove(signature);

                return proved;

                bool CheckExits(Expr expression)
                {
                    if (NeverReturns(expression, []))
                    {
                        return true;
                    }

                    if (expression is Expr.Case choice)
                    {
                        return choice.Clauses.All(CheckRow);
                    }

                    return expression is Expr.Call { Arguments: [_, Expr.Variable min, Expr.Variable max, ..] } next
                        && low.Name == min.Name && high.Name == max.Name && Check(next);
                }

                bool CheckRow(Clause row)
                {
                    if (row.Body is not Expr.If)
                    {
                        return CheckExits(row.Body);
                    }

                    if (row.Guard is not Expr.Call { Arguments: [Expr.Variable source] }
                        || !IsDirectStateBif(row.Guard, AutoImportNames.IsInteger, source.Name))
                    {
                        return false;
                    }

                    var value = new Erlang.Pattern.Variable(source.Name);
                    Erlang.Pattern.Variable? context = null;
                    if (row.Patterns is [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable pos, _] }])
                    {
                        context = pos;
                    }
                    else if (function.Clauses[0].Patterns is [_, _, _, Erlang.Pattern.Variable locationArgument])
                    {
                        context = locationArgument;
                    }

                    return ReadForwardedLimits(
                        row.Body,
                        value,
                        low,
                        high,
                        context
                    ) is { } limits
                        && NeverReturns(limits.Small.Target, []) && NeverReturns(limits.Large.Target, []);
                }
            }
        }

        private bool TryEmitExcludedInterval(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Value: Expr.Variable tested, Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable context, Erlang.Pattern.Variable input]
                            }
                        } matched,
                        Expr.Case { Value: Expr.Variable selected, Clauses: { Count: >= 3 } rows }
                    ]
                    }
                }
            ] || rows[^1] is not
            {
                Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [Expr.Variable argument, Expr.Literal { Value: Integer min }, Expr.Literal { Value: Integer max }]
                        } call
                    },
                    Expr.If
                    {
                        Clauses: [
                        { Guard: { } guard, Body: Expr.Variable output },
                        {
                            Guard: var otherwise, Body: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable line, Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable invalid] }
                        ]
                            } reject
                        }
                    ]
                    }
                ]
                }
            } || !IndependentVariables(
                [first],
                original,
                context,
                input,
                other,
                result
            )
                || !DistinctBindings(
                    original,
                    context,
                    input,
                    other,
                    result
                )
                || tested.Name != original.Name || selected.Name != input.Name || argument.Name != other.Name
                || output.Name != result.Name || invalid.Name != result.Name || line.Name != context.Name
                || !IsDefaultGuard(otherwise) || !HasOrdinaryClosedTryTarget(reject)
                || !HasOrdinaryClosedTryTarget(call) || min.Value < long.MinValue || max.Value > long.MaxValue
                || min.Value > max.Value || !ReturnsCheckedInterval(call))
            {
                return false;
            }

            var cases = new Dictionary<Integer, Term>();
            var forbidden = new HashSet<Integer>();
            foreach (var row in rows.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [var pattern], Body: Expr.Literal constant }
                    || ReadClosedListPattern(pattern) is not Cons { Head: Integer key, Tail: Nil }
                    || !cases.TryAdd(key, constant.Value))
                {
                    return false;
                }
            }

            foreach (var predicate in PredicateConjuncts(guard))
            {
                if (predicate is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual,
                        Left: Expr.Variable subject, Right: Expr.Literal { Value: Integer value }
                    }
                    || subject.Name != result.Name || !forbidden.Add(value))
                {
                    return false;
                }
            }

            if (forbidden.Count < 2)
            {
                return false;
            }

            int wrong = Label();
            int parse = Label();
            int bad = Label();
            int done = Label();
            var arms = cases.OrderByDescending(pair => pair.Key.Value)
                .Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
            owner.EmitTupleCheck(0, 3, wrong);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitNonemptyList(0, parse);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitIntegerColumn(2, parse, arms.Select(arm => (arm.Key, arm.Target)));
            foreach (var arm in arms)
            {
                Mark(arm.Target);
                EmitProjectionTest(IsNil, 3, parse);
                owner.EmitLiteralReturn(arm.Value);
            }

            Mark(parse);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitConstant(max, 2);
            owner.EmitConstant(min, 1);
            var previous = EmitBranchCall(call, location);
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                (long)min.Value,
                (long)max.Value
            );
            owner.EmitMembershipSelectTable(done, forbidden.OrderBy(key => key.Value).Select(key => ((Term)key, bad)).ToArray());
            Mark(bad);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(reason.Value);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(reject, 1, previous);
            Mark(done);
            owner.EmitFrameReturn(1);
            EmitColumnMatchFailure(
                wrong,
                matched,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
