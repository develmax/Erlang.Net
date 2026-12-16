using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMetadataDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Body: Expr.Case { Value: var fetch } decision } row]
                || ReadCursorMetadata(fetch) is not { } key || !HasUnconditionalParameters(row) || decision.Clauses.Count < 2
                || row.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable) || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }
            var arguments = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var actions = new Dictionary<Atom, Action>();
            foreach (var branch in decision.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom selector }] }
                    || actions.ContainsKey(selector))
                {
                    return false;
                }
                if (TryFoldSourceConstant(branch.Body, out var constant))
                {
                    actions.Add(selector, () => owner.EmitLiteralReturn(constant));
                }
                else if (branch.Body is Expr.Call call && MatchesVariables(call.Arguments, arguments)
                    && arguments.All(input => !IsWildcard(input)) && TryResolveOrdinaryCallTarget(call, out _))
                {
                    actions.Add(selector, () => EmitPreparedTail(call, location));
                }
                else
                {
                    return false;
                }
            }
            int input = arguments.Length;
            var order = actions.OrderByDescending(item => item.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(item => (item.Key, Emit: item.Value, Target: Label())).ToArray();
            int bad = Label();
            EmitCursorMetadata(key, input);
            owner.EmitMembershipSelect(input, bad, order.Reverse().Select(item => ((Term)item.Key, item.Target)));
            foreach (var item in order)
            {
                Mark(item.Target);
                item.Emit();
            }
            Mark(bad);
            if (CaseSourceLocation(decision) is { } source)
            {
                owner.EmitLine(source);
            }
            owner.Op(CaseEnd, XRegisterTag, input);

            return true;
        }

        private bool TryEmitTaggedReply(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Variable reference, Erlang.Pattern.Variable receiver]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable to,
                                        Right: Expr.Tuple { Items: [Expr.Literal eventName, Expr.Variable same, Expr.Variable value] }
                                    } send,
                                var result]
                                }
                            }]
                    }
                }]
                || !DistinctBindings(input, reference, receiver) || reference.Name != same.Name || receiver.Name != to.Name
                || input.Name != value.Name || !TryFoldSourceConstant(result, out var constant))
            {
                return false;
            }
            int loop = Label();
            int skip = Label();
            int wait = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                tag,
                3
            );
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, 1, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(eventName.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 2, 0);
            EmitRangeTrim(1, 0);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(constant, 0);
            owner.EmitFrameReturn(0);
            EmitWaitEdges(loop, skip, wait);

            return true;
        }

        private bool TryEmitBuiltStateReceive(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Literal first, Expr.Variable a, var seed]
                            } lookup
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: var built },
                        Expr.Call { Arguments: [Expr.Literal key, Expr.Call { Arguments: [Expr.Literal third, Expr.Variable c] } select] } store,
                        Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [var pattern],
                                Body: Expr.Sequence
                                {
                                    Items: [Expr.If
                                    {
                                        Clauses: [
                                        { Patterns: [], Guard: Expr.RecordAccess { Value: Expr.Variable subject } access, Body: Expr.Call { Arguments: [] } effect },
                                        { Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var ignore }]
                                    },
                                Expr.Variable result]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(input, bound, state) || a.Name != input.Name || c.Name != input.Name
                || subject.Name != state.Name || result.Name != state.Name || !TryFoldSourceConstant(seed, out var initial)
                || !TryFoldSourceConstant(ignore, out _) || ReadEventRecord(pattern) is not { Alias: null } eventRecord
                || new[] { input, state, bound }.Any(name => eventRecord.Fields.ContainsKey(name.Name))
                || ReadProviderTuple(built) is not { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple
                || tuple.Items.Count != access.Arity || tag.Name != access.Name
                || tuple.Items[access.Index] is not Expr.Call { Arguments: [Expr.Literal second, Expr.Variable b] } flag
                || b.Name != input.Name || new[] { lookup, select, store, effect, flag }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var operands = new List<Action>();
            for (int i = 0; i < tuple.Items.Count; ++i)
            {
                if (i == access.Index)
                {
                    operands.Add(() => owner.Operand(XRegisterTag, 0));
                }
                else if (tuple.Items[i] is Expr.Variable variable && variable.Name == bound.Name)
                {
                    operands.Add(() => owner.Operand(YRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(tuple.Items[i], out var literal))
                {
                    operands.Add(() => owner.LiteralOperand(literal));
                }
                else
                {
                    return false;
                }
            }
            int loop = Label();
            int done = Label();
            int skip = Label();
            int wait = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(initial, 2);
            owner.EmitConstant(first.Value, 0);
            var at = EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(second.Value, 0);
            at = EmitBranchCall(flag, at);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            owner.EmitTupleHeader(YRegisterTag, tuple.Items.Count, 0);
            foreach (var emit in operands)
            {
                emit();
            }
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            owner.EmitConstant(third.Value, 0);
            at = EmitBranchCall(select, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key.Value, 0);
            EmitBranchCall(store, at);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                eventRecord.Tag,
                eventRecord.Count
            );
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(
                0,
                access.Index,
                0,
                YRegisterTag
            );
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, done);
            EmitBranchCall(effect, location);
            Mark(done);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            EmitWaitEdges(loop, skip, wait);

            return true;
        }
    }
}
