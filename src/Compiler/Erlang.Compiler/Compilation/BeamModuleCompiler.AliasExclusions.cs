using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAliasExclusions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [AliasPattern alias], Guard: { } guard, Body: Expr.Variable result },
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Literal position, Expr.Tuple { Items: [Expr.Literal error, Expr.Variable source] }
                    ]
                    } reject
                }
                ] || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || whole.Name != result.Name || source.Name != input.Name || IsWildcard(input)
                || !HasOrdinaryClosedTryTarget(reject))
            {
                return false;
            }

            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (IsWildcard(tuple.Items[i]))
                {
                    continue;
                }

                if (tuple.Items[i] is not Erlang.Pattern.Variable field || field.Name == whole.Name || !indices.TryAdd(field.Name, i))
                {
                    return false;
                }
            }

            List<(int Field, Term Value)> tests = [];
            foreach (var predicate in PredicateConjuncts(guard))
            {
                if (predicate is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual,
                        Left: Expr.Variable variable, Right: Expr.Literal constant
                    }
                    || !indices.TryGetValue(variable.Name, out int index))
                {
                    return false;
                }

                tests.Add((index, constant.Value));
            }

            if (tests.Count < 2)
            {
                return false;
            }

            int failed = Label();
            int done = Label();
            if (!ProveRecordAlternatives(
                function,
                tag.Name,
                tuple.Items.Count,
                false
            ))
            {
                owner.EmitRecordTest(
                    failed,
                    XRegisterTag,
                    0,
                    tag,
                    tuple.Items.Count
                );
            }

            for (int index = 0; index < tests.Count; index++)
            {
                var test = tests[index];
                owner.EmitTuplePart(0, test.Field, 1);
                if (index + 1 == tests.Count)
                {
                    EmitProjectionTest(ExactEqualTest, 1, done);
                }
                else
                {
                    EmitProjectionTest(ExactNotEqualTest, 1, failed);
                }

                owner.LiteralOperand(test.Value);
            }

            Mark(failed);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(error.Value, 0, 1);
            owner.EmitConstant(position.Value, 0);
            EmitPreparedTail(reject, location);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
