using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StateRequest(
            Atom Tag,
            Expr.Call? Effect,
            Expr.Binary? Reply,
            Atom? Response,
            Expr.Call Loop
        );

        private (StateRequest Read, StateRequest[] Updates)? ReadStateReceive(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Receive { Timeout: null, After: null, Clauses: var rows }
                }]
                || !DistinctBindings(first, second) || rows.Count < 3)
            {
                return null;
            }

            StateRequest? read = null;
            var updates = new SortedDictionary<Atom, StateRequest>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in rows)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable sender, var command]
                        }]
                    } || !IndependentVariables([sender], first, second))
                {
                    return null;
                }

                if (command is Erlang.Pattern.Literal { Value: Atom simple } && read is null
                    && row.Body is Expr.Sequence { Items: [Expr.Binary message, Expr.Call resume] }
                    && Recur(resume, first, second) && Reply(message, sender, first) is { } response)
                {
                    read = new(
                        simple,
                        null,
                        message,
                        response,
                        resume
                    );
                    continue;
                }
                if (command is not Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Variable arg]
                    } || !DistinctBindings(first, second, arg)
                    || !IndependentVariables(
                        [sender],
                        first,
                        second,
                        arg
                    ) || updates.ContainsKey(tag))
                {
                    return null;
                }
                if (row.Body is Expr.Call replace && Recur(replace, arg, second))
                {
                    updates.Add(tag, new(
                        tag,
                        null,
                        null,
                        null,
                        replace
                    ));
                    continue;
                }
                if (row.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call apply }, .., Expr.Call next] body
                    }
                    || !DistinctBindings(
                        first,
                        second,
                        arg,
                        value
                    ) || value.Name == sender.Name
                    || !MatchesVariables(apply.Arguments, second, arg) || !TryResolveOrdinaryCallTarget(apply, out _))
                {
                    return null;
                }
                if (body is [_, Expr.Binary send, _] && Reply(send, sender, value) is { } tagName && Recur(next, first, second))
                {
                    updates.Add(tag, new(
                        tag,
                        apply,
                        send,
                        tagName,
                        next
                    ));
                }
                else if (body.Count == 2 && Recur(next, first, value))
                {
                    updates.Add(tag, new(
                        tag,
                        apply,
                        null,
                        null,
                        next
                    ));
                }
                else
                {
                    return null;
                }
            }

            return read is not null && updates.Values.Any(entry => entry.Reply is not null)
                ? (read, updates.Values.Reverse().ToArray()) : null;

            static Atom? Reply(Expr.Binary call, Erlang.Pattern.Variable sender, Erlang.Pattern.Variable value) =>
                call is
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable target,
                    Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Variable result] }
                }
                    && !IsWildcard(sender) && target.Name == sender.Name && result.Name == value.Name ? label : null;

            bool Recur(Expr.Call call, params Erlang.Pattern.Variable[] arguments) =>
                call is { Module: null, DynamicRemote: false } && call.Function == function.Name && MatchesVariables(call.Arguments, arguments);
        }

        private bool TryEmitStateReceive(FunctionDefinition function)
        {
            if (recursiveClosure is not null || ReadStateReceive(function) is not { } plan)
            {
                return false;
            }

            int scan = Label();
            var entriesByTag = plan.Updates.Select(arm => (Arm: arm, Index: Label())).ToArray();
            int read = Label();
            int skip = Label();
            int wait = Label();
            EmitBranchFrame(2, 1);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleCheck(0, 2, skip);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(IsTuple, LabelTag, read);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitMembershipSelect(2, skip, entriesByTag.Reverse().Select(pair => ((Term)pair.Arm.Tag, pair.Index)));
            foreach (var (arm, index) in entriesByTag)
            {
                Mark(index);
                if (arm.Effect is null)
                {
                    owner.instructions.WriteByte(RemoveMessage);
                    ReloadOutgoingY(1, 1);
                    EmitBranchTail(arm.Loop, 3, location);
                    continue;
                }

                if (arm.Reply is not null)
                {
                    SaveOutgoingX(1, 0);
                }
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.instructions.WriteByte(RemoveMessage);
                ReloadOutgoingY(1, 0);
                if (arm.Reply is null)
                {
                    EmitRangeTrim(2, 1);
                    var at = EmitBranchCall(arm.Effect, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    EmitBranchTail(arm.Loop, 1, at);
                }
                else
                {
                    var at = EmitBranchCall(arm.Effect, location);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(arm.Response!);
                    owner.Operand(XRegisterTag, 0);
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 2);
                    Respond(arm, 2, at);
                }
            }
            Mark(read);
            owner.EmitAtomTest(0, plan.Read.Tag.Name, skip);
            EmitOwnedRecordHeap(3, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(plan.Read.Response!);
            owner.Operand(YRegisterTag, 2);
            Respond(plan.Read, 3, location);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            void Respond(StateRequest arm, int frame, BeamSourceLocation at)
            {
                owner.EmitArithmeticLine(arm.Reply!.SourceLine, ref at);
                owner.instructions.WriteByte(Send);
                ReloadOutgoingY(frame - 2, 1);
                ReloadOutgoingY(frame - 1, 0);
                EmitBranchTail(arm.Loop, frame, at);
            }
        }
    }
}
