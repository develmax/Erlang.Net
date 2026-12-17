using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool PlanMatchedAction(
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
            var names = plan.OriginFields;
            if (plan.Context.Alias is not { } context || fields[2].Shape is not AliasPattern alias
                || !TryReadPatternAlias(alias, out var settings, out var configured)
                || configured is not MapPattern
                {
                    Fields: [{ Key: Expr.Literal { Value: Atom settingKey }, Value: Erlang.Pattern.Variable versions }]
                }
                || plan.Options.Members is not [{ Shape: Erlang.Pattern.Tuple { Items: [_, var ignored] } } mode] || !IsWildcard(ignored)
                || fields[4].Shape is not Erlang.Pattern.Variable aux
                || body is not Expr.Sequence
                {
                    Items: [
                    var required,
                    Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call prepare },
                    Expr.Match { Pattern: Erlang.Pattern.Variable chosen, Value: Expr.Call choose },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable greeting, Value: Expr.Call
                        {
                            Arguments: [_, _, _, _, _, Expr.RecordAccess { Value: Expr.Variable selected } member,
                            Expr.Variable argument, var extra]
                        } make
                    },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable version,
                        Value: Expr.RecordAccess { Value: Expr.Variable candidate } accessed
                    },
                    Expr.Match { Pattern: Erlang.Pattern.Variable negotiated, Value: Expr.Call negotiate },
                    Expr.Match { Pattern: Erlang.Pattern.Variable fresh, Value: Expr.Call acquire },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable partial, Erlang.Pattern.Variable actions] },
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Variable output, Expr.RecordUpdate
                            {
                                Fields: [
                                { Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable resolved } set] } patch } update
                        ]
                            } changed]
                        } send
                    } split,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable final, Value: Expr.RecordUpdate
                        {
                            Fields: [
                            {
                                Value: Expr.Map
                                {
                                    Base: Expr.Variable map, Fields: [
                                        { Exact: false, Key: var k, Value: Expr.Call compute }
                            ]
                                }
                            } assign,
                            { Value: Expr.Variable session } install
                        ]
                        } replace
                    },
                    Expr.Call finish
                ]
                } || ReadActionMapMatch(required, aux) is not { } secret
                || !DistinctBindings([.. names, plan.Name, plan.Ticket, plan.Store, plan.Mode, context,
                    (Erlang.Pattern.Variable)plan.Context.Members[0].Shape, settings, versions, aux, secret.Variable,
                    token, chosen, greeting, version, negotiated, fresh, partial, actions, final])
                || !ReadActionPreparation(
                    plan,
                    settings,
                    token,
                    ref prepare,
                    ref choose
                )
                || !MatchesVariables(
                    make.Arguments.Take(5).ToArray(),
                    names[1],
                    names[2],
                    secret.Variable,
                    plan.Store,
                    settings
                )
                || selected.Name != chosen.Name || argument.Name != plan.Mode.Name || !TryFoldSourceConstant(extra, out var constant)
                || candidate.Name != greeting.Name || !MatchesVariables(negotiate.Arguments, version, versions)
                || !MatchesVariables(acquire.Arguments, plan.Name) || output.Name != greeting.Name
                || !plan.State.Matches(changed, fresh) || !plan.Context.Matches(patch) || resolved.Name != negotiated.Name
                || !plan.State.Matches(replace, partial) || map.Name != aux.Name || !TryFoldSourceConstant(k, out var key)
                || !MatchesVariables(compute.Arguments, names[0]) || session.Name != chosen.Name
                || !BindActionCall(ref make) || !BindActionCall(ref negotiate) || !BindActionCall(ref acquire)
                || !BindActionCall(ref send) || !BindActionCall(ref compute)
                || ReadActionContinuation(finish, final, actions) is not { } next)
            {
                return false;
            }

            var invalidResult = ActionFailure(flow, replace, 1);
            var mismatch = ActionFailure(flow, split);
            var invalidSource = ActionFailure(flow, changed, 0);
            var invalidVersion = DeferredBadRecord(
                flow,
                accessed,
                XRegisterTag,
                0
            );
            var invalidMember = DeferredBadRecord(
                flow,
                member,
                XRegisterTag,
                0
            );
            var invalidMap = ActionFailure(
                flow,
                9,
                secret.Match.SourceLine,
                secret.Match.PreprocessorFile,
                BadMatch
            );
            entry.Emit = () =>
            {
                EmitSharedActionFields(plan, miss.Label, proven);
                plan.Context.Check(this, 6, retry.Label);
                EmitMapTest(7, retry.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    7,
                    retry.Label,
                    (settingKey, XRegisterTag, 11)
                );
                plan.Options.Check(this, 8, miss.Label);
                owner.EmitTuplePart(8, mode.Index, 12);
                owner.EmitTupleCheck(12, 2, retry.Label);
                EmitMapTest(9, invalidMap.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    9,
                    invalidMap.Label,
                    (secret.Key, XRegisterTag, 0)
                );

                // Keep the environment until the deferred projection after
                // the pair call. The first result slot is shared with the
                // value later used in the final update.
                int[] saved = [0, 12, 11, 4, 5, 3, 6, 7, 9, 10, 2];
                EmitFrameAllocation(13, saved.Length + 1);
                EmitFrameInitialization(0, 1);
                for (int index = 0; index < saved.Length; index++)
                {
                    SaveOutgoingX(saved[index], index + 1);
                }

                var at = EmitActionPreparation(
                    plan,
                    prepare,
                    choose,
                    location
                );
                SaveOutgoingX(0, 0);
                EmitDetailRecordTest(
                    0,
                    member.Arity,
                    Term.A(member.Name),
                    invalidMember.Label
                );
                owner.EmitTuplePart(0, member.Index, 5);
                owner.EmitTuplePart(
                    2,
                    0,
                    6,
                    YRegisterTag
                );
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(5, 1);
                ReloadOutgoingY(8, 4);
                ReloadOutgoingY(10, 3);
                owner.EmitConstant(constant, 7);
                ReloadOutgoingY(4, 0);
                owner.EmitSlotKills([1, 2, 4, 5, 8, 10]);
                at = EmitBranchCall(make, at);
                SaveOutgoingX(0, 10);
                EmitDetailRecordTest(
                    0,
                    accessed.Arity,
                    Term.A(accessed.Name),
                    invalidVersion.Label
                );
                owner.EmitTuplePart(0, accessed.Index, 0);
                ReloadOutgoingY(3, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    8
                );
                EmitRangeTrim(6, 6);
                at = EmitBranchCall(negotiate, at);
                owner.Op(Swap, YRegisterTag, 5);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(acquire, at);
                EmitOwnedRecordHeap(patch.Arity + 1, 1);
                EmitOwnedRecordUpdate(
                    patch.Arity,
                    YRegisterTag,
                    1,
                    1,
                    [(set.Index, YRegisterTag, 5, null)]
                );
                plan.State.Check(this, 0, invalidSource.Label);
                EmitOwnedRecordHeap(changed.Arity + 1, 2);
                EmitOwnedRecordUpdate(
                    changed.Arity,
                    XRegisterTag,
                    0,
                    1,
                    [(update.Index, XRegisterTag, 1, null)],
                    operandType: TupleTypeBits
                );
                ReloadOutgoingY(4, 0);
                owner.EmitSlotKills([1, 4, 5]);
                at = EmitBranchCall(send, at);
                SaveOutgoingX(0, 5);
                owner.EmitTupleCheck(0, 2, mismatch.Label);
                owner.EmitTuplePart(
                    0,
                    plan.Origin.Members[0].Index,
                    0,
                    YRegisterTag
                );
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(3, 3);
                at = EmitBranchCall(compute, at);
                EmitMapInstruction(
                    false,
                    0,
                    0,
                    1,
                    1,
                    sourceTag: YRegisterTag
                );
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTuplePart(
                    2,
                    0,
                    1,
                    YRegisterTag
                );
                plan.State.Check(this, 1, invalidResult.Label);
                EmitOwnedRecordHeap(replace.Arity + 1, 2);
                EmitActionColumns(
                    replace,
                    XRegisterTag,
                    1,
                    2,
                    (assign.Index, XRegisterTag, 0, MapTypeBits),
                    (install.Index, YRegisterTag, 1, TupleTypeBits)
                );
                owner.EmitTuplePart(
                    2,
                    1,
                    3,
                    YRegisterTag
                );
                owner.EmitConstant(next.Second, 1);
                owner.EmitConstant(next.First, 0);
                EmitRetiredBranch(next.Tail, 3, at);
            };

            return true;
        }
    }
}
