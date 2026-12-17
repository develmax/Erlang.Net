using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedArgumentRow(Atom Key, Action<int> Emit);

        private NestedArgumentRow? ReadNestedArgumentRow(Clause row)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Literal { Value: Atom key },
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                                Erlang.Pattern.Literal { Value: Atom envelope },
                                Erlang.Pattern.Tuple
                        {
                            Items: [
                                        Erlang.Pattern.Literal { Value: Atom type }, Erlang.Pattern.Literal { Value: Atom operation },
                                        Erlang.Pattern.List { Items.Count: > 0 } source
                                    ]
                        }
                            ]
                    },
                        Erlang.Pattern.Variable saved
                    ],
                    Body: Expr.Tuple
                    {
                        Items: [
                            Expr.Call { Arguments: [var prefix, Expr.List { Tail: null } operands] } call,
                            Expr.Variable returned
                        ]
                    }
                } || IsWildcard(saved) || saved.Name != returned.Name || !TryFoldSourceConstant(prefix, out var title)
                || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }

            var inputs = operands.Items.TakeWhile(item => item is Expr.Variable).Cast<Expr.Variable>().ToArray();
            if (inputs.Length == 0)
            {
                return null;
            }
            var suffix = new List<Term>();
            foreach (var argument in operands.Items.Skip(inputs.Length))
            {
                if (!TryFoldSourceConstant(argument, out var literal))
                {
                    return null;
                }
                suffix.Add(literal);
            }
            var bound = new HashSet<string>(StringComparer.Ordinal) { saved.Name };
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            var checks = new List<Action<int>>();
            int fresh = 4;
            int pending = -1;
            if (!Visit(source, 3, true) || fresh >= FirstReservedXRegister
                || inputs.Any(input => !registers.ContainsKey(input.Name)))
            {
                return null;
            }
            int live = Math.Max(4, registers.Values.Max() + 1);
            if (pending >= 0)
            {
                live = Math.Max(live, pending + 1);
            }
            var tail = Term.List(suffix.ToArray());

            return new(
                key,
                failure =>
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    envelope,
                    2
                );
                owner.EmitTuplePart(1, 1, 3);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    3,
                    type,
                    3
                );
                owner.EmitTuplePart(3, 1, 4);
                owner.EmitAtomTest(4, operation.Name, failure);
                owner.EmitTuplePart(3, 2, 3);
                foreach (var check in checks)
                {
                    check(failure);
                }
                EmitFrameAllocation(live, 1, inputs.Length * ConsHeapWords);
                SaveOutgoingX(2, 0);
                if (pending >= 0)
                {
                    owner.Op(GetHead, XRegisterTag, pending);
                    owner.Operand(XRegisterTag, 0);
                }
                for (int n = inputs.Length - 1; n >= 0; n--)
                {
                    int register = registers[inputs[n].Name];
                    owner.Op(PutList, XRegisterTag, register);
                    if (n == inputs.Length - 1)
                    {
                        owner.LiteralOperand(tail);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    owner.Operand(XRegisterTag, n == 0 ? 1 : 0);
                }
                owner.EmitConstant(title, 0);
                EmitBranchCall(call with
                {
                    Module = module
                }, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
            );

            bool Visit(Erlang.Pattern.List list, int cursor, bool outer)
            {
                if (list.Tail is not null && !IsWildcard(list.Tail))
                {
                    return false;
                }
                for (int i = 0; i < list.Items.Count; i++)
                {
                    var field = list.Items[i];
                    int next = fresh;
                    checks.Add(failure => owner.EmitNonemptyList(cursor, failure));
                    if (field is AliasPattern alias)
                    {
                        if (!TryReadPatternAlias(alias, out var name, out field) || field is not Erlang.Pattern.Literal
                            || !IsWildcard(name) && !bound.Add(name.Name))
                        {
                            return false;
                        }
                    }
                    if (field is Erlang.Pattern.Literal { Value: Atom marker })
                    {
                        checks.Add(failure =>
                        {
                            owner.EmitListParts(
                                cursor,
                                XRegisterTag,
                                next,
                                XRegisterTag,
                                cursor
                            );
                            owner.EmitAtomTest(next, marker.Name, failure);
                        });
                    }
                    else if (field is Erlang.Pattern.Variable variable)
                    {
                        if (!IsWildcard(variable) && !bound.Add(variable.Name))
                        {
                            return false;
                        }
                        bool final = i == list.Items.Count - 1 && list.Tail is not null;
                        if (inputs.All(input => input.Name != variable.Name))
                        {
                            if (!final)
                            {
                                checks.Add(_ =>
                                {
                                    owner.Op(GetTail, XRegisterTag, cursor);
                                    owner.Operand(XRegisterTag, cursor);
                                });
                            }
                        }
                        else if (final && pending == -1 && inputs[^1].Name == variable.Name
                            && inputs.Count(input => input.Name == variable.Name) == 1)
                        {
                            // No subsequent tail test needs the list cell. Load
                            // its head only on the committed, allocated path.
                            pending = cursor;
                            registers.Add(variable.Name, 0);
                        }
                        else
                        {
                            checks.Add(_ => owner.EmitListParts(
                                cursor,
                                XRegisterTag,
                                next,
                                XRegisterTag,
                                cursor
                            ));
                            registers.Add(variable.Name, fresh++);
                        }
                    }
                    else if (outer && field is Erlang.Pattern.List nested)
                    {
                        checks.Add(_ => owner.EmitListParts(
                            cursor,
                            XRegisterTag,
                            next,
                            XRegisterTag,
                            cursor
                        ));
                        fresh++;
                        if (!Visit(nested, next, false))
                        {
                            return false;
                        }
                    }
                    else
                    {
                        return false;
                    }
                }
                if (list.Tail is null)
                {
                    checks.Add(failure => owner.EmitNilTest(XRegisterTag, cursor, failure));
                }

                return true;
            }
        }

        private bool TryEmitNestedArgumentRows(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses.Count == 0)
            {
                return false;
            }
            var rows = new Dictionary<Atom, NestedArgumentRow>();
            foreach (var row in function.Clauses)
            {
                if (ReadNestedArgumentRow(row) is not { } plan || !rows.TryAdd(plan.Key, plan))
                {
                    return false;
                }
            }
            if (rows.Count == 1)
            {
                var single = rows.Values.Single();
                owner.EmitAtomTest(0, single.Key.Name, failure);
                single.Emit(failure);
            }
            else
            {
                var ordered = rows.Values.OrderByDescending(row => row.Key, Comparer<Atom>.Create(
                    (a, b) => TermOrder.Compare(a, b, exact: true))).Select(row => (Row: row, Entry: Label())).ToArray();
                EmitLiteralBranches(0, failure, ordered.Select(item => ((Term)item.Row.Key, item.Entry)).ToArray());
                foreach (var (row, entry) in ordered)
                {
                    Mark(entry);
                    row.Emit(failure);
                }
            }

            return true;
        }
    }
}
