using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPredicateSelection(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses.Count < 3
                || function.Clauses[^1] is not { Guard: null, Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } fallback } last
                || !HasUnconditionalParameters(last))
            {
                return false;
            }

            // A failed test can skip the remaining keys only when the first column is disjoint.
            var rows = new SortedDictionary<Atom, Action<int>>(Comparer<Atom>.Create(CompareAtoms));
            var calls = new Dictionary<(string? Module, string Function), Action<int>>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns is not [Erlang.Pattern.Literal { Value: Atom key }, var value] || rows.ContainsKey(key))
                {
                    return false;
                }

                if (row.Guard is null && row.Body is Expr.Call { Arguments: [Expr.Variable argument] } call
                    && value is Erlang.Pattern.Variable input && !IsWildcard(input) && input.Name == argument.Name
                    && TryResolveOrdinaryCallTarget(call, out _))
                {
                    var target = (call.Module, call.Function);
                    // The first source location owns a shared tail block.
                    if (!calls.TryGetValue(target, out var emit))
                    {
                        emit = _ =>
                        {
                            owner.MoveToX0(XRegisterTag, 1);
                            EmitPreparedTail(call, location);
                        };
                        calls.Add(target, emit);
                    }

                    rows.Add(key, emit);
                    continue;
                }

                if (row.Body is not Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    || row.Guard is null || ReadPredicateColumn(value, row.Guard) is not { } predicate)
                {
                    return false;
                }

                rows.Add(key, predicate);
            }

            var blocks = rows.Values.Reverse().Distinct().ToDictionary(emit => emit, _ => Label());
            int reject = Label();
            EmitAtomMatrixSelection(0, reject, rows.Select(row => (row.Key, blocks[row.Value])));
            foreach (var block in blocks)
            {
                Mark(block.Value);
                block.Key(reject);
            }

            Mark(reject);
            owner.EmitLiteralReturn(fallback.Value);

            return true;
        }

        private Action<int>? ReadPredicateColumn(Pattern value, Expr guard)
        {
            if (value is Erlang.Pattern.Variable parameter && !IsWildcard(parameter))
            {
                string name;
                if (guard is Expr.GuardAlternatives { Items: [var left, var right] }
                    && BooleanTest(left, parameter.Name) is { } a && BooleanTest(right, parameter.Name) is { } b && a != b)
                {
                    name = AutoImportNames.IsBoolean;
                }
                else if (Test(guard, parameter.Name) is { } unary)
                {
                    name = unary.Function;
                }
                else
                {
                    return null;
                }

                return _ => EmitUnaryPredicate(name, 1);
            }

            if (value is not Erlang.Pattern.Tuple { Items.Count: > 0 } tuple
                || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return null;
            }

            var terms = PredicateConjuncts(guard).ToArray();
            var checks = new List<Expr.Call>();
            if (terms.Length != tuple.Items.Count)
            {
                return null;
            }

            for (int i = 0; i < terms.Length; i++)
            {
                if (Test(terms[i], ((Erlang.Pattern.Variable)tuple.Items[i]).Name) is not { } test)
                {
                    return null;
                }

                checks.Add(test);
            }

            return reject =>
            {
                EmitTupleArityGuard(1, checks.Count, reject);
                for (int i = 0; i < checks.Count; i++)
                {
                    owner.EmitTuplePart(1, i, 0);
                    if (i == checks.Count - 1)
                    {
                        EmitUnaryPredicate(checks[i].Function);
                    }
                    else
                    {
                        EmitProjectionTest(TypeGuardOpcode(checks[i]), 0, reject);
                    }
                }
            };

            Expr.Call? Test(Expr expression, string variable) =>
                expression is Expr.Call { Arguments: [Expr.Variable tested] } call && tested.Name == variable
                    && owner.ResolvesErlangBif(call) && TypeGuardOpcode(call) != 0 ? call : null;

            static string? BooleanTest(Expr expression, string variable) =>
                expression is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                    Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom atom }
                } && tested.Name == variable && atom.Name is ErlangBooleanAtoms.True or ErlangBooleanAtoms.False ? atom.Name : null;
        }
    }
}
