using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ActionProjection(
            ActionShape Message,
            ActionShape State,
            ActionShape Origin,
            ActionShape Context,
            ActionShape Options,
            Erlang.Pattern.Variable Name,
            Erlang.Pattern.Variable Ticket,
            Erlang.Pattern.Variable Store,
            Erlang.Pattern.Variable Mode,
            Erlang.Pattern.Variable[] OriginFields,
            bool RequiredMap
        );

        private bool PlanProjectedAction(
            CursorFlow flow,
            Clause[] rows,
            CursorBlock entry,
            CursorBlock miss,
            bool checkedTuple
        )
        {
            if (!owner.CoreMapCallsEnabled || rows is not [var high, var low]
                || ReadActionShape(high.Patterns[1]) is not { Alias: null, Members.Length: 0 } message
                || ReadActionShape(low.Patterns[1]) is not { Alias: null, Members.Length: 0 } otherMessage
                || message.Width != otherMessage.Width || !message.Tag.Equals(otherMessage.Tag)
                || ReadActionShape(high.Patterns[2]) is not
                {
                    Alias: { } state, Members: [var env, var context, var config, var options, var aux,
                    { Shape: Erlang.Pattern.Variable ticket }, { Shape: Erlang.Pattern.Variable store }]
                } record
                || ReadActionShape(env.Shape) is not { Alias: null } origin
                || origin.Members.Any(item => item.Shape is not Erlang.Pattern.Variable)
                || ReadActionShape(context.Shape) is not { Members: [{ Shape: Erlang.Pattern.Variable }] } concrete
                || ReadActionShape(options.Shape) is not
                {
                    Alias: null, Members: [{ Shape: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable mode, _] } } primary, ..]
                } flags
                || ReadActionShape(low.Patterns[2]) is not { Alias: { } other, Members: var alternate } fallback
                || !record.Tag.Equals(fallback.Tag) || record.Width != fallback.Width
                || alternate.Length is not (4 or 5) || env.Index != alternate[0].Index
                || config.Index != alternate[1].Index || options.Index != alternate[2].Index
                || alternate[1].Shape is not Erlang.Pattern.Variable settings
                || record.Members[^1].Index != alternate[^1].Index || alternate[^1].Shape is not Erlang.Pattern.Variable shared
                || ReadActionShape(alternate[0].Shape) is not { Alias: null } secondary
                || !origin.Tag.Equals(secondary.Tag) || origin.Width != secondary.Width
                || ReadActionShape(alternate[2].Shape) is not
                {
                    Alias: null, Members: [{ Shape: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable use, var ignored] } } pair,
                    { Shape: Erlang.Pattern.Variable defaultMap } optional]
                } alternateFlags
                || !IsWildcard(ignored) || !flags.Tag.Equals(alternateFlags.Tag) || flags.Width != alternateFlags.Width
                || primary.Index != pair.Index)
            {
                return false;
            }

            bool map = alternate.Length == 5;
            int count = map ? 2 : 4;
            if (origin.Members.Length != (map ? 5 : 6) || secondary.Members.Length != count
                || secondary.Members.Any(member => member.Shape is not Erlang.Pattern.Variable)
                || map && (aux.Index != alternate[3].Index || alternate[3].Shape is not Erlang.Pattern.Variable))
            {
                return false;
            }

            int[] columns = map ? [1, 2] : [0, 1, 2, 5];
            if (!columns.Select(index => origin.Members[index].Index).SequenceEqual(secondary.Members.Select(item => item.Index)))
            {
                return false;
            }

            var visible = secondary.Members.Select(item => (Erlang.Pattern.Variable)item.Shape).ToArray();
            var projection = new ActionProjection(
                message,
                record,
                origin,
                concrete,
                flags,
                state,
                ticket,
                store,
                mode,
                origin.Members.Select(item => (Erlang.Pattern.Variable)item.Shape).ToArray(),
                map
            );
            var retry = new CursorBlock { Incoming = true };
            if (map)
            {
                if (!PlanMatchedAction(
                    flow,
                    entry,
                    projection,
                    high.Body,
                    miss,
                    retry,
                    checkedTuple
                ))
                {
                    return false;
                }
            }
            else if (!PlanProtectedAction(
                flow,
                entry,
                projection,
                high.Body,
                miss,
                retry,
                checkedTuple
            ))
            {
                return false;
            }

            flow.Place(retry);
            if (low.Body is not Expr.Sequence
                {
                    Items: [..,
                Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call make },
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable updated, Erlang.Pattern.Variable actions] },
                        Value: Expr.Call send
                    } split,
                Expr.Call resume
            ]
                } sequence || sequence.Items.Count != (map ? 4 : 3)
                || !MatchesVariables(send.Arguments, value, other) || !BindActionCall(ref make) || !BindActionCall(ref send)
                || ReadActionContinuation(resume, updated, actions) is not { } next
                || !DistinctBindings([.. visible, other, settings, shared, use, defaultMap, value, updated, actions]))
            {
                return false;
            }

            var mismatch = ActionFailure(flow, split);
            var failure = new CursorBlock { Incoming = true };
            var ready = new CursorBlock { Incoming = true };
            var error = new CursorBlock(() => EmitDefaultMapError(XRegisterTag, map ? 1 : 0, null)) { Incoming = true };
            var args = make.Arguments;
            int lookup = map ? 7 : 8;
            if (args.Count != (map ? 8 : 11) || ActionDefault(args[lookup], defaultMap) is not { } read
                || !MatchesVariables(args.Take(2).ToArray(), visible[0], visible[1])
                || !MatchesVariables(args.Skip(map ? 3 : 2).Take(2).ToArray(), shared, settings)
                || !TryFoldSourceConstant(args[map ? 5 : 4], out var blank)
                || args[map ? 6 : 5] is not Expr.Variable option || option.Name != use.Name)
            {
                return false;
            }

            Action prefix;
            Action moves;
            if (map)
            {
                var input = (Erlang.Pattern.Variable)alternate[3].Shape;
                if (ReadActionMapMatch(sequence.Items[0], input) is not { } secret
                    || !DistinctBindings([.. visible, other, settings, shared, use, defaultMap, value, updated, actions, input, secret.Variable])
                    || args[2] is not Expr.Variable passed || secret.Variable.Name != passed.Name)
                {
                    return false;
                }

                var badMap = ActionFailure(
                    flow,
                    9,
                    secret.Match.SourceLine,
                    secret.Match.PreprocessorFile,
                    BadMatch
                );
                prefix = () =>
                {
                    EmitMapTest(9, badMap.Label);
                    EmitKnownMapFields(
                        XRegisterTag,
                        9,
                        badMap.Label,
                        (secret.Key, XRegisterTag, 0)
                    );
                };
                moves = () =>
                {
                    owner.EmitTuplePart(3, 0, 6);
                    MoveX(0, 2);
                    MoveX(10, 3);
                    MoveX(4, 0);
                    MoveX(7, 4);
                    MoveX(1, 7);
                    MoveX(5, 1);
                    owner.EmitConstant(blank, 5);
                };
            }
            else
            {
                if (!TryFoldSourceConstant(args[6], out var x) || !TryFoldSourceConstant(args[7], out var y)
                    || !MatchesVariables(args.Skip(9).ToArray(), visible[2], visible[3]))
                {
                    return false;
                }

                prefix = () => { };
                moves = () =>
                {
                    owner.EmitTuplePart(3, 0, 0);
                    MoveX(9, 3);
                    MoveX(11, 2);
                    MoveX(6, 9);
                    owner.EmitConstant(x, 6);
                    MoveX(5, 1);
                    MoveX(0, 5);
                    MoveX(7, 10);
                    owner.EmitConstant(y, 7);
                    MoveX(4, 0);
                    owner.EmitConstant(blank, 4);
                };
            }

            int flagReg = map ? 8 : 10;
            int inputReg = map ? 1 : 0;
            int resultReg = map ? 1 : 8;
            retry.Emit = () =>
            {
                alternateFlags.Check(this, flagReg, miss.Label);
                owner.EmitTuplePart(flagReg, pair.Index, 3);
                owner.EmitTupleCheck(3, 2, miss.Label);
                prefix();
                owner.EmitTuplePart(flagReg, optional.Index, inputReg);
                EmitMapTest(inputReg, error.Label);
                EmitFrameAllocation(map ? 11 : 12, 1);
                SaveOutgoingX(2, 0);
                EmitKnownMapFields(
                    XRegisterTag,
                    inputReg,
                    failure.Label,
                    (read.Key, XRegisterTag, resultReg)
                );
                JumpTo(ready.Label);
            };
            failure.Emit = () => owner.EmitConstant(read.Fallback, resultReg);
            ready.Emit = () =>
            {
                moves();
                var at = EmitBranchCall(make, location);
                ReloadOutgoingY(0, 1);
                EmitRangeTrim(1, 0);
                at = EmitBranchCall(send, at);
                EmitActionContinuation(mismatch, next, at);
            };
            flow.Place(failure);
            flow.Place(ready);
            flow.Place(error);

            return true;

            void MoveX(int from, int to) => owner.MoveRegister(
                XRegisterTag,
                from,
                XRegisterTag,
                to
            );
        }

        private static (Expr.Match Match, Erlang.Pattern.Variable Variable, Atom Key)? ReadActionMapMatch(Expr expression, Erlang.Pattern.Variable source) =>
            expression is Expr.Match
            {
                Pattern: MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable variable }] },
                Value: Expr.Variable input
            } match && input.Name == source.Name ? (match, variable, key) : null;

        private (Expr.Call Tail, Term First, Term Second)? ReadActionContinuation(Expr.Call call, Erlang.Pattern.Variable state, Erlang.Pattern.Variable actions) =>
            call.Arguments is [var a, var b, Expr.Variable value, Expr.Variable data]
            && state.Name == value.Name && actions.Name == data.Name && BindActionCall(ref call)
            && ReadCheckedEventConstant(a) is { } first && ReadCheckedEventConstant(b) is { } second ? (call, first, second) : null;

        private void EmitActionContinuation(CursorBlock invalid, (Expr.Call Tail, Term First, Term Second) next,
            BeamSourceLocation at)
        {
            owner.EmitTupleCheck(0, 2, invalid.Label);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitConstant(next.Second, 1);
            owner.EmitConstant(next.First, 0);
            EmitRetiredBranch(next.Tail, 0, at);
        }

        private void EmitSharedActionFields(ActionProjection plan, int miss, bool proven)
        {
            plan.Message.Check(
                this,
                1,
                miss,
                proven
            );
            plan.State.Check(this, 2, miss);
            var projected = plan.State.Members;
            owner.EmitTuplePart(2, projected[0].Index, 3);
            plan.Origin.Check(this, 3, miss);
            int register = 4;
            foreach (int index in plan.RequiredMap ? new[] { 1, 2 } : new[] { 0, 1, 2, 5 })
            {
                owner.EmitTuplePart(3, plan.Origin.Members[index].Index, register++);
            }
            foreach (int index in plan.RequiredMap ? new[] { 1, 2, 3, 4, 6 } : new[] { 1, 2, 3, 6 })
            {
                owner.EmitTuplePart(2, projected[index].Index, register++);
            }
        }

        private bool ReadActionPreparation(
            ActionProjection plan,
            Erlang.Pattern.Variable settings,
            Erlang.Pattern.Variable value,
            ref Expr.Call prepare,
            ref Expr.Call choose
        )
        {
            int offset = plan.RequiredMap ? 1 : 0;
            var names = plan.OriginFields;

            return MatchesVariables(prepare.Arguments, (Erlang.Pattern.Variable)plan.Context.Members[0].Shape)
                && choose.Arguments is [Expr.Tuple tuple, ..]
                && MatchesVariables(
                    tuple.Items,
                    names[offset],
                    names[offset + 1],
                    settings
                )
                && MatchesVariables(
                    choose.Arguments.Skip(1).ToArray(),
                    names[3],
                    names[4],
                    plan.Ticket,
                    value
                )
                && BindActionCall(ref prepare) && BindActionCall(ref choose);
        }

        private BeamSourceLocation EmitActionPreparation(
            ActionProjection plan,
            Expr.Call prepare,
            Expr.Call choose,
            BeamSourceLocation at
        )
        {
            int start = plan.RequiredMap ? 4 : 3;
            if (plan.RequiredMap)
            {
                owner.EmitTuplePart(6, plan.Context.Members[0].Index, 0);
            }
            else
            {
                owner.EmitTuplePart(
                    8,
                    plan.Context.Members[0].Index,
                    0,
                    YRegisterTag
                );
                owner.EmitSlotKills([8]);
            }
            at = EmitBranchCall(prepare, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(YRegisterTag, start);
            owner.Operand(YRegisterTag, start + 1);
            owner.Operand(YRegisterTag, plan.RequiredMap ? 8 : 9);
            int source = plan.RequiredMap ? 6 : 7;
            owner.EmitTuplePart(
                source,
                plan.Origin.Members[3].Index,
                2,
                YRegisterTag
            );
            owner.EmitTuplePart(
                source,
                plan.Origin.Members[4].Index,
                3,
                YRegisterTag
            );
            owner.EmitTuplePart(
                11,
                plan.State.Members[5].Index,
                4,
                YRegisterTag
            );
            for (int reg = 2; reg <= 4; reg++)
            {
                owner.Op(Swap, XRegisterTag, reg);
                owner.Operand(XRegisterTag, reg - 1);
            }

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 4);
            if (!plan.RequiredMap)
            {
                owner.EmitSlotKills([7]);
            }

            return EmitBranchCall(choose, at);
        }
    }
}
