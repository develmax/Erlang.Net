using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProductArgumentRow(
            int Width,
            Atom[] Keys,
            Expr.Call Call,
            Term? Format,
            Term? Last
        );

        private bool TryEmitProductArgumentList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 2 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable invalid],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable value] }] } error
                } || invalid.Name != value.Name || !IndependentVariables([unused], invalid) || IsWildcard(invalid)
                || !HasOrdinaryClosedTryTarget(error))
            {
                return false;
            }

            var rows = new List<ProductArgumentRow>();
            var allKeys = new HashSet<Atom>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Variable context, var pattern],
                        Body: Expr.Call { Arguments: [Expr.Variable argument, ..] } call
                    }
                    || IsWildcard(context) || argument.Name != context.Name || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                if (pattern is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var binding, out pattern)
                        || binding.Name == context.Name || Semantics.Variables(pattern).Contains(binding.Name)
                        || LocalFunctionEntries.Walk(row.Body).OfType<Expr.Variable>().Any(v => v.Name == binding.Name))
                    {
                        return false;
                    }
                }

                if (pattern is not Erlang.Pattern.Tuple { Items.Count: >= 2 } tuple || !IndependentVariables(tuple.Items, context)
                    || tuple.Items.Count >= FirstReservedXRegister || tuple.Items.Any(IsWildcard))
                {
                    return false;
                }

                var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                List<Atom> keys = [];
                if (row.Guard is { } guard)
                {
                    IEnumerable<Expr> alternatives = guard is Expr.GuardAlternatives choices ? choices.Items : [guard];
                    foreach (var test in alternatives)
                    {
                        if (test is not Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable selector,
                                Right: Expr.Literal { Value: Atom key }
                            }
                            || fields.Length != 2 || selector.Name != fields[0].Name || !allKeys.Add(key))
                        {
                            return false;
                        }

                        keys.Add(key);
                    }
                }

                if (call.Arguments is [_, var format, Expr.List { Tail: null } list] && MatchesVariables(list.Items, fields)
                    && TryFoldSourceConstant(format, out var text))
                {
                    rows.Add(new(
                        fields.Length,
                        keys.ToArray(),
                        call,
                        text,
                        null
                    ));
                }
                else if (keys.Count == 0 && call.Arguments is [_, Expr.Tuple product]
                    && product.Items.Count == fields.Length + 1 && MatchesVariables(product.Items.Take(fields.Length).ToArray(), fields)
                    && TryFoldSourceConstant(product.Items[^1], out var last))
                {
                    rows.Add(new(
                        fields.Length,
                        [],
                        call,
                        null,
                        last
                    ));
                }
                else
                {
                    return false;
                }
            }

            bool guarded = allKeys.Count > 0;
            if (guarded ? rows.Count < 2 || rows.Any(row => row.Keys.Length == 0) || allKeys.Count < 2
                : rows.Select(row => row.Width).Distinct().Count() != rows.Count)
            {
                return false;
            }

            int reject = Label();
            var branches = rows.OrderByDescending(row => row.Width).ThenBy(row => row.Keys.Length)
                .Select(row => (Row: row, Target: rows.Count == 1 ? 0 : Label())).ToArray();
            if (guarded)
            {
                owner.EmitTupleCheck(1, 2, reject);
                owner.EmitTuplePart(1, 0, 2);
                owner.EmitTuplePart(1, 1, 3);
                owner.EmitMembershipSelect(
                    2,
                    reject,
                    branches.SelectMany(branch =>
                    branch.Row.Keys.Select(key => (Key: (Term)key, branch.Target)))
                    .OrderBy(item => (Atom)item.Key, AtomDispatchOrder).ToArray()
                );
            }
            else if (rows.Count == 1)
            {
                owner.EmitTupleCheck(1, rows[0].Width, reject);
            }
            else
            {
                owner.EmitTupleArityDispatch(reject, branches.Reverse().Select(branch => (branch.Row.Width, branch.Target)).ToArray(), 1);
            }

            foreach (var (row, target) in branches)
            {
                if (target != 0)
                {
                    Mark(target);
                }

                int width = row.Width;
                EmitOwnedRecordHeap(row.Format is null ? width + 2 : width * ConsHeapWords, guarded ? 4 : 2);
                if (!guarded)
                {
                    for (int i = 0; i < width; i++)
                    {
                        owner.EmitTuplePart(1, i, Register(i));
                    }
                }

                if (row.Format is { } text)
                {
                    for (int i = width - 1; i >= 0; i--)
                    {
                        void Head()
                        {
                            if (i == 0 && row.Keys is [var literal])
                            {
                                owner.LiteralOperand(literal);
                            }
                            else
                            {
                                owner.Operand(XRegisterTag, Register(i));
                            }
                        }

                        EmitBranchCons(Head, i == width - 1 ? null : 1, i == 0 ? 2 : 1);
                    }

                    owner.EmitConstant(text, 1);
                }
                else
                {
                    owner.EmitTupleHeader(XRegisterTag, width + 1, 1);
                    for (int i = 0; i < width; i++)
                    {
                        owner.Operand(XRegisterTag, Register(i));
                    }

                    owner.LiteralOperand(row.Last!);
                }

                EmitPreparedTail(row.Call, location);

                int Register(int i) => !guarded && i == width - 1 ? 1 : i + 2;
            }

            Mark(reject);
            EmitOwnedRecordHeap(3, 2);
            EmitMatchedPair(reason.Value, 1);
            EmitPreparedTail(error, location);

            return true;
        }
    }
}
