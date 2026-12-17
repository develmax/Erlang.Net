using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private CursorBlock CursorAtomTable(
            CursorBlock miss,
            int input,
            Dictionary<Atom, CursorBlock> targets,
            Action? project = null
        )
        {
            miss.Incoming = true;

            return new(() =>
            {
                project?.Invoke();
                var table = targets.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                    .Select(pair => ((Term)pair.Key, pair.Value.Label));
                owner.EmitMembershipSelect(input, miss.Label, table);
            });
        }

        private bool PlanCursorReductions(
            CursorFlow flow,
            Expr.Case choice,
            CursorBindings scope,
            int input,
            CursorBlock miss,
            CursorBlock table
        )
        {
            var targets = new Dictionary<Atom, CursorBlock>();
            foreach (var arm in choice.Clauses)
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] }
                    || ReadCursorExit(arm.Body, scope) is not { } exit || PlanCursorExit(exit) is not { } emit
                    || !targets.TryAdd(key, new(emit) { Incoming = true }))
                {
                    return false;
                }
            }
            if (targets.Count < 2)
            {
                return false;
            }

            table.Emit = CursorAtomTable(
                miss,
                input,
                targets,
                table.Emit
            ).Emit;
            flow.Place(table);
            foreach (var row in targets.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)))
            {
                flow.Place(row.Value);
            }

            return true;
        }

        private bool PlanCursorEnd(
            CursorFlow flow,
            Clause[] empty,
            CursorBlock fallback,
            CursorBlock entry
        )
        {
            if (empty.Length == 0 || empty[^1] is not
                {
                    Patterns: [_, Erlang.Pattern.Variable state],
                    Body: Expr.Case { Value: Expr.Variable selected } choice
                }
                || IsWildcard(state) || selected.Name != state.Name)
            {
                return false;
            }

            entry.Emit = () => owner.EmitNilTest(XRegisterTag, 0, fallback.Label);
            flow.Place(entry);
            var check = new CursorBlock();
            foreach (var clause in empty.SkipLast(1))
            {
                var bindings = new CursorBindings();
                if (clause.Patterns[1] is not AliasPattern
                    {
                        Left: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom key }, AliasPattern
                            {
                                Left: Erlang.Pattern.List { Items: [var ignore], Tail: null },
                                Right: Erlang.Pattern.Variable list
                            }]
                        }, Right: Erlang.Pattern.Variable alias
                    }
                    || !IsWildcard(ignore) || !DistinctBindings(list, alias)
                    || !bindings.Bind(list, 0) || ReadCursorExit(clause.Body, bindings) is not { } exit
                    || PlanCursorExit(exit) is not { } emit)
                {
                    return false;
                }
                var miss = new CursorBlock { Incoming = true };
                check.Emit = () =>
                {
                    owner.EmitRecordTest(
                        miss.Label,
                        XRegisterTag,
                        1,
                        key,
                        2
                    );
                    owner.EmitTuplePart(1, 1, 0);
                    owner.EmitNonemptyList(0, miss.Label);
                    owner.Op(GetTail, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                    owner.EmitNilTest(XRegisterTag, 2, miss.Label);
                    emit();
                };
                flow.Place(check);
                check = miss;
            }

            var atoms = choice.Clauses.Where(row => row.Patterns is [Erlang.Pattern.Literal { Value: Atom }]).ToArray();
            var tuples = choice.Clauses.Except(atoms).ToArray();
            if (tuples.Length < 2 || atoms.Length + tuples.Length != choice.Clauses.Count
                || tuples.Any(row => row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: >= 2 }], Body: Expr.Case }))
            {
                return false;
            }

            var arities = new Dictionary<int, CursorBlock>();
            var atomTable = new CursorBlock { Incoming = true };
            var failure = new CursorBlock { Incoming = true };
            Action dispatch = () => owner.EmitTupleArityDispatch(
                failure.Label,
                arities.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value.Label)).ToArray(),
                register: 1,
                typeFailure: atomTable.Label
            );
            check.Emit = dispatch;
            flow.Place(check);
            foreach (var row in tuples.OrderByDescending(row => ((Erlang.Pattern.Tuple)row.Patterns[0]).Items.Count))
            {
                var fields = ((Erlang.Pattern.Tuple)row.Patterns[0]).Items;
                var branch = (Expr.Case)row.Body;
                var scope = new CursorBindings();
                int width = fields.Count;
                if (branch.Value is not Expr.Variable input || fields[0] is not Erlang.Pattern.Variable header || input.Name != header.Name)
                {
                    return false;
                }

                int Column(int i) => i == 0 ? 0 : i == width - 1 ? 1 : i + 1;
                for (int i = 0; i < width; ++i)
                {
                    if (fields[i] is not Erlang.Pattern.Variable field || field.Name == state.Name || !scope.Bind(field, Column(i)))
                    {
                        return false;
                    }
                }

                var table = new CursorBlock(() =>
                {
                    for (int i = 0; i < width; ++i)
                    {
                        owner.EmitTuplePart(1, i, Column(i));
                    }
                })
                { Incoming = true };
                if (!arities.TryAdd(width, table)
                    || !PlanCursorReductions(
                        flow,
                        branch,
                        scope,
                        0,
                        CursorCaseFailure(flow, branch, 0),
                        table
                    ))
                {
                    return false;
                }
            }

            failure.Emit = () =>
            {
                if (CaseSourceLocation(choice) is { } source)
                {
                    owner.EmitLine(source);
                }
                owner.Op(CaseEnd, XRegisterTag, 1);
            };
            flow.Fail(failure);

            return PlanCursorReductions(
                flow,
                choice with { Clauses = atoms },
                new(),
                1,
                failure,
                atomTable
            );
        }

        private bool PlanCursorRows(
            CursorFlow flow,
            CursorBlock entry,
            List<Clause> rows,
            bool tuple
        )
        {
            bool observedHead = false;
            for (int i = 0; i < rows.Count; ++i)
            {
                var scope = new CursorBindings();
                var row = rows[i];
                if (row.Patterns[0] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }
                    || !scope.Bind(head, 2) || !scope.Bind(tail, 3)
                    || row.Body is not Expr.Case { Value: Expr.Variable selector } choice || selector.Name != head.Name)
                {
                    return false;
                }

                var miss = new CursorBlock { Incoming = true };
                var branch = entry;
                if (tuple)
                {
                    var payload = ((Erlang.Pattern.Tuple)row.Patterns[1]).Items[1];
                    if (i == rows.Count - 1)
                    {
                        if (payload is not Erlang.Pattern.Variable value || !scope.Bind(value, 5))
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (payload is not Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Literal { Value: Integer key }],
                                Tail: Erlang.Pattern.Variable rest
                            } || !scope.Bind(rest, int.MaxValue))
                        {
                            return false;
                        }

                        // The tail is intentionally not projected. If a branch
                        // needs it outside its matched cell, reject this plan.
                        scope.Matched.Add((new(Literal: key), new(int.MaxValue)), new(5));
                        observedHead = true;
                        branch.Emit = () =>
                        {
                            owner.EmitNonemptyList(5, miss.Label);
                            owner.Op(GetHead, XRegisterTag, 5);
                            owner.Operand(XRegisterTag, 0);
                            owner.Op(ExactEqualTest, LabelTag, miss.Label);
                            owner.Operand(XRegisterTag, 0);
                            owner.LiteralOperand(key);
                        };
                        flow.Place(branch);
                        branch = new();
                    }
                }
                if (!observedHead)
                {
                    scope.Matched.Add((new(2), new(3)), new(0));
                }

                if (!ReadCursorTests(
                    flow,
                    branch,
                    scope,
                    choice
                ))
                {
                    return false;
                }
                entry = miss;
            }

            return true;
        }

        private bool TryEmitCursorStates(FunctionDefinition function)
        {
            if (function.Arity != 2 || recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Clauses.Count < 4 || function.Clauses[0].Patterns is not [var first, _]
                || !IsEmptyListPattern(first) || function.Clauses.Any(row => row.Guard is not null || row.Patterns.Count != 2)
                || function.Clauses[^1].Patterns is not [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state]
                || function.Clauses[^2].Patterns is not [Erlang.Pattern.Variable whole, Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom other }, Erlang.Pattern.Variable item]
                }])
            {
                return false;
            }

            var fallbackBindings = new CursorBindings();
            var projection = new CursorBindings();
            if (!fallbackBindings.Bind(input, 0) || !fallbackBindings.Bind(state, 1)
                || !projection.Bind(whole, 0) || !projection.Bind(item, 1)
                || ReadCursorExit(function.Clauses[^1].Body, fallbackBindings) is not { } final
                || ReadCursorExit(function.Clauses[^2].Body, projection) is not { } special
                || PlanCursorExit(final) is not { } emitFinal
                || special is not { Steps: [{ Effect: null }], Tail: null } || PlanCursorExit(special, () => owner.EmitTuplePart(1, 1, 1)) is not { } emitSpecial)
            {
                return false;
            }

            var atoms = new Dictionary<Atom, List<Clause>>();
            var tuples = new Dictionary<Atom, List<Clause>>();
            var rows = function.Clauses.SkipLast(2).ToArray();
            var empty = rows.TakeWhile(row => IsEmptyListPattern(row.Patterns[0])).ToArray();
            foreach (var row in rows.Skip(empty.Length))
            {
                if (row.Patterns[1] is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _] })
                {
                    if (!tuples.TryGetValue(tag, out var group))
                    {
                        group = [];
                        tuples.Add(tag, group);
                    }
                    group.Add(row);
                }
                else if (row.Patterns[1] is not Erlang.Pattern.Literal { Value: Atom key } || !atoms.TryAdd(key, [row]))
                {
                    return false;
                }
            }
            if (tuples.Count < 2 || atoms.Count < 2)
            {
                return false;
            }

            var flow = new CursorFlow();
            var end = new CursorBlock { Incoming = true };
            var miss = new CursorBlock { Incoming = true };
            var simple = new CursorBlock { Incoming = true };
            var tagged = new Dictionary<Atom, CursorBlock>();
            var ordinary = new Dictionary<Atom, CursorBlock>();
            flow.Place(CursorAtomTable(
                miss,
                4,
                tagged,
                () =>
            {
                owner.EmitNonemptyList(0, end.Label);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.Op(IsTuple, LabelTag, simple.Label);
                owner.Operand(XRegisterTag, 1);
                owner.Op(TestArity, LabelTag, miss.Label);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(1, 0, 4);
                owner.EmitTuplePart(1, 1, 5);
            }
            ));
            foreach (var pair in tuples.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)))
            {
                var block = new CursorBlock { Incoming = true };
                tagged.Add(pair.Key, block);
                if (!PlanCursorRows(
                    flow,
                    block,
                    pair.Value,
                    true
                ))
                {
                    return false;
                }
            }
            simple.Emit = CursorAtomTable(miss, 1, ordinary).Emit;
            flow.Place(simple);
            foreach (var pair in atoms.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)))
            {
                var block = new CursorBlock { Incoming = true };
                ordinary.Add(pair.Key, block);
                if (!PlanCursorRows(
                    flow,
                    block,
                    pair.Value,
                    false
                ))
                {
                    return false;
                }
            }
            if (!PlanCursorEnd(
                flow,
                empty,
                miss,
                end
            ))
            {
                return false;
            }

            var done = new CursorBlock(emitFinal) { Incoming = true };
            miss.Emit = () =>
            {
                owner.EmitRecordTest(
                    done.Label,
                    XRegisterTag,
                    1,
                    other,
                    2
                );
                emitSpecial();
            };
            flow.Place(miss);
            flow.Place(done);

            return flow.Write(this);
        }
    }
}
