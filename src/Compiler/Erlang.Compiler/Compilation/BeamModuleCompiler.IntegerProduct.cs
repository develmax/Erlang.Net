using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record IntegerArm(Integer First, Integer? Second, Erlang.Pattern.Variable? Value);

        private IntegerArm? ReadIntegerArm(Erlang.Pattern pattern, Expr? guard)
        {
            if (pattern is Erlang.Pattern.Variable scalar && !IsWildcard(scalar) && ReadIntegerFloor(guard, scalar, out var bound))
                return new(bound, null, scalar);

            return ReadIntegerPairFloors(
                pattern,
                guard,
                out var first,
                out var second,
                out var alias
            )
                ? new(first, second, alias) : null;
        }

        private bool TryEmitIntegerProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [_, _, _, _,
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Call reject
                }]
                || !DistinctBindings(a, b) || !HasOrdinaryClosedTryTarget(reject)
                || ReadEntryCall(reject, [a.Name, b.Name]) is not { } fallback)
                return false;

            var right = new Dictionary<bool, IntegerArm>();
            var left = new Dictionary<bool, IntegerArm>();
            var product = new HashSet<(bool, bool)>();
            Expr.Call? action = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Patterns: [var x, var y], Guard: { } guard, Body: Expr.Call accept }
                    || !HasOrdinaryClosedTryTarget(accept) || action is not null && action.Function != accept.Function)
                    return false;

                var tests = new Queue<Expr>();
                var bound = new HashSet<string>(StringComparer.Ordinal);
                Collect(guard);
                if (Read(y) is not { } yArm || Read(x) is not { Value: { } subject } xArm
                    || tests.Count != 0 || !MatchesVariables(accept.Arguments, subject)
                    || !Check(left, xArm) || !Check(right, yArm) || !product.Add((xArm.Second is not null, yArm.Second is not null)))
                    return false;

                action = accept;

                void Collect(Expr value)
                {
                    if (value is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
                    {
                        Collect(conjunction.Left);
                        Collect(conjunction.Right);
                    }
                    else
                        tests.Enqueue(value);
                }

                IntegerArm? Read(Erlang.Pattern shape)
                {
                    Erlang.Pattern raw = shape;
                    if (shape is AliasPattern alias && (!TryReadPatternAlias(alias, out var name, out raw) || !BindOnce(bound, name)))
                        return null;

                    if (raw is Erlang.Pattern.Variable parameter && BindOnce(bound, parameter) && tests.Count >= 2)
                        return ReadIntegerArm(shape, Group());

                    return raw is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }
                        && BindOnce(bound, first, second) && tests.Count >= 4
                            ? ReadIntegerArm(shape, new Expr.Binary(ErlangOperators.AndAlso, Group(), Group())) : null;
                }

                Expr Group() => new Expr.Binary(ErlangOperators.AndAlso, tests.Dequeue(), tests.Dequeue());
            }

            if (action is null || product.Count != 4)
                return false;

            int tryLeft = Label();
            int success = Label();
            int failed = Label();
            CheckRight(2, tryLeft);
            Scalar(
                0,
                left[false].First,
                tryLeft,
                success
            );
            Mark(tryLeft);
            EmitTupleArityGuard(0, 2, failed);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            CheckRight(4, failed);
            EmitProjectionTest(IsInteger, 2, failed);
            EmitIntegerFloor(2, left[true].First, failed);
            EmitProjectionTest(IsInteger, 3, failed);
            EmitIntegerFloor(3, left[true].Second!, failed);
            Mark(success);
            EmitPreparedTail(action, location);
            Mark(failed);
            EmitEntryCallArguments(fallback);
            EmitPreparedTail(reject, location);

            return true;

            static bool Check(Dictionary<bool, IntegerArm> column, IntegerArm arm)
            {
                bool pair = arm.Second is not null;

                return column.TryAdd(pair, arm)
                    || column[pair].First.Equals(arm.First) && Equals(column[pair].Second, arm.Second);
            }

            void Scalar(
                int input,
                Integer lower,
                int failure,
                int passed
            )
            {
                EmitProjectionTest(IsInteger, input, failure);
                EmitIntegerFloor(
                    input,
                    lower,
                    passed,
                    inverted: true
                );
            }

            void CheckRight(int scratch, int failure)
            {
                int tuple = Label();
                int accepted = Label();
                Scalar(
                    1,
                    right[false].First,
                    tuple,
                    accepted
                );
                Mark(tuple);
                EmitIntegerPairChecks(
                    1,
                    scratch,
                    failure,
                    right[true].First,
                    right[true].Second!
                );
                Mark(accepted);
            }
        }
    }
}
