using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitObservedCalls(FunctionDefinition function, int fail)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts())
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitProbeReceive(function) || TryEmitReplyArms(function, fail),
                2 => TryEmitProbeReceive(function) || TryEmitLiteralListTable(function) || TryEmitForwardedSearch(function, fail),
                _ => false
            };
        }

        private bool TryEmitLiteralListTable(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable selector, Erlang.Pattern.Variable item],
                    Body: Expr.Case { Value: Expr.Variable selected, Clauses.Count: >= 2 } decision
                }]
                || !DistinctBindings(selector, item) || selector.Name != selected.Name)
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var clause in decision.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }],
                        Body: Expr.Call { Arguments: [Expr.Literal first, Expr.Literal second, Expr.List { Items: [Expr.Variable argument], Tail: null }] } call
                    }
                    || argument.Name != item.Name || rows.ContainsKey(key) || !TryResolveOrdinaryCallTarget(call, out _)
                        && !(call.Function == AutoImportNames.SpawnLink && owner.ResolvesErlangBif(call)))
                {
                    return false;
                }

                rows.Add(
                    key,
                    () =>
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 2);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 2);
                    owner.EmitConstant(second.Value, 1);
                    owner.EmitConstant(first.Value, 0);
                    EmitPreparedTail(call, location);
                }
                );
            }

            int invalid = Label();
            EmitOrderedKeyArms(0, rows, invalid);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }

        private void EmitOrderedKeyArms(int register, SortedDictionary<Atom, Action> rows, int failure)
        {
            if (rows.Count == 1)
            {
                owner.EmitAtomTest(register, rows.First().Key.Name, failure);
                rows.First().Value();

                return;
            }

            var labels = rows.Keys.Reverse().ToDictionary(key => key, _ => Label());
            EmitAtomMatrixSelection(register, failure, rows.Keys.Select(key => (key, labels[key])));
            foreach (var key in rows.Keys.Reverse())
            {
                Mark(labels[key]);
                rows[key]();
            }
        }

        private bool TryEmitForwardedSearch(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: Expr.Literal empty },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable key],
                    Body: Expr.Case
                    {
                        Value: Expr.Call test, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }], Body: Expr.Call { Module: null, DynamicRemote: false } next },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable found], Body: Expr.Variable returned }]
                    }
                }]
                || ReadClosedListPattern(nil) is not Nil || !DistinctBindings(
                    item,
                    rest,
                    key,
                    found
                )
                || found.Name != returned.Name || function.Name != next.Function || !MatchesVariables(next.Arguments, rest, key)
                || !MatchesVariables(test.Arguments, item, key) || !TryResolveOrdinaryCallTarget(test, out _))
            {
                return false;
            }

            int hit = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitBranchCall(test, location);
            owner.EmitAtomTest(0, miss.Name, hit);
            Load(1, 1);
            Load(0);
            EmitTailLocal(entries[(function.Name, 2)], 2, 2);
            Mark(hit);
            owner.EmitFrameReturn(2);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(empty.Value);

            return true;
        }

        private bool TryEmitProbeReceive(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable node, ..] parameters,
                    Body: Expr.Case
                    {
                        Value: Expr.Call probe, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Literal offline },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom active }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Call { Arguments: [Expr.Variable target, Expr.Literal enable] } start,
                            Expr.Call
                                {
                                    Arguments: [Expr.Tuple { Items: [Expr.Literal server, Expr.Variable host] },
                                Expr.Tuple { Items: [Expr.Literal request, Expr.Call { Function: AutoImportNames.Self, Arguments.Count: 0 } self, ..] } envelope]
                                } send,
                            Expr.Receive
                                {
                                    Timeout: null, After: null, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable same] }],
                                        Body: Expr.Literal lost
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom reply }, Erlang.Pattern.Variable result] }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [
                                        Expr.Call { Arguments: [Expr.Variable original, Expr.Literal disable] } stop, Expr.Variable value]
                                        }
                                    }]
                                }]
                            }
                        }]
                    } decision
                }]
                || !DistinctBindings(node, result) || !MatchesVariables(probe.Arguments, node)
                || envelope.Items.Count != function.Arity + 1 || absent.Equals(active) || failure.Equals(reply)
                || target.Name != node.Name || host.Name != node.Name || same.Name != node.Name || original.Name != node.Name
                || value.Name != result.Name || !owner.ResolvesErlangBif(self) || !TryResolveOrdinaryCallTarget(probe, out _)
                || !TryResolveOrdinaryCallTarget(send, out _) || !CanInvoke(start) || !CanInvoke(stop)
                || function.Arity == 2 && (parameters[1] is not Erlang.Pattern.Variable arg || !DistinctBindings(node, arg, result)
                    || envelope.Items[2] is not Expr.Variable forwarded || forwarded.Name != arg.Name))
            {
                return false;
            }

            int offlineLabel = Label();
            int invalid = Label();
            int listen = Label();
            int scan = Label();
            int skip = Label();
            int wait = Label();
            EmitFrameAllocation(function.Arity, 2);
            if (function.Arity == 2)
            {
                SaveOutgoingX(1, 0);
            }
            else
            {
                EmitFrameInitialization(0, 1);
            }

            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(probe, location);
            EmitAtomMatrixSelection(0, invalid, new[] { (absent, offlineLabel), (active, listen) }
                .OrderBy(row => row.Item1, Comparer<Atom>.Create(CompareAtoms)));
            Mark(listen);
            owner.EmitConstant(enable.Value, 1);
            Load(1);
            at = EmitBranchCall(start, at);
            EmitOwnedRecordHeap(4 + envelope.Items.Count, 0);
            EmitZeroGuardBif(AutoImportNames.Self, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(server.Value);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, envelope.Items.Count);
            owner.LiteralOperand(request.Value);
            owner.Operand(XRegisterTag, 0);
            if (function.Arity == 2)
            {
                owner.Operand(YRegisterTag, 0);
            }

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            if (function.Arity == 2)
            {
                EmitFrameInitialization(0, 1);
            }

            at = EmitBranchCall(send, at);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(0, 2, skip);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            var arms = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            arms.Add(
                failure,
                () =>
            {
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(lost.Value, 0);
                owner.EmitFrameReturn(2);
            }
            );
            arms.Add(
                reply,
                () =>
            {
                SaveOutgoingX(0, 0);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(disable.Value, 1);
                Load(1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                EmitBranchCall(stop, at);
                Load(0);
                owner.EmitFrameReturn(1);
            }
            );
            EmitOrderedKeyArms(1, arms, skip);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            Mark(offlineLabel);
            owner.EmitConstant(offline.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            bool CanInvoke(Expr.Call call) => TryResolveOrdinaryCallTarget(call, out _)
                || call.Function == AutoImportNames.MonitorNode && owner.ResolvesErlangBif(call);
        }

        private sealed record ProbeReply(
            Expr.Call Send,
            Term Server,
            Term Tag,
            Term? Constant,
            Atom? Wrapper
        );

        private sealed record ProbeRow(
            Expr.Call Probe,
            SortedDictionary<Atom, ProbeReply> Exceptions,
            ProbeReply Normal,
            int Slots,
            string Continuation
        );

        private ProbeRow? ReadProbeRow(Clause row, Erlang.Pattern.Variable[] fields)
        {
            if (row.Body is not Expr.Sequence { Items: [.., Expr.Call { DynamicRemote: false, Module: null, Arguments.Count: 0 } finish] } actions
                || !entries.ContainsKey((finish.Function, 0)))
            {
                return null;
            }

            var errors = new SortedDictionary<Atom, ProbeReply>(Comparer<Atom>.Create(CompareAtoms));
            Expr.Call probe;
            Erlang.Pattern.Variable result;
            Expr output;
            if (actions.Items is [Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call initial }, var direct, _])
            {
                probe = initial;
                result = bound;
                output = direct;
            }
            else if (actions.Items is [Expr.Case { Value: Expr.Call check, Clauses.Count: >= 2 } decision, _]
                && decision.Clauses[^1] is { Guard: null, Patterns: [Erlang.Pattern.Variable found], Body: var body })
            {
                probe = check;
                result = found;
                output = body;
                foreach (var branch in decision.Clauses.SkipLast(1))
                {
                    if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] }
                        || ReadReply(branch.Body, null) is not { } reply || !errors.TryAdd(key, reply))
                    {
                        return null;
                    }
                }
            }
            else
            {
                return null;
            }

            if (probe.Arguments.Count is < 1 or > 2 || probe.Arguments.Count >= fields.Length
                || !MatchesVariables(probe.Arguments, fields.Take(probe.Arguments.Count).ToArray())
                || !TryResolveOrdinaryCallTarget(probe, out _) || !DistinctBindings([.. fields, result])
                || ReadReply(output, result.Name) is not { } normal)
            {
                return null;
            }

            int slots = ((Expr.Tuple)normal.Send.Arguments[1]).Items.Count - 3;
            if (errors.Values.Any(reply => ((Expr.Tuple)reply.Send.Arguments[1]).Items.Count != slots + 3))
            {
                return null;
            }

            return new(
                probe,
                errors,
                normal,
                slots,
                finish.Function
            );

            ProbeReply? ReadReply(Expr expression, string? returned)
            {
                Atom? wrapper = null;
                Term? constant = null;
                if (expression is Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable binding,
                            Value: Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.Tuple contents] }
                        }, var tail]
                    })
                {
                    if (returned is not null || !DistinctBindings([.. fields, binding])
                        || contents.Items.Count != fields.Length - 2
                        || !MatchesVariables(contents.Items, fields[1..^1]))
                    {
                        return null;
                    }

                    wrapper = key;
                    returned = binding.Name;
                    expression = tail;
                }

                if (expression is not Expr.Call
                    {
                        Arguments: [Expr.Literal destination,
                    Expr.Tuple
                        {
                            Items: [Expr.Literal tag, var payload, .., Expr.Call { Function: AutoImportNames.Self, Arguments.Count: 0 } self,
                        Expr.Variable from]
                        } envelope]
                    } send
                    || from.Name != fields[^1].Name || !owner.ResolvesErlangBif(self) || !TryResolveOrdinaryCallTarget(send, out _))
                {
                    return null;
                }

                int slots = envelope.Items.Count - 3;
                if (slots > fields.Length || !MatchesVariables(envelope.Items.Skip(2).Take(slots - 1).ToArray(), fields[^slots..^1])
                    || wrapper is not null && slots != fields.Length - 1)
                {
                    return null;
                }

                if (returned is null)
                {
                    if (!AttributeLiteral.TryNormalizeConstant(payload, out constant))
                    {
                        return null;
                    }
                }
                else if (payload is not Expr.Variable name || name.Name != returned)
                {
                    return null;
                }

                return new(
                    send,
                    destination.Value,
                    tag.Value,
                    constant,
                    wrapper
                );
            }
        }

        private bool TryEmitReplyArms(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 2 || function.Clauses[0].Patterns is not [Erlang.Pattern.Tuple { Items.Count: >= 3 } first]
                || first.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var plans = new SortedDictionary<Atom, ProbeRow>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var clause in function.Clauses)
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple] } || tuple.Items.Count != first.Items.Count
                    || !HasTupleTag(tuple, out var key) || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                    || ReadProbeRow(clause, tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray()) is not { } row
                    || !plans.TryAdd(key, row))
                {
                    return false;
                }
            }

            EmitTupleArityGuard(0, first.Items.Count, failure);
            for (int index = 0; index < first.Items.Count; index++)
            {
                owner.EmitTuplePart(0, index, index + 1);
            }

            // A case with multiple result arms needs one join. Adjacent arms with
            // the same live frame and continuation can branch to the same block.
            var remaining = plans.Values.Where(row => row.Exceptions.Count > 0)
                .GroupBy(row => (row.Slots, row.Continuation)).ToDictionary(group => group.Key, group => group.Count());
            var joins = new Dictionary<(int, string), int>();
            var actions = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var (key, row) in plans)
            {
                actions.Add(key, () => EmitRow(row));
            }
            EmitOrderedKeyArms(1, actions, failure);

            return true;

            void EmitRow(ProbeRow row)
            {
                int continuation = owner.LocalCallTarget(row.Continuation, 0, entries[(row.Continuation, 0)]);
                int live = first.Items.Count + 1;
                EmitFrameAllocation(live, row.Slots);
                for (int slot = 0; slot < row.Slots; slot++)
                {
                    SaveOutgoingX(live - row.Slots + slot, slot);
                }
                for (int i = row.Probe.Arguments.Count - 1; i >= 0; i--)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 2,
                        XRegisterTag,
                        i
                    );
                }

                var at = EmitBranchCall(row.Probe, location);
                if (row.Exceptions.Count == 0)
                {
                    EmitProbeReply(
                        row.Normal,
                        row.Slots,
                        at,
                        trim: true
                    );
                    EmitTailLocal(continuation, 0, 0);

                    return;
                }

                var signature = (row.Slots, row.Continuation);
                int normal = Label();
                if (!joins.TryGetValue(signature, out int join))
                {
                    join = Label();
                    joins.Add(signature, join);
                }

                var alternatives = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
                foreach (var (key, response) in row.Exceptions)
                {
                    alternatives.Add(key, () =>
                    {
                        EmitProbeReply(
                            response,
                            row.Slots,
                            at,
                            trim: false
                        );
                        JumpTo(join);
                    });
                }

                EmitOrderedKeyArms(0, alternatives, normal);
                Mark(normal);
                EmitProbeReply(
                    row.Normal,
                    row.Slots,
                    at,
                    trim: false
                );
                if (--remaining[signature] == 0)
                {
                    Mark(join);
                    EmitTailLocal(continuation, 0, row.Slots);
                }
                else
                {
                    JumpTo(join);
                }
            }
        }

        private void EmitProbeReply(
            ProbeReply reply,
            int slots,
            BeamSourceLocation at,
            bool trim
        )
        {
            int arity = slots + 3;
            int self = reply.Constant is null ? 1 : 0;
            int extra = reply.Wrapper is null ? 0 : slots + 3;
            EmitOwnedRecordHeap(arity + 1 + extra, extra == 0 ? self : 0);
            if (reply.Wrapper is { } tag)
            {
                owner.EmitTupleHeader(XRegisterTag, slots - 1);
                for (int index = 0; index < slots - 1; index++)
                {
                    owner.Operand(YRegisterTag, index);
                }

                EmitWrappingPair(tag, 0);
            }

            EmitZeroGuardBif(AutoImportNames.Self, self);
            owner.EmitTupleHeader(XRegisterTag, arity, 1);
            owner.LiteralOperand(reply.Tag);
            if (reply.Constant is { } constant)
            {
                owner.LiteralOperand(constant);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            for (int index = 0; index < slots - 1; index++)
            {
                owner.Operand(YRegisterTag, index);
            }
            owner.Operand(XRegisterTag, self);
            owner.Operand(YRegisterTag, slots - 1);
            if (trim)
            {
                EmitRangeTrim(slots, 0);
            }
            else
            {
                EmitFrameInitialization(0, slots);
            }

            owner.EmitConstant(reply.Server, 0);
            EmitBranchCall(reply.Send, at);
        }
    }
}
