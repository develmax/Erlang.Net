using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool PlanProtectedAction(
            CursorFlow flow,
            CursorBlock entry,
            ActionProjection plan,
            Expr body,
            CursorBlock miss,
            CursorBlock retry,
            bool proven
        )
        {
            var fields = plan.State.Members;
            var origin = plan.OriginFields;
            if (plan.Context.Alias is not null || fields[2].Shape is not Erlang.Pattern.Variable settings
                || fields[4].Shape is not MapPattern
                {
                    Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable receiver }]
                }
                || plan.Options.Members is not [
                { Shape: Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Literal sentinel] } } mode,
                { Shape: Erlang.Pattern.Variable table } config
                ]
                || body is not Expr.Try
                {
                    After: null, Body: Expr.Call read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable incoming]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call prepare },
                            Expr.Match { Pattern: Erlang.Pattern.Variable chosen, Value: Expr.Call choose },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable greeting, Value: Expr.Call
                                {
                                    Arguments: [_, _, _, _, Expr.RecordAccess { Value: Expr.Variable selected } member,
                                    Expr.Variable argument, var x, var y, var lookup, _, _]
                                } make
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable updated, Erlang.Pattern.Variable actions] },
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable output, Expr.RecordUpdate
                                    {
                                        Fields: [
                                    var edit, { Value: Expr.Variable value } install
                                ]
                                    } changed]
                                } send
                            } split,
                            Expr.Call finish
                        ]
                        }
                    }],
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable reason, Erlang.Pattern.Variable stack] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Block { Body: Expr.Sequence { Items: [var setting, var effect] } },
                            Expr.Tuple { Items: [var status, var detail, Expr.Variable retained] }
                        ]
                            }
                        }]
                } attempt
                || !MatchesVariables(read.Arguments, receiver) || !BindActionCall(ref read)
                || !ReadActionPreparation(
                    plan,
                    settings,
                    token,
                    ref prepare,
                    ref choose
                )
                || !MatchesVariables(
                    make.Arguments.Take(4).ToArray(),
                    origin[0],
                    origin[1],
                    plan.Store,
                    settings
                )
                || selected.Name != chosen.Name || argument.Name != plan.Mode.Name
                || !TryFoldSourceConstant(x, out var first) || !TryFoldSourceConstant(y, out var second)
                || !MatchesVariables(make.Arguments.Skip(9).ToArray(), origin[2], origin[5])
                || ActionDefault(lookup, table) is not { } get || !BindActionCall(ref make)
                || output.Name != greeting.Name || value.Name != chosen.Name || !plan.State.Matches(changed)
                || ReadActionMap(edit.Value, plan.Store, incoming.Name) is not { } write
                || !BindActionCall(ref send) || ReadActionContinuation(finish, updated, actions) is not { } next
                || !IsWildcard(ignored) || !TryFoldSourceConstant(status, out var stop) || !TryFoldSourceConstant(detail, out var error)
                || retained.Name != plan.Name.Name)
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var trace = new TraceFrameLayout(
                9,
                10,
                12,
                Enumerable.Range(1, 8).ToArray(),
                new CursorBlock { Incoming = true },
                new CursorBlock { Incoming = true },
                new CursorBlock { Incoming = true }
            );
            if (!BindOnce(
                names,
                [.. origin, plan.Name, plan.Ticket, plan.Store, plan.Mode,
                (Erlang.Pattern.Variable)plan.Context.Members[0].Shape, settings, receiver, table, reason, stack,
                incoming, token, chosen, greeting, updated, actions]
            )
                || ReadConditionalTraceEffect(
                    setting,
                    effect,
                    reason,
                    stack,
                    names,
                    trace
                ) is not { } diagnostic)
            {
                return false;
            }

            var mismatch = ActionFailure(flow, split);
            var invalidMember = DeferredBadRecord(
                flow,
                member,
                XRegisterTag,
                0
            );
            var invalidResult = ActionFailure(
                flow,
                0,
                attempt.SourceLine,
                attempt.PreprocessorFile,
                TryCaseEnd
            );
            var absent = new CursorBlock(() => owner.EmitConstant(get.Fallback, 8)) { Incoming = true };
            var ready = new CursorBlock { Incoming = true };
            var invalidStored = new CursorBlock(() =>
            {
                EmitBadMapTuple(10, YRegisterTag);
                owner.EmitLine(new(write.Change.FailureSourceFile ?? location.File, write.Change.FailureSourceLine));
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 13);
            })
            {
                Incoming = true
            };
            var invalidTable = new CursorBlock(() => EmitDefaultMapError(YRegisterTag, 2, 13)) { Incoming = true };
            var caught = new CursorBlock { Incoming = true };
            entry.Emit = () =>
            {
                EmitSharedActionFields(plan, miss.Label, proven);
                plan.Context.Check(this, 8, retry.Label);
                plan.Options.Check(this, 10, miss.Label);
                owner.EmitTuplePart(10, mode.Index, 12);
                owner.EmitTuplePart(10, config.Index, 13);
                owner.EmitTupleCheck(12, 2, retry.Label);
                owner.EmitTuplePart(12, 0, 14);
                owner.EmitTuplePart(12, 1, 12);
                owner.Op(ExactEqualTest, LabelTag, retry.Label);
                owner.Operand(XRegisterTag, 12);
                owner.LiteralOperand(sentinel.Value);
                owner.EmitTuplePart(2, fields[4].Index, 12);
                EmitMapTest(12, retry.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    12,
                    retry.Label,
                    (key, XRegisterTag, 12)
                );
                int[] saved = [14, 13, 4, 5, 6, 7, 3, 8, 9, 11, 2];
                EmitFrameAllocation(15, saved.Length + 2);
                EmitFrameInitialization(0, 1);
                for (int index = 0; index < saved.Length; index++)
                {
                    SaveOutgoingX(saved[index], index + 1);
                }

                // Only the acquisition belongs to try. A mismatch in the of
                // pattern must reach try_case_end, never the catch callback.
                owner.Op(TryEnter, YRegisterTag, 12);
                owner.Operand(LabelTag, caught.Label);
                owner.MoveToX0(XRegisterTag, 12);
                var at = EmitBranchCall(read, location);
                SaveOutgoingX(0, 0);
                owner.Op(TryEnd, YRegisterTag, 12);
                EmitDetailRecordTest(
                    0,
                    2,
                    accepted,
                    invalidResult.Label
                );
                EmitActionPreparation(
                    plan,
                    prepare,
                    choose,
                    at
                );
                SaveOutgoingX(0, 12);
                EmitDetailRecordTest(
                    0,
                    member.Arity,
                    Term.A(member.Name),
                    invalidMember.Label
                );
                owner.Op(IsMap, LabelTag, invalidTable.Label);
                owner.Operand(YRegisterTag, 2);
                EmitKnownMapFields(
                    YRegisterTag,
                    2,
                    absent.Label,
                    (get.Key, XRegisterTag, 8)
                );
                JumpTo(ready.Label);
            };
            ready.Emit = () =>
            {
                owner.EmitTuplePart(0, member.Index, 4);
                ReloadOutgoingY(1, 5);
                owner.EmitConstant(first, 6);
                ReloadOutgoingY(9, 3);
                owner.EmitConstant(second, 7);
                ReloadOutgoingY(4, 1);
                ReloadOutgoingY(5, 9);
                ReloadOutgoingY(6, 10);
                ReloadOutgoingY(10, 2);
                ReloadOutgoingY(3, 0);
                owner.EmitSlotKills([1, 2, 3, 4, 5, 6, 9]);
                var at = EmitBranchCall(make, CallLocation(choose, location));
                owner.Op(IsMap, LabelTag, invalidStored.Label);
                owner.Operand(YRegisterTag, 10);
                owner.EmitTuplePart(
                    0,
                    1,
                    1,
                    YRegisterTag
                );
                EmitMapInstruction(
                    false,
                    0,
                    10,
                    2,
                    1,
                    1,
                    sourceTag: YRegisterTag
                );
                owner.LiteralOperand(write.Key);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(changed.Arity + 1, 2);
                EmitActionColumns(
                    changed,
                    YRegisterTag,
                    11,
                    1,
                    (edit.Index, XRegisterTag, 1, MapTypeBits),
                    (install.Index, YRegisterTag, 12, TupleTypeBits)
                );
                EmitRangeTrim(13, 0);
                at = EmitBranchCall(send, at);
                EmitActionContinuation(mismatch, next, at);
            };
            caught.Emit = () =>
            {
                owner.Op(TryCase, YRegisterTag, 12);
                SaveOutgoingX(1, trace.Reason);
                owner.MoveToX0(XRegisterTag, 2);
                owner.instructions.WriteByte(BuildStacktrace);
                SaveOutgoingX(0, trace.Stack);
                diagnostic();
            };
            trace.Done.Emit = () =>
            {
                EmitOwnedRecordHeap(4, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(stop);
                owner.LiteralOperand(error);
                owner.Operand(YRegisterTag, 11);
                owner.EmitFrameReturn(13);
            };
            foreach (var block in new[] { absent, ready, invalidStored, invalidTable, caught, trace.Keep, trace.Ready, trace.Done })
            {
                flow.Place(block);
            }

            return true;
        }
    }
}
