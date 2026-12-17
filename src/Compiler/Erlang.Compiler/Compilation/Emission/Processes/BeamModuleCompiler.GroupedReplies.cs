using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool PlanScalarReply(
            CursorFlow flow,
            CursorBlock block,
            Clause row,
            int failure
        )
        {
            var ignored = row.Patterns[1];
            if (row.Patterns[2] is Erlang.Pattern.Variable input && !IsWildcard(input) && IndependentVariables([ignored], input)
                && PlanRecordReply(
                    flow,
                    row.Body,
                    input,
                    new Dictionary<string, ReplyValue>()
                ) is { } update)
            {
                block.Emit = update;

                return true;
            }
            if (ReadEventRecord(row.Patterns[2]) is not { Alias: { } alias } record
                || row.Body is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable value, Expr.Variable same] }
                || !record.Fields.TryGetValue(value.Name, out int index) || same.Name != alias.Name
                || ignored is not Erlang.Pattern.Variable skip
                || !IsWildcard(skip) && (record.Fields.ContainsKey(skip.Name) || skip.Name == alias.Name))
            {
                return false;
            }

            block.Emit = () =>
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    record.Tag,
                    record.Count
                );
                EmitOwnedRecordHeap(4, 3);
                owner.EmitTuplePart(2, index, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                owner.instructions.WriteByte(Return);
            };

            return true;
        }

        private bool PlanReplyProjection(
            CursorFlow flow,
            CursorBlock block,
            Clause row,
            Erlang.Pattern.Variable[] fields,
            Erlang.Pattern.Variable state,
            int failure
        )
        {
            if (row.Patterns[1] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable from, var any] }
                || !IsWildcard(any) || !IndependentVariables([from], [state, .. fields]))
            {
                return false;
            }

            if (fields.Length == 3 && !IsWildcard(from) && row.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Call process, Expr.Call { Arguments.Count: 0 } after, Expr.Tuple
                    {
                        Items: [
                        Expr.Literal tag, Expr.Literal constant, Expr.Variable same]
                    }]
                } && same.Name == state.Name
                && MatchesVariables(process.Arguments, [.. fields, from, state]) && TryResolveOrdinaryCallTarget(process, out _)
                && TryResolveOrdinaryCallTarget(after, out _))
            {
                block.Emit = () =>
                {
                    owner.EmitTupleCheck(1, 2, failure);
                    EmitFrameAllocation(7, 1);
                    SaveOutgoingX(2, 0);
                    owner.EmitTuplePart(1, 0, 3);
                    owner.MoveRegister(
                        XRegisterTag,
                        5,
                        XRegisterTag,
                        1
                    );
                    owner.MoveToX0(XRegisterTag, 4);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        4
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        6,
                        XRegisterTag,
                        2
                    );
                    var at = EmitBranchCall(process, location);
                    EmitBranchCall(after, at);
                    EmitOwnedRecordHeap(4, 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(tag.Value);
                    owner.LiteralOperand(constant.Value);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                };

                return true;
            }

            if (fields.Length != 1 || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable value, Value: Expr.Case
                        {
                            Value: Expr.Variable subject, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal key], Body: Expr.Literal { Value: Atom replacement } },
                            {
                                Guard: Expr.Call { Function: AutoImportNames.IsPid } guard, Patterns: [Erlang.Pattern.Variable test],
                                Body: Expr.Variable kept
                            }]
                        } choice
                    }, var result]
                }
                || !IndependentVariables(
                    [from],
                    fields[0],
                    state,
                    value,
                    test
                ) || !DistinctBindings(
                    fields[0],
                    state,
                    value,
                    test
                )
                || subject.Name != fields[0].Name || test.Name != kept.Name || !MatchesVariables(guard.Arguments, test)
                || !owner.ResolvesErlangBif(guard)
                || PlanRecordReply(
                    flow,
                    result,
                    state,
                    new Dictionary<string, ReplyValue>(StringComparer.Ordinal)
                    { [value.Name] = new(XRegisterTag, 0, AtomTypeBits | PidTypeBits) }
                ) is not { } finish)
            {
                return false;
            }

            var invalid = new CursorBlock(() =>
            {
                if (CaseSourceLocation(choice) is { } source)
                {
                    owner.EmitLine(source);
                }
                owner.Op(CaseEnd, XRegisterTag, 4);
            })
            { Incoming = true };
            flow.Fail(invalid);
            var alternate = new CursorBlock(() =>
            {
                owner.Op(IsPid, LabelTag, invalid.Label);
                owner.Operand(XRegisterTag, 4);
                owner.MoveToX0(XRegisterTag, 4);
            })
            { Incoming = true };
            var joined = new CursorBlock(finish) { Incoming = true };
            block.Emit = () =>
            {
                owner.EmitTupleCheck(1, 2, failure);
                owner.Op(ExactEqualTest, LabelTag, alternate.Label);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(key.Value);
                owner.EmitConstant(replacement, 0);
                JumpTo(joined.Label);
            };
            flow.Place(alternate);
            flow.Place(joined);

            return true;
        }

        private bool PlanExpandedReply(
            CursorFlow flow,
            CursorBlock block,
            Clause row,
            int failure
        )
        {
            if (row.Patterns[0] is not Erlang.Pattern.Tuple request || row.Patterns[2] is not Erlang.Pattern.Variable state
                || IsWildcard(state) || !IndependentVariables(request.Items.Skip(1), state) || request.Items.Skip(1).Any(IsWildcard))
            {
                return false;
            }

            var fields = request.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (row.Patterns[1] is Erlang.Pattern.Tuple)
            {
                return PlanReplyProjection(
                    flow,
                    block,
                    row,
                    fields,
                    state,
                    failure
                );
            }
            if (row.Patterns[1] is not Erlang.Pattern.Variable ignored || !IndependentVariables([ignored], [state, .. fields]))
            {
                return false;
            }
            if (row.Body is Expr.Tuple { Items: [Expr.Literal tag, Expr.Literal result, Expr.Call call] }
                && MatchesVariables(call.Arguments, [.. fields, state]) && TryResolveOrdinaryCallTarget(call, out _))
            {
                block.Emit = () =>
                {
                    EmitFrameAllocation(fields.Length + 4, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        fields.Length
                    );
                    for (int i = 0; i < fields.Length; ++i)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            i + 4,
                            XRegisterTag,
                            i
                        );
                    }
                    EmitBranchCall(call, location);
                    EmitOwnedRecordHeap(4, 1);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(tag.Value);
                    owner.LiteralOperand(result.Value);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(0);
                };

                return true;
            }
            if (row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable local, Value: Expr.Call
                        {
                            Arguments: [Expr.Literal key, Expr.Variable source]
                        } fetch
                    }, var body]
                }
                || !DistinctBindings([state, local, .. fields]) || !IndependentVariables([ignored], local)
                || !TryResolveOrdinaryCallTarget(fetch, out var module) || source.Name != fields[0].Name)
            {
                return false;
            }

            var registers = fields.Select((field, index) => (field.Name, Index: index))
                .ToDictionary(pair => pair.Name, pair => new ReplyValue(YRegisterTag, pair.Index), StringComparer.Ordinal);
            int type = module == ErlangModuleNames.Module && fetch.Function == AutoImportNames.Monitor ? ReferenceTypeBits : 0;
            registers.Add(local.Name, new(XRegisterTag, 0, type));
            if (PlanRecordReply(
                flow,
                body,
                state,
                registers,
                fields.Length + 1,
                fields.Length
            ) is not { } reply)
            {
                return false;
            }
            block.Emit = () =>
            {
                EmitFrameAllocation(fields.Length + 4, fields.Length + 1);
                for (int i = 0; i < fields.Length; ++i)
                {
                    SaveOutgoingX(4 + i, i);
                }
                SaveOutgoingX(2, fields.Length);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(key.Value, 0);
                EmitBranchCall(fetch, location);
                reply();
            };

            return true;
        }

        private bool TryEmitGroupedReplies(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 3)
            {
                return false;
            }
            var groups = new SortedDictionary<int, SortedDictionary<Atom, Clause>>();
            foreach (var row in function.Clauses)
            {
                int width = 0;
                if (row.Guard is not null)
                {
                    return false;
                }
                var selector = row.Patterns[0];
                if (selector is Erlang.Pattern.Tuple tuple)
                {
                    width = tuple.Items.Count;
                    if (width < 2 || width > 4)
                    {
                        return false;
                    }
                    selector = tuple.Items[0];
                }
                if (!groups.TryGetValue(width, out var group))
                {
                    group = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(width, group);
                }
                if (selector is not Erlang.Pattern.Literal { Value: Atom key } || !group.TryAdd(key, row))
                {
                    return false;
                }
            }
            if (!groups.ContainsKey(0) || groups.Count < 3 || groups.Values.Any(group => group.Count < 2))
            {
                return false;
            }

            var flow = new CursorFlow();
            var targets = groups.Keys.ToDictionary(width => width, _ => new CursorBlock { Incoming = true });
            flow.Place(new(() => owner.EmitTupleArityDispatch(failure,
                groups.Keys.Skip(1).Select(width => (width, targets[width].Label)).ToArray(), typeFailure: targets[0].Label)));
            foreach (var (width, rows) in groups.Reverse())
            {
                var table = rows.Keys.ToDictionary(key => key, _ => new CursorBlock { Incoming = true });
                var entry = targets[width];
                entry.Emit = () =>
                {
                    for (int i = 0; i < width; ++i)
                    {
                        owner.EmitTuplePart(0, i, i + 3);
                    }
                    owner.EmitMembershipSelect(width == 0 ? 0 : 3, failure,
                        rows.Keys.Select(key => ((Term)key, table[key].Label)));
                };
                flow.Place(entry);
                foreach (var (key, row) in rows.Reverse())
                {
                    var block = table[key];
                    flow.Place(block);
                    if (!(width == 0 ? PlanScalarReply(
                        flow,
                        block,
                        row,
                        failure
                    ) : PlanExpandedReply(
                        flow,
                        block,
                        row,
                        failure
                    )))
                    {
                        return false;
                    }
                }
            }

            return flow.Write(this);
        }
    }
}
