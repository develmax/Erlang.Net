using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecordSetup(
            string Name,
            string Extra,
            string Type,
            string Path,
            string Flag,
            string Mode,
            HashSet<string> Bound
        )
        {
            internal bool Fresh(Erlang.Pattern.Variable variable) => variable.Name != VariableScopeNames.Wildcard && !Bound.Contains(variable.Name);
        }

        private sealed record RecordCreation(
            Expr.Call Start,
            Term Suffix,
            Expr.Call? Save,
            Atom Outer,
            Atom Inner,
            Term? DefaultPath,
            Term? DefaultFlag
        );

        private sealed record ReportedRecovery(
            Atom Tag,
            Atom Policy,
            DictionaryNotice Fail,
            (Atom Outer, Atom Inner) Result,
            DictionaryNotice Retry,
            ListConsumer Warning,
            RecordCreation Create
        );

        private RecordCreation? ReadRecordCreation(
            RecordSetup setup,
            Expr.Sequence body,
            int offset,
            bool save,
            string? exclude
        )
        {
            if (body.Items.Count != offset + (save ? 3 : 2)
                || body.Items[offset] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable handle, Value: Expr.Call
                    { Arguments: [Expr.Variable source, Expr.List { Tail: null, Items: [Expr.Variable type, ..] } options] } start
                }
                || !setup.Fresh(handle) || handle.Name == exclude || source.Name != setup.Name || type.Name != setup.Type
                || !TryResolveOrdinaryCallTarget(start, out _) || !AttributeLiteral.TryNormalizeConstant(
                    new Expr.List(options.Items.Skip(1).ToArray()), out Term suffix)
                || body.Items[^1] is not Expr.Tuple { Items: [Expr.Literal { Value: Atom outer }, var payload] }
                || ReadProjectionFields(payload) is not [Expr.Literal { Value: Atom inner }, Expr.Variable result,
                    Expr.Variable extra, var path, var check]
                || result.Name != handle.Name || extra.Name != setup.Extra)
            {
                return null;
            }

            if (!save)
            {
                return AttributeLiteral.TryNormalizeConstant(path, out Term first) && AttributeLiteral.TryNormalizeConstant(check, out Term second)
                    ? new(
                        start,
                        suffix,
                        null,
                        outer,
                        inner,
                        first,
                        second
                    ) : null;
            }

            return body.Items[offset + 1] is Expr.Call { Arguments: [Expr.Variable value, Expr.Variable a, Expr.Variable b] } persist
                && TryResolveOrdinaryCallTarget(persist, out _) && value.Name == handle.Name && a.Name == setup.Path && b.Name == setup.Flag
                && path is Expr.Variable file && file.Name == setup.Path && check is Expr.Variable flag && flag.Name == setup.Flag
                ? new(
                    start,
                    suffix,
                    persist,
                    outer,
                    inner,
                    null,
                    null
                ) : null;
        }

        private ReportedRecovery? ReadReportedRecovery(RecordSetup setup, Clause fail, Clause retry)
        {
            if (fail is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason] }],
                    Body: Expr.Sequence { Items: [var failureLog, var answer] }
                }
                || !IsExactMode(fail.Guard, setup.Mode, out var policy) || !setup.Fresh(reason)
                || ReadNoticeArguments(
                    failureLog,
                    setup.Type,
                    setup.Name,
                    reason.Name
                ) is not { } failure
                || ReadWrappedField(answer, reason.Name) is not { } wrapper
                || retry is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom again }, Erlang.Pattern.Variable detail] }],
                    Body: Expr.Sequence { Items: [var retryLog, var warning, ..] } actions
                }
                || !tag.Equals(again) || !setup.Fresh(detail) || ReadNoticeArguments(
                    retryLog,
                    setup.Type,
                    setup.Name,
                    detail.Name
                ) is not { } log
                || ReadListConsumer(warning) is not { Values: [Expr.Variable file, Expr.Variable error] } report
                || file.Name != setup.Path || error.Name != detail.Name
                || ReadRecordCreation(
                    setup,
                    actions,
                    2,
                    true,
                    detail.Name
                ) is not { } create)
            {
                return null;
            }

            return new(
                tag,
                policy,
                failure,
                wrapper,
                log,
                report,
                create
            );
        }

        private bool TryEmitRecoveredRecordPolicy(Erlang.Pattern.Variable[] args, Expr.Sequence sequence)
        {
            string name = args[0].Name;
            string type = args[3].Name;
            string opts = args[4].Name;
            if (sequence.Items is not [var intro,
                    Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Literal position, Expr.Variable input] } search, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom present }, Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Literal { Value: Atom nested }, Erlang.Pattern.Variable directory] }]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [var lookup1, var lookup2, var checkLog,
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable path, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable folder,
                                    Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Call { Arguments: [Expr.Variable id] } convert,
                                        Right: var ending
                                    } append]
                                } combine
                            },
                                Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable filename] } inspect, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom exists }, var any] }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [var foundLog,
                                            Expr.Case
                                        {
                                            Value: Expr.Call
                                            {
                                                Arguments: [Expr.Variable file, Expr.List
                                                {
                                                    Tail: null,
                                                    Items: [Expr.Tuple { Items: [Expr.Literal label, Expr.Variable option] }]
                                                }]
                                            } load,
                                            Clauses: [
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                                {
                                                    Items: [Erlang.Pattern.Literal { Value: Atom done },
                                                        Erlang.Pattern.Variable handle]
                                                }], Body: Expr.Sequence { Items: [var loadedLog, var result] }
                                            },
                                                    var failLoad, var retryLoad]
                                        } read]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failed }, Erlang.Pattern.Literal missing] }],
                                    Body: Expr.Sequence { Items: [var missingLog, ..] } init
                                },
                                    var failInfo, var retryInfo]
                            } probe]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Sequence
                        { Items: [var bypassLog, ..] } direct
                    }]
                } choice]
                || input.Name != opts || !TryResolveOrdinaryCallTarget(search, out _) || !IsWildcard(any)
                || ReadOptionLookup(lookup1, opts) is not { } mode || ReadOptionLookup(lookup2, opts) is not { } flag
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(combine, out _)
                || !TryResolveOrdinaryCallTarget(inspect, out _) || !TryResolveOrdinaryCallTarget(load, out _)
                || folder.Name != directory.Name || id.Name != name || filename.Name != path.Name || file.Name != path.Name
                || option.Name != flag.Name || !AttributeLiteral.TryNormalizeConstant(ending, out Term suffix)
                || result is not Expr.Tuple { Items: [Expr.Literal { Value: Atom outer }, var payload] }
                || ReadProjectionFields(payload) is not [Expr.Literal { Value: Atom inner }, Expr.Variable returned,
                    Expr.Variable extra, Expr.Variable stored, Expr.Variable check]
                || returned.Name != handle.Name || extra.Name != args[1].Name || stored.Name != path.Name || check.Name != flag.Name
                || ReadNoticeArguments(intro, name) is not { } start || ReadNoticeArguments(checkLog, type, name) is not { } checking
                || ReadNoticeArguments(foundLog, type, name) is not { } found || ReadNoticeArguments(loadedLog, type, name) is not { } loaded
                || ReadNoticeArguments(missingLog, type, name) is not { } empty || ReadNoticeArguments(bypassLog, type, name) is not { } bypass)
            {
                return false;
            }

            var names = args.Select(arg => arg.Name).ToHashSet(StringComparer.Ordinal);
            foreach (string bound in new[] { directory.Name, mode.Name, flag.Name, path.Name })
            {
                if (bound == VariableScopeNames.Wildcard || !names.Add(bound))
                {
                    return false;
                }
            }

            var setup = new RecordSetup(
                name,
                args[1].Name,
                type,
                path.Name,
                flag.Name,
                mode.Name,
                names
            );
            if (!setup.Fresh(handle) || ReadReportedRecovery(setup, failLoad, retryLoad) is not { } onLoad
                || ReadReportedRecovery(setup, failInfo, retryInfo) is not { } onProbe
                || done.Equals(onLoad.Tag) || exists.Equals(failed) || !failed.Equals(onProbe.Tag)
                || ReadRecordCreation(
                    setup,
                    init,
                    1,
                    true,
                    null
                ) is not { } create
                || ReadRecordCreation(
                    setup,
                    direct,
                    1,
                    false,
                    null
                ) is not { } standalone)
            {
                return false;
            }

            int open = Label();
            int accepted = Label();
            int loadFailure = Label();
            int recoverLoad = Label();
            int probeFailure = Label();
            int notMissing = Label();
            int recoverProbe = Label();
            int fallback = Label();
            int invalidRead = Label();
            int invalidProbe = Label();
            int invalidChoice = Label();
            EmitFrameAllocation(5, 7, ConsHeapWords);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(4, 3);
            SaveOutgoingX(3, 4);
            SaveOutgoingX(1, 5);
            SaveOutgoingX(0, 6);
            var previous = EmitShortNotice(start, 6, location);
            owner.EmitConstant(position.Value, 1);
            ReloadOutgoingY(3, 2);
            owner.EmitConstant(key.Value, 0);
            previous = EmitBranchCall(search, previous);
            EmitCheckedPairSelector(present, fallback, invalidChoice);
            SaveRequestField(0, 1, 2);
            owner.EmitRecordTest(
                invalidChoice,
                YRegisterTag,
                2,
                nested,
                2
            );
            ReloadOutgoingY(3, 1);
            previous = EmitOptionLookup(mode, previous);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 3);
            previous = EmitOptionLookup(flag, previous);

            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.EmitDictionaryLookup(1, checking.Key);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 6), null, 2);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 4), 2, 4);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(checking.Subject, 2);
            owner.EmitConstant(checking.Format, 3);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(checking.Level, 1);
            previous = EmitBranchCall(checking.Call, previous);
            ReloadOutgoingY(6, 0);
            previous = EmitBranchCall(convert, previous);
            owner.EmitConstant(suffix, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            EmitAppend();
            EmitSavedTuplePart(
                2,
                1,
                XRegisterTag,
                1
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitSlotKills([2]);
            previous = EmitBranchCall(combine, previous);
            SaveOutgoingX(0, 2);
            previous = EmitBranchCall(inspect, previous);
            SelectPairTags(
                exists,
                open,
                failed,
                probeFailure,
                invalidProbe
            );
            Mark(open);
            PrepareSavedNotice(found, 4, 6);
            previous = EmitBranchCall(found.Call, previous);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(label.Value);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(load, previous);
            SelectPairTags(
                done,
                accepted,
                onLoad.Tag,
                loadFailure,
                invalidRead,
                0
            );
            Mark(accepted);
            PrepareSavedNotice(loaded, 4, 6);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                6
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 4);
            EmitBranchCall(loaded.Call, previous);
            ReturnRecord(outer, inner, 4);
            Mark(loadFailure);
            Recover(onLoad, recoverLoad);
            Mark(probeFailure);
            SaveRequestField(0, 1, 0);
            Test(0, missing.Value, notMissing);
            PrepareSavedNotice(empty, 4, 6);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(2, 5);
            var at = EmitBranchCall(empty.Call, location);
            Create(create, at);
            Mark(notMissing);
            Recover(onProbe, recoverProbe);
            Mark(fallback);
            owner.EmitAtomTest(0, absent.Name, invalidChoice);
            PrepareSavedNotice(bypass, 4, 6);
            EmitRangeTrim(4, 3);
            at = EmitBranchCall(bypass.Call, location);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 0);
            owner.LiteralOperand(standalone.Suffix);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(standalone.Start, at);
            EmitOwnedRecordHeap(9, 1);
            owner.EmitTupleHeader(XRegisterTag, 5);
            owner.LiteralOperand(standalone.Inner);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(standalone.DefaultPath!);
            owner.LiteralOperand(standalone.DefaultFlag!);
            Wrap(standalone.Outer, 1);
            Mark(invalidRead);
            EmitCaseEnd(CaseSourceLocation(read));
            Mark(invalidProbe);
            EmitCaseEnd(CaseSourceLocation(probe));
            Mark(invalidChoice);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            void Test(int slot, Term value, int failedLabel)
            {
                owner.Op(ExactEqualTest, LabelTag, failedLabel);
                owner.Operand(YRegisterTag, slot);
                owner.LiteralOperand(value);
            }

            void Recover(ReportedRecovery plan, int retry)
            {
                Test(3, plan.Policy, retry);
                PrepareSavedNotice(
                    plan.Fail,
                    4,
                    6,
                    0
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    6
                );
                EmitRangeTrim(6, 1);
                EmitBranchCall(plan.Fail.Call, location);
                EmitWrappedField(plan.Result, 0, 1);
                Mark(retry);
                PrepareSavedNotice(
                    plan.Retry,
                    4,
                    6,
                    0
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(1, 6);
                var before = EmitBranchCall(plan.Retry.Call, location);
                EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, 5);
                before = EmitListConsumer(plan.Warning, before);
                Create(plan.Create, before);
            }

            void Create(RecordCreation plan, BeamSourceLocation before)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.Op(PutList, YRegisterTag, 2);
                owner.LiteralOperand(plan.Suffix);
                owner.Operand(XRegisterTag, 1);
                ReloadOutgoingY(4, 0);
                owner.EmitSlotKills([2, 4]);
                before = EmitBranchCall(plan.Start, before);
                ReloadOutgoingY(0, 1);
                SaveOutgoingX(0, 4);
                ReloadOutgoingY(1, 2);
                EmitBranchCall(plan.Save!, before);
                ReturnRecord(plan.Outer, plan.Inner, 5);
            }

            void ReturnRecord(Atom wrapper, Atom record, int slots)
            {
                EmitOwnedRecordHeap(9, 0);
                owner.EmitTupleHeader(XRegisterTag, 5);
                owner.LiteralOperand(record);
                owner.Operand(YRegisterTag, slots - 1);
                owner.Operand(YRegisterTag, slots - 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                Wrap(wrapper, slots);
            }

            void Wrap(Atom wrapper, int slots)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(wrapper);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }

        private sealed record OptionLookup(
            string Name,
            Expr.Call Call,
            Term Key,
            Term? Default
        );

        private OptionLookup? ReadOptionLookup(Expr expression, string input)
        {
            if (expression is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result,
                    Value: Expr.Call { Arguments: [var option, Expr.Variable source, ..] } call
                }
                || IsWildcard(result) || input != source.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || !AttributeLiteral.TryNormalizeConstant(option, out Term key))
            {
                return null;
            }

            if (call.Arguments.Count == 2)
            {
                return new(
                    result.Name,
                    call,
                    key,
                    null
                );
            }

            return call.Arguments.Count == 3 && AttributeLiteral.TryNormalizeConstant(call.Arguments[2], out Term fallback)
                ? new(
                    result.Name,
                    call,
                    key,
                    fallback
                ) : null;
        }

        private BeamSourceLocation EmitOptionLookup(OptionLookup lookup, BeamSourceLocation previous)
        {
            if (lookup.Default is not null)
            {
                owner.EmitConstant(lookup.Default, 2);
            }

            owner.EmitConstant(lookup.Key, 0);

            return EmitBranchCall(lookup.Call, previous);
        }

        private bool TryEmitOptionalRecordPolicy(Erlang.Pattern.Variable[] args, Expr.Sequence sequence)
        {
            if (sequence.Items is not [var get1, var get2, var get3, var get4,
                    Expr.Match { Pattern: Erlang.Pattern.Variable file, Value: Expr.Call { Arguments: [Expr.Variable id, Expr.Variable dir] } prepare },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable values, Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Append,
                        Left: Expr.List { Items: [Expr.Tuple { Items: [Expr.Literal firstKey, Expr.Variable item] }, ..], Tail: null } prefix,
                        Right: Expr.Case
                        {
                            Value: Expr.Variable option, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal test], Body: var none },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.List
                                {
                                    Tail: null, Items: [Expr.Tuple
                                    { Items: [Expr.Literal extra, Expr.Variable supplied] }]
                                }
                            }]
                        }
                    }
                },
                    Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable key, Expr.Variable opts] } create,
                    Clauses: [
                    {
                        Guard: var guard1, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom ok },
                                Erlang.Pattern.Variable handle]
                        }], Body: var immediate
                    },
                    {
                        Guard: var guard2, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom same },
                                Erlang.Pattern.Variable other]
                        }], Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Call { Arguments: [Expr.Variable target, var argument] } reset, var fresh]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom error },
                                Erlang.Pattern.Variable reason]
                        }], Body: var failed
                    }]
                } choice]
                || ReadOptionLookup(get1, args[4].Name) is not { Default: null } path
                || ReadOptionLookup(get2, args[4].Name) is not { } policy
                || ReadOptionLookup(get3, args[4].Name) is not { } setting
                || ReadOptionLookup(get4, args[4].Name) is not { } flag
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(create, out _)
                || !TryResolveOrdinaryCallTarget(reset, out _) || id.Name != args[0].Name || key.Name != id.Name
                || dir.Name != path.Name || option.Name != setting.Name || option.Name != supplied.Name
                || !IsNilExpression(none) || !IsWildcard(any) || item.Name != file.Name || opts.Name != values.Name
                || !IsExactMode(guard1, policy.Name, out var keep) || !IsExactMode(guard2, policy.Name, out var replace)
                || keep.Equals(replace) || !ok.Equals(same) || ok.Equals(error) || target.Name != other.Name
                || !AttributeLiteral.TryNormalizeConstant(argument, out Term filter)
                || ReadReturned(immediate, handle.Name, args[1].Name) is not { } original
                || ReadReturned(fresh, other.Name, args[1].Name) is not { } cleared
                || ReadWrappedField(failed, reason.Name) is not { } rejected)
            {
                return false;
            }

            var bound = args.Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            foreach (string name in new[] { path.Name, policy.Name, setting.Name, flag.Name, file.Name, values.Name })
            {
                if (name == VariableScopeNames.Wildcard || !bound.Add(name))
                {
                    return false;
                }
            }

            if (new[] { handle, other, reason }.Any(v => IsWildcard(v) || bound.Contains(v.Name)))
            {
                return false;
            }

            var fields = new List<(Term Value, int? Slot)>();
            foreach (Expr expression in prefix.Items.Skip(1))
            {
                if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
                {
                    fields.Add((constant, null));
                }
                else if (expression is Expr.Tuple { Items: [Expr.Literal label, Expr.Variable variable] }
                    && (variable.Name == flag.Name || variable.Name == args[3].Name))
                {
                    fields.Add((label.Value, variable.Name == flag.Name ? 1 : 3));
                }
                else
                {
                    return false;
                }
            }

            int append = Label();
            int join = Label();
            int success = Label();
            int direct = Label();
            int changed = Label();
            int refused = Label();
            int invalid = Label();
            EmitFrameAllocation(5, 6);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(1, 4);
            SaveOutgoingX(0, 5);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            var previous = EmitOptionLookup(path, location);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(2, 1);
            previous = EmitOptionLookup(policy, previous);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 1);
            previous = EmitOptionLookup(setting, previous);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            previous = EmitOptionLookup(flag, previous);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(5, 2);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            previous = EmitBranchCall(prepare, previous);
            owner.Op(ExactEqualTest, LabelTag, append);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(test.Value);
            owner.EmitConstant(Nil.Value, 1);
            JumpTo(join);
            Mark(append);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(extra.Value);
            owner.Operand(YRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            Mark(join);
            EmitOwnedRecordHeap((1 + fields.Count) * ConsHeapWords + (1 + fields.Count(f => f.Slot.HasValue)) * 3, 2);
            foreach (var (label, slot) in fields.AsEnumerable().Reverse())
            {
                if (slot is int i)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, 2);
                    owner.LiteralOperand(label);
                    owner.Operand(YRegisterTag, i);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
                }
                else
                {
                    EmitBranchCons(() => owner.LiteralOperand(label), 1, 1);
                }
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(firstKey.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            ReloadOutgoingY(5, 0);
            owner.EmitSlotKills([1, 2, 3, 5]);
            previous = EmitBranchCall(create, previous);
            SelectPairTags(
                ok,
                success,
                error,
                refused,
                invalid,
                5
            );
            Mark(success);
            SelectSavedAtoms(
                0,
                invalid,
                keep,
                direct,
                replace,
                changed
            );
            Mark(direct);
            ReturnPair(original, 6);
            Mark(changed);
            owner.EmitConstant(filter, 1);
            EmitRangeTrim(4, 2);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(reset, previous);
            ReturnPair(cleared, 2);
            Mark(refused);
            EmitWrappedField(rejected, 5, 6);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            static (Atom Outer, Atom Inner)? ReadReturned(Expr expression, string field, string held) =>
                expression is Expr.Tuple { Items: [Expr.Literal { Value: Atom outer }, var nested] }
                && ReadProjectionFields(nested) is [Expr.Literal { Value: Atom inner }, Expr.Variable a, Expr.Variable b]
                && a.Name == field && b.Name == held ? (outer, inner) : null;

            void ReturnPair((Atom Outer, Atom Inner) labels, int frame)
            {
                EmitOwnedRecordHeap(7, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(labels.Inner);
                owner.Operand(YRegisterTag, frame - 1);
                owner.Operand(YRegisterTag, frame - 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(labels.Outer);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            }
        }

        private bool TryEmitRecordPolicies(FunctionDefinition function)
        {
            if (function.Arity != 5 || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } row]
                || !HasUnconditionalParameters(row))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs))
            {
                return false;
            }

            return TryEmitBooleanRecordPolicy(inputs, sequence) || TryEmitOptionalRecordPolicy(inputs, sequence)
                || TryEmitRecoveredRecordPolicy(inputs, sequence);
        }

        private void SelectSavedAtoms(
            int slot,
            int failure,
            Atom a,
            int left,
            Atom b,
            int right
        )
        {
            bool ascending = CompareAtoms(a, b) < 0;
            owner.Op(SelectValue, YRegisterTag, slot);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(ascending ? a : b);
            owner.Operand(LabelTag, ascending ? left : right);
            owner.LiteralOperand(ascending ? b : a);
            owner.Operand(LabelTag, ascending ? right : left);
        }

        private void SelectPairTags(
            Atom a,
            int left,
            Atom b,
            int right,
            int invalid,
            int? payload = null
        )
        {
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            if (payload.HasValue)
            {
                SaveRequestField(0, 1, payload.Value);
            }

            bool ascending = CompareAtoms(a, b) < 0;
            owner.EmitAtomSelection(
                1,
                invalid,
                ascending ? a.Name : b.Name,
                ascending ? left : right,
                ascending ? b.Name : a.Name,
                ascending ? right : left
            );
        }

        private static (Atom Outer, Atom Inner)? ReadWrappedField(Expr body, string name)
        {
            return body is Expr.Tuple { Items: [Expr.Literal { Value: Atom outer }, var value] }
                && ReadProjectionFields(value) is [Expr.Literal { Value: Atom inner }, Expr.Variable output]
                && output.Name == name ? (outer, inner) : null;
        }

        private void EmitWrappedField(
            (Atom Outer, Atom Inner) tags,
            int slot,
            int frame,
            bool project = false
        )
        {
            EmitOwnedRecordHeap(6, project ? 1 : 0);
            if (project)
            {
                owner.EmitTuplePart(0, 1, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tags.Inner);
            owner.Operand(project ? XRegisterTag : YRegisterTag, slot);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tags.Outer);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private void PrepareSavedNotice(DictionaryNotice notice, params int[] slots)
        {
            EmitOwnedRecordHeap(slots.Length * ConsHeapWords, 0);
            owner.EmitDictionaryLookup(0, notice.Key);
            for (int i = slots.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slots[i]), i == slots.Length - 1 ? null : 1, i == 0 ? 4 : 1);
            }

            owner.EmitConstant(notice.Subject, 2);
            owner.EmitConstant(notice.Format, 3);
            owner.EmitConstant(notice.Level, 1);
        }

        private DictionaryNotice? ReadNoticeArguments(Expr expression, params string[] args)
        {
            return ReadDictionaryNotice(expression) is { } notice && notice.Arguments.SequenceEqual(args) ? notice : null;
        }

        private static bool IsExactMode(Expr? test, string name, out Atom key)
        {
            if (test is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable subject,
                    Right: Expr.Literal { Value: Atom literal }
                } && subject.Name == name)
            {
                key = literal;

                return true;
            }

            key = null!;

            return false;
        }

        private bool TryEmitBooleanRecordPolicy(Erlang.Pattern.Variable[] args, Expr.Sequence sequence)
        {
            string id = args[0].Name;
            string options = args[4].Name;
            if (!CanUseEntryTypeFacts() || sequence.Items is not [
                var entryLog,
                Expr.Match { Pattern: Erlang.Pattern.Variable mode, Value: Expr.Call { Arguments: [Expr.Variable a] } read },
                Expr.Match { Pattern: Erlang.Pattern.Variable group, Value: Expr.Call { Arguments: [Expr.Variable b] } collect },
                Expr.Case
                {
                    Value: Expr.Call { DynamicRemote: false, Module: null, Arguments: [Expr.Variable input] } test,
                    Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } first }], Guard: var firstGuard,
                        Body: Expr.Sequence { Items: [var firstLog, var direct] }
                    },
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Guard: var secondGuard,
                        Body: Expr.Sequence
                        {
                            Items: [var secondLog,
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable deferred, Value: Expr.Fun
                                {
                                    SelfName: null,
                                    Clauses: [{ Patterns: [], Guard: null, Body: Expr.Call { Arguments: [Expr.Variable item] } }]
                                } closure
                            },
                                Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable callback] } apply, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failed }, Erlang.Pattern.Variable why] }],
                                    Body: var rejected
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom done }, var ignored] }],
                                    Body: var cleared
                                }]
                            } guarded]
                        }
                    },
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Guard: null,
                        Body: Expr.Sequence
                        {
                            Items: [var prepareLog,
                                Expr.Match { Pattern: Erlang.Pattern.Variable parameters, Value: Expr.List { Tail: null, Items: var entriesList } },
                                Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable name, Expr.Variable supplied] } create,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom made }, Erlang.Pattern.Literal ok] }],
                                    Body: Expr.Sequence { Items: [var successLog, var created] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom aborted }, Erlang.Pattern.Variable error] }],
                                    Body: Expr.Sequence { Items: [var failureLog, var output] }
                                }]
                            } creation]
                        }
                    }]
                } choice]
                || !DistinctBindings([.. args, mode, group, deferred, why]) || !DistinctBindings([.. args, mode, group, parameters, error])
                || a.Name != options || b.Name != options || input.Name != id || item.Name != id || callback.Name != deferred.Name
                || name.Name != id || supplied.Name != parameters.Name || !IsWildcard(ignored)
                || !IsExactMode(firstGuard, mode.Name, out var keep) || !IsExactMode(secondGuard, mode.Name, out var change)
                || keep.Equals(change) || failed.Equals(done) || made.Equals(aborted)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(collect, out _)
                || !TryResolveOrdinaryCallTarget(apply, out _) || !TryResolveOrdinaryCallTarget(create, out _)
                || !localFunctions.TryGetValue((test.Function, 1), out var predicate) || owner.IsDeclaredNative((test.Function, 1))
                || predicate.Clauses is not [{ Body: Expr.Case { Clauses: var branches } }]
                || branches.Any(branch => branch.Body is not Expr.Literal
                { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } })
                || ReadNoticeArguments(
                    entryLog,
                    args[3].Name,
                    id,
                    args[1].Name
                ) is not { } start
                || ReadNoticeArguments(firstLog, id) is not { } selected || ReadNoticeArguments(secondLog, id) is not { } update
                || ReadNoticeArguments(prepareLog, id) is not { } prepare || ReadNoticeArguments(successLog, id) is not { } success
                || ReadNoticeArguments(failureLog, id, error.Name) is not { } failure
                || ReadWrappedField(direct, id) is not { } retained || ReadWrappedField(cleared, id) is not { } replacement
                || ReadWrappedField(rejected, why.Name) is not { } refused || ReadWrappedField(created, id) is not { } complete
                || ReadWrappedField(output, error.Name) is not { } failureTags || entriesList.Count == 0)
            {
                return false;
            }

            var fields = new List<(Term Key, int Slot)>();
            var positions = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [args[1].Name] = 4,
                [args[2].Name] = 3,
                [args[3].Name] = 2,
                [group.Name] = 0
            };
            foreach (var entry in entriesList)
            {
                if (entry is not Expr.Tuple { Items: [Expr.Literal literal, Expr.Variable value] }
                    || !positions.TryGetValue(value.Name, out int slot))
                {
                    return false;
                }

                fields.Add((literal.Value, slot));
            }

            int existing = Label();
            int replace = Label();
            int replaced = Label();
            int denied = Label();
            int absent = Label();
            int opened = Label();
            int reject = Label();
            int badReplace = Label();
            int badMode = Label();
            int badCreate = Label();
            EmitFrameAllocation(5, 6, 3 * ConsHeapWords);
            EmitFrameInitialization(0, 1);
            for (int i = 4; i >= 0; i--)
            {
                SaveOutgoingX(i, 5 - i);
            }

            owner.EmitDictionaryLookup(0, start.Key);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 5), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 4);
            owner.EmitConstant(start.Subject, 2);
            owner.EmitConstant(start.Format, 3);
            owner.EmitConstant(start.Level, 1);
            var previous = EmitBranchCall(start.Call, location);
            ReloadOutgoingY(1, 0);
            previous = EmitBranchCall(read, previous);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            previous = EmitBranchCall(collect, previous);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(5, 0);
            previous = EmitBranchCall(test, previous);
            owner.EmitAtomTest(0, first.Name, absent);
            SelectSavedAtoms(
                1,
                badMode,
                keep,
                existing,
                change,
                replace
            );
            Mark(existing);
            ReportResult(selected, retained);
            Mark(replace);
            PrepareSavedNotice(update, 5);
            owner.EmitSlotKills([0, 1, 2, 3, 4]);
            var at = EmitBranchCall(update.Call, previous);
            owner.EmitClosureAllocation(1, 0, 1);
            EmitOrderedCapture(closure, 0, (id, 5));
            EmitBranchCall(apply, at);
            SelectPairTags(
                done,
                replaced,
                failed,
                denied,
                badReplace
            );
            Mark(replaced);
            EmitWrappedField(replacement, 5, 6);
            Mark(denied);
            EmitWrappedField(
                refused,
                0,
                6,
                project: true
            );
            Mark(absent);
            PrepareSavedNotice(prepare, 5);
            owner.EmitSlotKills([1]);
            at = EmitBranchCall(prepare.Call, previous);
            EmitOwnedRecordHeap(fields.Count * (3 + ConsHeapWords), 0);
            for (int i = fields.Count - 1; i >= 0; i--)
            {
                int register = i == fields.Count - 1 ? 0 : 1;
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(fields[i].Key);
                owner.Operand(YRegisterTag, fields[i].Slot);
                EmitBranchCons(() => owner.Operand(XRegisterTag, register), i == fields.Count - 1 ? null : 0, i == 0 ? 1 : 0);
            }

            owner.EmitSlotKills([0, 2, 3, 4]);
            ReloadOutgoingY(5, 0);
            at = EmitBranchCall(create, at);
            SelectPairTags(
                made,
                opened,
                aborted,
                reject,
                badCreate,
                4
            );
            Mark(opened);
            owner.Op(ExactEqualTest, LabelTag, badCreate);
            owner.Operand(YRegisterTag, 4);
            owner.LiteralOperand(ok.Value);
            ReportResult(success, complete);
            Mark(reject);
            PrepareSavedNotice(failure, 5, 4);
            owner.MoveRegister(
                YRegisterTag,
                4,
                YRegisterTag,
                5
            );
            EmitRangeTrim(5, 1);
            EmitBranchCall(failure.Call, at);
            EmitWrappedField(failureTags, 0, 1);
            Mark(badReplace);
            EmitCaseEnd(CaseSourceLocation(guarded));
            Mark(badMode);
            if (CaseSourceLocation(choice) is { } source)
            {
                owner.EmitLine(source);
            }

            owner.instructions.WriteByte(CaseEnd);
            owner.LiteralOperand(first);
            Mark(badCreate);
            EmitCaseEnd(CaseSourceLocation(creation));

            return true;

            void ReportResult(DictionaryNotice notice, (Atom Outer, Atom Inner) tags)
            {
                PrepareSavedNotice(notice, 5);
                EmitRangeTrim(5, 1);
                EmitBranchCall(notice.Call, location);
                EmitWrappedField(tags, 0, 1);
            }
        }
    }
}
