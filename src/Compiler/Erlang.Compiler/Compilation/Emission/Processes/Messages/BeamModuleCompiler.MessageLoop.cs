using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedReceive(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (recursiveClosure is { SelfName: null, GuardFailure: null, CaptureCount: 2 }
                && function.Clauses is [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable captured, Erlang.Pattern.Variable packet],
                        Body: Expr.Call { Arguments: [Expr.Variable value, Expr.RecordAccess { Value: Expr.Variable source } field] } callback
                    }]
                && DistinctBindings(captured, packet) && captured.Name == source.Name && packet.Name == value.Name
                && TryResolveOrdinaryCallTarget(callback, out _)
                && parentFunction is
                {
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable argument], Body: Expr.Receive
                        {
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Variable eventName], Body: Expr.Sequence
                                {
                                    Items: [
                        Expr.Match
                                    {
                                        Value: Expr.Call
                                        {
                                            Arguments: [Expr.Fun
                                            {
                                                SelfName: null, Clauses: [
                                                    { Guard: null, Patterns.Count: 0, Body: Expr.Call original }]
                                            }]
                                        }
                                    }, ..]
                                }
                            }, ..]
                        }
                    }]
                } parent
                && argument.Name == captured.Name && eventName.Name == packet.Name
                && ReferenceEquals(original, callback) && HasProvenRecordInput(
                    parent,
                    0,
                    field.Name,
                    field.Arity
                ))
            {
                owner.EmitTuplePart(0, field.Index, 0);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitPreparedTail(callback, location);

                return true;
            }

            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state], Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable message],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.Call
                                {
                                    Function: AutoImportNames.Element, Arguments: [
                                    Expr.Literal { Value: Integer index }, Expr.Variable operand]
                                } element,
                                Right: Expr.Literal { Value: Atom header }
                            },
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable command, Value: Expr.Call
                                    {
                                        Arguments: [
                                    Expr.Fun
                                        {
                                            SelfName: null, Clauses: [
                                            {
                                                Guard: null, Patterns.Count: 0,
                                                Body: Expr.Call { Arguments: [Expr.Variable input, Expr.RecordAccess { Value: Expr.Variable data } access] } action
                                            }]
                                        } closure]
                                    } batch
                                },
                                Expr.Match { Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call step },
                                Expr.Call repeat]
                            }
                        }, ..]
                    } receive
                }]
                || !DistinctBindings(
                    state,
                    message,
                    command,
                    changed
                )
                || !owner.ResolvesErlangBif(element) || index.Value != 1
                || operand.Name != message.Name || input.Name != message.Name || data.Name != state.Name
                || !MatchesVariables(step.Arguments, command, state) || !Recurs(repeat, changed)
                || !TryResolveOrdinaryCallTarget(step, out _) || !TryResolveOrdinaryCallTarget(batch, out _)
                || !TryResolveOrdinaryCallTarget(action, out _)
                || !HasProvenRecordInput(
                    function,
                    0,
                    access.Name,
                    access.Arity
                ))
            {
                return false;
            }

            var rows = new List<(int Width, Atom Tag, Action<int> Emit)>();
            bool saveEnvelope = false;
            foreach (Clause row in receive.Clauses.Skip(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _, ..] } tuple] }
                    || tuple.Items.Count > 3 || rows.Any(known => known.Width == tuple.Items.Count && known.Tag.Name == tag.Name)
                    || ReadArm(tuple.Items, row.Body) is not { } emit)
                {
                    return false;
                }

                rows.Add((tuple.Items.Count, tag, emit));
            }

            if (!saveEnvelope || rows.Count(row => row.Width == 3) < 2 || rows.Count(row => row.Width == 2) < 2)
            {
                return false;
            }

            int scan = Label();
            int continuation = Label();
            var groups = rows.GroupBy(row => row.Width).OrderByDescending(group => group.Key)
                .Select(group => (Width: group.Key, Start: Label(), Cases: group
                    .OrderByDescending(row => row.Tag, Comparer<Atom>.Create(CompareAtoms))
                    .Select(row => (row.Tag, row.Emit, Target: Label())).ToArray())).ToArray();
            int skip = Label();
            int wait = Label();
            EmitBranchFrame(1, 1);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitElementInstruction(continuation);
            owner.LiteralOperand(index);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitAtomTest(1, header.Name, continuation);
            owner.EmitClosureAllocation(2, 1, 1);
            owner.instructions.WriteByte(RemoveMessage);
            var old = variables;
            var order = entryCaptureOrder;
            variables = new Dictionary<string, int>(StringComparer.Ordinal) { [state.Name] = 1 };
            entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal) { [state.Name] = 0, [message.Name] = 1 };
            EmitGeneralClosure(closure, heapChecked: true, x0Capture: message.Name);
            variables = old;
            entryCaptureOrder = order;
            EmitStep(step, repeat, EmitBranchCall(batch, location));
            Mark(continuation);
            owner.EmitTupleArityDispatch(skip, groups.Reverse().Select(group => (group.Width, group.Start)).ToArray());
            foreach (var group in groups)
            {
                Mark(group.Start);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, group.Width == 3 ? 2 : 0);
                owner.EmitMembershipSelect(1, skip, group.Cases.Reverse().Select(row => ((Term)row.Tag, row.Target)));
                foreach (var row in group.Cases)
                {
                    Mark(row.Target);
                    row.Emit(skip);
                }
            }
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            bool Recurs(Expr.Call call, Erlang.Pattern.Variable parameter) =>
                call.Module is null && !call.DynamicRemote && call.Function == function.Name
                && MatchesVariables(call.Arguments, parameter) && TryResolveOrdinaryCallTarget(call, out _);

            bool ReadField(Expr.RecordAccess field) => field.Name == access.Name && field.Arity == access.Arity
                && field.Value is Expr.Variable current && current.Name == state.Name;

            void EmitStep(Expr.Call transition, Expr.Call next, BeamSourceLocation previous)
            {
                ReloadOutgoingY(1, 1);
                EmitRangeTrim(2, 0);
                EmitBranchTail(next, 0, EmitBranchCall(transition, previous));
            }

            Action<int>? ReadArm(IReadOnlyList<Erlang.Pattern> patterns, Expr body)
            {
                if (patterns is [_, Erlang.Pattern.Variable payload]
                    && body is Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call transition }, Expr.Call next]
                    }
                    && DistinctBindings(state, payload, updated) && MatchesVariables(transition.Arguments, payload, state)
                    && Recurs(next, updated) && TryResolveOrdinaryCallTarget(transition, out _))
                {
                    return _ =>
                    {
                        owner.instructions.WriteByte(RemoveMessage);
                        EmitStep(transition, next, location);
                    };
                }
                if (patterns is [_, Erlang.Pattern.Literal selector]
                    && body is Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [Expr.RecordAccess target] } release,
                        Expr.Call { Arguments: [Expr.Literal reason] } stop]
                    }
                    && ReadField(target) && TryResolveOrdinaryCallTarget(release, out _) && TryResolveOrdinaryCallTarget(stop, out _, allowControlTransfer: true))
                {
                    return failure =>
                    {
                        owner.Op(ExactEqualTest, LabelTag, failure);
                        owner.Operand(XRegisterTag, 0);
                        owner.LiteralOperand(selector.Value);
                        owner.instructions.WriteByte(RemoveMessage);
                        owner.EmitTuplePart(
                            1,
                            target.Index,
                            0,
                            YRegisterTag
                        );
                        EmitRangeTrim(2, 0);
                        var at = EmitBranchCall(release, location);
                        owner.EmitConstant(reason.Value, 0);
                        EmitBranchTail(stop, 0, at);
                    };
                }
                if (patterns is [_, Erlang.Pattern.Literal key, Erlang.Pattern.Variable detail]
                    && body is Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable part, Value: Expr.Call { Arguments: [Expr.RecordAccess read] } project },
                        Expr.Call consume, Expr.Call loop]
                    }
                    && DistinctBindings(state, detail, part) && ReadField(read) && MatchesVariables(consume.Arguments, part, detail)
                    && Recurs(loop, state) && TryResolveOrdinaryCallTarget(project, out _) && TryResolveOrdinaryCallTarget(consume, out _))
                {
                    saveEnvelope = true;

                    return failure =>
                    {
                        owner.Op(ExactEqualTest, LabelTag, failure);
                        owner.Operand(XRegisterTag, 2);
                        owner.LiteralOperand(key.Value);
                        SaveOutgoingX(0, 0);
                        owner.instructions.WriteByte(RemoveMessage);
                        owner.EmitTuplePart(
                            1,
                            read.Index,
                            0,
                            YRegisterTag
                        );
                        var at = EmitBranchCall(project, location);
                        owner.EmitTuplePart(
                            0,
                            2,
                            1,
                            YRegisterTag
                        );
                        EmitRangeTrim(1, 1);
                        at = EmitBranchCall(consume, at);
                        ReloadOutgoingY(0, 0);
                        EmitBranchTail(loop, 1, at);
                    };
                }

                if (patterns.Count == 3 && IndependentVariables(patterns.Skip(1), state) && body is Expr.Call ignore && Recurs(ignore, state))
                {
                    return _ =>
                    {
                        owner.instructions.WriteByte(RemoveMessage);
                        ReloadOutgoingY(1, 0);
                        EmitBranchTail(ignore, 2, location);
                    };
                }

                return null;
            }
        }
    }
}
