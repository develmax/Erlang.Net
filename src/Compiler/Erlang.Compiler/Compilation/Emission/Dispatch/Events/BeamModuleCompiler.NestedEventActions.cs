using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNestedEventActions(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2)
            {
                return false;
            }

            Atom? outer = null;
            var groups = new SortedDictionary<int, SortedDictionary<Atom, List<StateEvent>>>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable context,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom selector }, ..] } tuple]
                        },
                    Erlang.Pattern.Variable state]
                    }
                    || !(outer ??= tag).Equals(tag) || IsWildcard(state)
                    || !IndependentVariables(tuple.Items.Skip(1).Where(field => field is not Erlang.Pattern.Literal), context, state))
                {
                    return false;
                }

                if (!groups.TryGetValue(tuple.Items.Count, out var alternatives))
                {
                    alternatives = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(tuple.Items.Count, alternatives);
                }

                if (!alternatives.TryGetValue(selector, out var rows))
                {
                    rows = [];
                    alternatives.Add(selector, rows);
                }

                rows.Add(new(
                    row,
                    tuple,
                    null,
                    state,
                    null
                ));
            }

            if (outer is null || groups.Count < 2)
            {
                return false;
            }

            var retained = new Dictionary<Term, CursorBlock>();
            var flow = new CursorFlow();
            var widths = groups.Keys.ToDictionary(width => width, _ => new CursorBlock { Incoming = true });
            flow.Place(new(() =>
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    outer,
                    3
                );
                owner.EmitTuplePart(0, 2, 2);
                owner.EmitTupleArityDispatch(failure, widths.Select(entry => (entry.Key, entry.Value.Label)).ToArray(), 2);
            }));
            foreach (var (width, alternatives) in groups.Reverse())
            {
                var blocks = new Dictionary<Atom, CursorBlock>();
                var entry = widths[width];
                flow.Place(entry);
                foreach (var (tag, rows) in alternatives.Reverse())
                {
                    if (rows is [var simple] && simple.Pattern.Items.Skip(1).All(field => field is Erlang.Pattern.Variable)
                        && ReadStateEventResult(simple.Row.Body, simple.State) is { } key)
                    {
                        if (!retained.TryGetValue(key, out var exit))
                        {
                            exit = new(() => EmitStateEventResult(key, 1, 0));
                            retained.Add(key, exit);
                        }

                        exit.Incoming |= alternatives.Count > 1;
                        blocks.Add(tag, exit);
                        flow.Place(exit);
                    }
                    else
                    {
                        var target = new CursorBlock { Incoming = alternatives.Count > 1 };
                        blocks.Add(tag, target);
                        flow.Place(target);
                        if (!PlanProjectedEventExit(
                            flow,
                            target,
                            rows,
                            failure
                        ))
                        {
                            return false;
                        }
                    }
                }

                entry.Emit = () =>
                {
                    int register = alternatives.Count == 1 && retained.ContainsValue(blocks.Values.First()) ? 2 : 3;
                    owner.EmitTuplePart(2, 0, register);
                    if (alternatives.Count == 1)
                    {
                        owner.EmitAtomTest(register, alternatives.Keys.First().Name, failure);
                        if (entry.Next != blocks.Values.First())
                        {
                            JumpTo(blocks.Values.First().Label);
                        }
                    }
                    else
                    {
                        owner.EmitMembershipSelect(register, failure, alternatives.Keys.Select(key => ((Term)key, blocks[key].Label)));
                    }
                };
            }

            return flow.Write(this);
        }

        private bool PlanProjectedEventExit(
            CursorFlow flow,
            CursorBlock target,
            List<StateEvent> rows,
            int failure
        )
        {
            if (rows is [var projected] && ReadFreshRecordFields(projected.Pattern, [projected.State.Name], out _) is { } fields
                && projected.Row.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Call { Arguments: [var before] } enter, Expr.Call { Arguments: [Expr.Variable value] } emit,
                    Expr.Tuple { Items: [Expr.Literal key, Expr.Variable returned, Expr.Variable state] }]
                }
                && projected.State.Name == state.Name && fields.TryGetValue(value.Name, out int read)
                && fields.TryGetValue(returned.Name, out int keep) && BindActionCall(ref enter) && BindActionCall(ref emit)
                && TryFoldSourceConstant(before, out var intro))
            {
                target.Emit = () =>
                {
                    EmitFrameAllocation(3, 2);
                    SaveOutgoingX(2, 0);
                    SaveOutgoingX(1, 1);
                    owner.EmitConstant(intro, 0);
                    var at = EmitBranchCall(enter, owner.lastEmittedLine);
                    owner.EmitTuplePart(
                        0,
                        read,
                        0,
                        YRegisterTag
                    );
                    EmitBranchCall(emit, at);
                    EmitOwnedRecordHeap(4, 0);
                    owner.EmitTuplePart(
                        0,
                        keep,
                        0,
                        YRegisterTag
                    );
                    EmitProjectedEventTriple(key.Value, XRegisterTag, 1);
                };

                return true;
            }

            if (rows is [var match, var otherwise]
                && match.Pattern.Items is [_, Erlang.Pattern.Variable a, Erlang.Pattern.Literal test]
                && otherwise.Pattern.Items is [_, Erlang.Pattern.Variable b, Erlang.Pattern.Variable payload]
                && !IsWildcard(a) && !IsWildcard(b) && !IsWildcard(payload)
                && ReadProjectedEventWrites(match, a, null) is { } constant
                && ReadProjectedEventWrites(otherwise, b, payload) is { } converted)
            {
                var miss = new CursorBlock(converted) { Incoming = true };
                target.Emit = () =>
                {
                    owner.EmitTuplePart(2, 1, 0);
                    owner.EmitTuplePart(2, 2, 2);
                    EmitColumnComparison(2, test.Value, miss.Label);
                    constant();
                };
                flow.Place(miss);

                return true;
            }

            if (rows.Count < 2)
            {
                return false;
            }

            var selections = new SortedDictionary<Term, CursorBlock>(Comparer<Term>.Create((x, y) => TermOrder.Compare(x, y, exact: true)));
            foreach (var row in rows)
            {
                if (row.Pattern.Items is not [_, Erlang.Pattern.Variable, Erlang.Pattern.Literal { Value: Integer selector },
                    Erlang.Pattern.Variable input] || IsWildcard(input)
                    || row.Row.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [var prefix, Expr.List { Items: [Expr.Variable operand], Tail: null }] } effect, var output]
                    }
                    || input.Name != operand.Name || !TryFoldSourceConstant(prefix, out var literal) || !BindActionCall(ref effect)
                    || ReadStateEventResult(output, row.State) is not { } result || selections.ContainsKey(selector))
                {
                    return false;
                }

                selections.Add(
                    selector,
                    new(() =>
                {
                    EmitFrameAllocation(3, 1, 2);
                    SaveOutgoingX(1, 0);
                    EmitFormatCons(
                        XRegisterTag,
                        2,
                        null,
                        0,
                        1
                    );
                    owner.EmitConstant(literal, 0);
                    EmitBranchCall(effect, owner.lastEmittedLine);
                    EmitStateEventResult(result, 0, 1);
                })
                    {
                        Incoming = true
                    }
                );
            }

            target.Emit = () =>
            {
                owner.EmitTuplePart(2, 2, 3);
                owner.EmitTuplePart(2, 3, 2);
                owner.EmitMembershipSelect(3, failure, selections.Select(pair => (pair.Key, pair.Value.Label)));
            };
            foreach (var block in selections.Values.Reverse())
            {
                flow.Place(block);
            }

            return true;
        }

        private void EmitProjectedEventTriple(Term tag, int idTag, int slot)
        {
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            owner.Operand(idTag, 0);
            owner.Operand(YRegisterTag, slot);
            owner.EmitFrameReturn(slot + 1);
        }

        private Action? ReadProjectedEventWrites(StateEvent row, Erlang.Pattern.Variable id, Erlang.Pattern.Variable? data)
        {
            if (row.Row.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Call { Arguments: [var header] } first, Expr.Call { Arguments: [var argument] } second,
                Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable source, Expr.Variable state] }]
                }
                || source.Name != id.Name || state.Name != row.State.Name || !BindActionCall(ref first) || !BindActionCall(ref second)
                || !TryFoldSourceConstant(header, out var prefix))
            {
                return null;
            }

            Action prepare;
            int slot = data is null ? 1 : 2;
            if (data is null && TryFoldSourceConstant(argument, out var literal))
            {
                prepare = () => owner.EmitConstant(literal, 0);
            }
            else if (data is not null && argument is Expr.Binary
            {
                Operator: ErlangOperators.Append,
                Left: var lead, Right: Expr.Call convert
            }
                && TryFoldSourceConstant(lead, out var text) && MatchesVariables(convert.Arguments, data) && BindActionCall(ref convert))
            {
                prepare = () =>
                {
                    ReloadOutgoingY(1, 0);
                    EmitFrameInitialization(1, 2);
                    EmitBranchCall(convert, owner.lastEmittedLine);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(text, 0);
                    EmitAppend();
                };
            }
            else
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(slot + 1, slot + 1);
                SaveOutgoingX(0, 0);
                if (data is not null)
                {
                    SaveOutgoingX(2, 1);
                }

                SaveOutgoingX(1, slot);
                owner.EmitConstant(prefix, 0);
                EmitBranchCall(first, owner.lastEmittedLine);
                prepare();
                EmitBranchCall(second, owner.lastEmittedLine);
                EmitOwnedRecordHeap(4, 0);
                EmitProjectedEventTriple(tag.Value, YRegisterTag, slot);
            };
        }
    }
}
