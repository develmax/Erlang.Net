using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (Atom Tag, int Width, int Index, Erlang.Pattern Value)? ReadSingleStateField(Erlang.Pattern.Tuple tuple)
        {
            if (tuple.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, ..])
            {
                return null;
            }

            var fields = tuple.Items.Select((field, i) => (field, i)).Skip(1).Where(pair => !IsWildcard(pair.field)).ToArray();

            return fields is [var selected] ? (tag, tuple.Items.Count, selected.i, selected.field) : null;
        }

        private Action? PlanSelectedEffect(
            Expr.Call call,
            Erlang.Pattern.Variable category,
            Erlang.Pattern.Variable title,
            Erlang.Pattern.Variable formatted,
            BeamSourceLocation previous
        )
        {
            if (call.Arguments is not [var first, Expr.Literal level, Expr.Variable header, Expr.Literal template,
                    Expr.List { Items: [Expr.Variable content], Tail: null }, ..] || !TryResolveOrdinaryCallTarget(call, out _)
                || header.Name != title.Name || content.Name != formatted.Name || call.Arguments.Skip(5).Any(field =>
                    !AttributeLiteral.TryNormalizeConstant(field, out _)))
            {
                return null;
            }

            var extra = new List<Term>();
            foreach (var field in call.Arguments.Skip(5))
            {
                if (!AttributeLiteral.TryNormalizeConstant(field, out var term))
                {
                    return null;
                }
                extra.Add(term);
            }
            if (first is not Expr.Literal && (first is not Expr.Variable input || input.Name != category.Name))
            {
                return null;
            }

            return () =>
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 4);
                ReloadOutgoingY(2, 2);
                if (first is Expr.Literal constant)
                {
                    owner.EmitConstant(level.Value, 1);
                    owner.EmitConstant(template.Value, 3);
                    for (int i = 0; i < extra.Count; ++i)
                    {
                        owner.EmitConstant(extra[i], i + 5);
                    }
                    owner.EmitSlotKills([1, 2]);
                    owner.EmitConstant(constant.Value, 0);
                }
                else
                {
                    owner.EmitConstant(template.Value, 3);
                    owner.EmitConstant(level.Value, 1);
                    for (int i = 0; i < extra.Count; ++i)
                    {
                        owner.EmitConstant(extra[i], i + 5);
                    }
                    ReloadOutgoingY(1, 0);
                    owner.EmitSlotKills([1, 2]);
                }
                EmitBranchCall(call, previous);
            };
        }

        private bool PlanFilteredReply(
            CursorFlow flow,
            CursorBlock start,
            List<Clause> clauses,
            CursorBlock completed,
            Term prefix,
            Term status,
            int failure
        )
        {
            if (clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [_, var map, var wildcard] }, var skipped,
                    AliasPattern { Left: Erlang.Pattern.Tuple checkedState, Right: Erlang.Pattern.Variable original }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.Call { Function: AutoImportNames.Node } remote,
                        Right: Expr.Call { Function: AutoImportNames.Node, Arguments.Count: 0 } local
                    },
                    Body: Expr.Tuple { Items: [Expr.Literal response, Expr.Literal ok, Expr.Variable same] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [_, AliasPattern
                        {
                            Left: var message,
                            Right: Erlang.Pattern.Variable named
                        }, var config]
                    }, var ignored,
                        AliasPattern { Left: Erlang.Pattern.Tuple savedState, Right: Erlang.Pattern.Variable state }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable header, Value: Expr.Call prepare },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable text, Value: Expr.Call
                            {
                                DynamicRemote: true,
                                Module: ErlangModuleNames.Module, Function: AutoImportNames.Apply, Arguments: [
                                Expr.Variable module, Expr.Literal { Value: Atom method }, Expr.List { Tail: null } arguments]
                            } apply
                        },
                        Expr.Case { Value: Expr.Variable mode } choice,
                        Expr.Tuple { Items: [Expr.Literal result, Expr.Literal ready, Expr.Variable retained] }]
                    }
                }]
                || ReadMapColumn(map) is not { Path.Length: 2, Leaf: Erlang.Pattern.Variable sender } source
                || !IsWildcard(wildcard) || !DistinctBindings(sender, original) || !IndependentVariables([skipped], sender, original)
                || !owner.ResolvesErlangBif(remote) || !owner.ResolvesErlangBif(local) || !MatchesVariables(remote.Arguments, sender)
                || same.Name != original.Name || !response.Value.Equals(prefix) || !ok.Value.Equals(status)
                || ReadSingleStateField(checkedState) is not { Value: Erlang.Pattern.Literal expected } tested
                || ReadSingleStateField(savedState) is not { Value: Erlang.Pattern.Variable selector } selected
                || !tested.Tag.Equals(selected.Tag) || tested.Width != selected.Width
                || ReadMapColumn(message) is not { Path.Length: >= 2, Leaf: Erlang.Pattern.Variable category } path
                || !path.Path[0].Equals(source.Path[0])
                || ReadMapColumn(config) is not
                {
                    Leaf: Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable formatter, Erlang.Pattern.Variable parameter]
                    }
                } settings
                || !DistinctBindings(
                    named,
                    state,
                    category,
                    formatter,
                    parameter,
                    selector,
                    header,
                    text
                )
                || !IndependentVariables(
                    [ignored],
                    named,
                    state,
                    category,
                    formatter,
                    parameter,
                    selector,
                    header,
                    text
                )
                || !MatchesVariables(prepare.Arguments, state) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || module.Name != formatter.Name || !MatchesVariables(arguments.Items, named, parameter)
                || mode.Name != selector.Name || retained.Name != state.Name || choice.Clauses.Count < 2)
            {
                return false;
            }

            var branches = new Dictionary<Atom, CursorBlock>();
            foreach (var row in choice.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Call effect }
                    || PlanSelectedEffect(
                        effect,
                        category,
                        header,
                        text,
                        CallLocation(apply, location)
                    ) is not { } emit
                    || !branches.TryAdd(key, new(emit) { Incoming = true }))
                {
                    return false;
                }
            }

            var fallback = new CursorBlock { Incoming = true };
            var finish = new CursorBlock { Incoming = true };
            var invalid = CursorCaseFailure(flow, choice, 1);
            invalid.Incoming = true;
            start.Emit = () =>
            {
                EmitMapColumn(
                    4,
                    3,
                    source.Path.Take(1),
                    failure
                );
                EmitMapTest(3, failure);
                EmitKnownMapFields(
                    XRegisterTag,
                    3,
                    fallback.Label,
                    (source.Path[1], XRegisterTag, 6)
                );
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    tested.Tag,
                    tested.Width
                );
                owner.EmitTuplePart(2, tested.Index, 7);
                owner.Op(ExactEqualTest, LabelTag, fallback.Label);
                owner.Operand(XRegisterTag, 7);
                owner.LiteralOperand(expected.Value);
                owner.Op(BifOne, LabelTag, fallback.Label);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, remote.Function, 1));
                owner.Operand(XRegisterTag, 6);
                owner.Operand(XRegisterTag, 6);
                EmitZeroGuardBif(local.Function, 7);
                owner.Op(ExactEqualTest, LabelTag, completed.Label);
                owner.EmitTypedRegister(6, AtomTypeBits);
                owner.EmitTypedRegister(7, AtomTypeBits);
            };
            flow.Place(start);

            fallback.Emit = () =>
            {
                EmitKnownMapFields(
                    XRegisterTag,
                    3,
                    failure,
                    (path.Path[1], XRegisterTag, 3)
                );
                EmitMapColumn(
                    3,
                    3,
                    path.Path.Skip(2),
                    failure
                );
                EmitMapColumn(
                    5,
                    5,
                    settings.Path,
                    failure
                );
                owner.EmitTupleCheck(5, 2, failure);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    selected.Tag,
                    selected.Width
                );
                EmitFrameAllocation(6, 4);
                SaveOutgoingX(5, 0);
                SaveOutgoingX(3, 1);
                SaveOutgoingX(4, 2);
                SaveOutgoingX(2, 3);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(prepare, location);
                owner.EmitTuplePart(
                    0,
                    0,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    0,
                    1,
                    2,
                    YRegisterTag
                );
                ReloadOutgoingY(2, 3);
                SaveOutgoingX(0, 2);
                owner.Op(Swap, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.MoveToX0(XRegisterTag, 3);
                owner.EmitConstant(method, 3);
                owner.EmitSlotKills([0]);
                EmitPreparedApply(
                    apply,
                    2,
                    null,
                    at
                );
                owner.EmitTuplePart(
                    3,
                    selected.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitMembershipSelect(
                    1,
                    invalid.Label,
                    branches.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                    .Select(pair => ((Term)pair.Key, pair.Value.Label))
                );
            };
            flow.Place(fallback);

            foreach (var row in branches.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)))
            {
                var block = row.Value;
                var action = block.Emit!;
                block.Emit = () =>
                {
                    action();
                    if (block.Next != finish)
                    {
                        JumpTo(finish.Label);
                    }
                };
                flow.Place(block);
            }

            finish.Emit = () =>
            {
                EmitOwnedRecordHeap(4, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(result.Value);
                owner.LiteralOperand(ready.Value);
                owner.Operand(YRegisterTag, 3);
                owner.EmitFrameReturn(4);
            };
            flow.Place(finish);

            return true;
        }

        private bool TryEmitStateReplyRows(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 3 || function.Clauses.Count < 5)
            {
                return false;
            }

            var groups = new Dictionary<int, Dictionary<Atom, List<Clause>>>();
            Atom? request = null;
            Term? prefix = null;
            Term? status = null;
            foreach (var clause in function.Clauses)
            {
                if (clause is
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom command },
                        var skip, Erlang.Pattern.Variable state], Body: Expr.Tuple
                        {
                            Items: [
                            Expr.Literal tag, Expr.Literal ok, Expr.Variable same]
                        }
                    }
                    && !IsWildcard(state) && state.Name == same.Name && IndependentVariables([skip], state) && request is null)
                {
                    request = command;
                    prefix = tag.Value;
                    status = ok.Value;
                    continue;
                }
                if (clause.Patterns[0] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, ..] } tuple
                    || tuple.Items.Count is not (2 or 3))
                {
                    return false;
                }

                if (!groups.TryGetValue(tuple.Items.Count, out var matrix))
                {
                    matrix = [];
                    groups.Add(tuple.Items.Count, matrix);
                }
                if (!matrix.TryGetValue(key, out var rows))
                {
                    rows = [];
                    matrix.Add(key, rows);
                }
                rows.Add(clause);
            }

            if (request is null || groups.Count < 2 || groups.Values.Any(group => group.Count < 2))
            {
                return false;
            }

            var flow = new CursorFlow();
            var scalar = new CursorBlock { Incoming = true };
            var completed = new CursorBlock { Incoming = true };
            var arities = new Dictionary<int, CursorBlock>();
            var miss = new CursorBlock { Label = failure };
            flow.Place(new(() => owner.EmitTupleArityDispatch(failure,
                arities.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value.Label)).ToArray(), typeFailure: scalar.Label)));
            foreach (var group in groups.OrderByDescending(pair => pair.Key))
            {
                int width = group.Key;
                var table = new Dictionary<Atom, CursorBlock>();
                var dispatch = CursorAtomTable(
                    miss,
                    3,
                    table,
                    () =>
                {
                    for (int i = 0; i < width; ++i)
                    {
                        owner.EmitTuplePart(0, i, i + 3);
                    }
                }
                );
                dispatch.Incoming = true;
                arities.Add(width, dispatch);
                flow.Place(dispatch);
                foreach (var pair in group.Value.OrderByDescending(row => row.Key, Comparer<Atom>.Create(CompareAtoms)))
                {
                    var branch = new CursorBlock { Incoming = true };
                    table.Add(pair.Key, branch);
                    var rows = pair.Value;
                    if (width == 2)
                    {
                        if (rows is not [var clause] || ((Erlang.Pattern.Tuple)clause.Patterns[0]).Items[1] is not Erlang.Pattern.Variable)
                        {
                            return false;
                        }

                        branch.Emit = ReadImmediateReply(
                            flow,
                            clause,
                            4,
                            0
                        );
                        flow.Place(branch);
                    }
                    else if (rows[0].Patterns[2] is AliasPattern)
                    {
                        if (!PlanFilteredReply(
                            flow,
                            branch,
                            rows,
                            completed,
                            prefix!,
                            status!,
                            failure
                        ))
                        {
                            return false;
                        }
                    }
                    else if (!PlanTaggedReplyRows(flow, branch, rows))
                    {
                        return false;
                    }
                }
            }
            scalar.Emit = () => owner.EmitAtomTest(0, request.Name, failure);
            completed.Emit = () =>
            {
                EmitOwnedRecordHeap(4, 3);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(prefix!);
                owner.LiteralOperand(status!);
                owner.Operand(XRegisterTag, 2);
                owner.instructions.WriteByte(Return);
            };
            flow.Place(scalar);
            flow.Place(completed);

            return flow.Write(this);
        }
    }
}
