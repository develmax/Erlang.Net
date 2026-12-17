using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairValidationStage(
            Expr.Case Scalar,
            Expr.Case Series,
            Expr.Call Reject,
            Expr.Call Intersect,
            Expr.Call Check,
            Expr.Call? Difference,
            Expr.Call DisplayLeft,
            Expr.Call DisplayRight,
            Atom Tag,
            Expr.Call Merge,
            Expr.Call Detect,
            Expr.Call Extend,
            Atom Kind,
            Term Seed
        );

        private PairValidationStage? ReadPairValidationStage(
            Expr.Match first,
            Expr.Case second,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right,
            Erlang.Pattern.Variable expected,
            Erlang.Pattern.Variable baseline,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable[] keys,
            Erlang.Pattern.Variable[] extra,
            HashSet<string> names
        )
        {
            if (first is not
                {
                    Pattern: Erlang.Pattern.Variable current, Value: Expr.Case
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call reject },
                            Right: Expr.Call { Arguments: [Expr.Call combine] } check
                        }, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Variable keep },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var cons }]
                    } scalar
                }
                || second is not
                {
                    Value: Expr.Call { Arguments: [Expr.Call merge] } detect, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Variable unchanged },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                        Body: Expr.Call { Arguments: [var kind, .., var seed, Expr.Variable acc] } extend
                    }]
                }
                || !MatchesVariables(reject.Arguments, left) || !MatchesVariables(combine.Arguments, left, expected)
                || !MatchesVariables(merge.Arguments, right, baseline) || keep.Name != input.Name || unchanged.Name != current.Name || acc.Name != current.Name
                || !MatchesVariables(extend.Arguments.Skip(1).SkipLast(2).ToArray(), [right, baseline, .. keys, context])
                || !TryFoldSourceConstant(seed, out var start))
                return null;

            Expr.Call? difference = null;
            var displayed = left;
            Atom marker;
            if (extra.Length == 0)
            {
                if (kind is not Expr.Literal { Value: Atom direct })
                    return null;

                marker = direct;
            }
            else
            {
                if (kind is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple
                    || !MatchesVariables(tuple.Items.Skip(1).ToArray(), extra)
                    || cons is not Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call subtract }, var result] }
                    || !MatchesVariables(subtract.Arguments, left, expected) || IsWildcard(value) || names.Contains(value.Name)
                    || value.Name == current.Name || !TryResolveOrdinaryCallTarget(subtract, out _))
                    return null;

                marker = tag;
                difference = subtract;
                displayed = value;
                cons = result;
            }

            if (cons is not Expr.List
                {
                    Items: [Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom label },
                    Expr.List { Tail: null, Items: [.., Expr.Call a, Expr.Call b] } fields]
                    }], Tail: Expr.Variable tail
                }
                || tail.Name != input.Name || !MatchesVariables(fields.Items.SkipLast(2).ToArray(), [.. extra, .. keys])
                || !MatchesVariables(a.Arguments, displayed, context) || !MatchesVariables(b.Arguments, expected, context)
                || !new[] { reject, combine, check, a, b, merge, detect, extend }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return null;

            return new(
                scalar,
                second,
                reject,
                combine,
                check,
                difference,
                a,
                b,
                label,
                merge,
                detect,
                extend,
                marker,
                start
            );
        }

        private bool HasAssignedTupleColumn(FunctionDefinition function, int index, int width) =>
            HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (call.Arguments[index] is Expr.Tuple tuple)
                    return tuple.Items.Count == width;

                if (call.Arguments[index] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard)
                    return false;

                foreach (var arm in caller.Clauses)
                {
                    if (arm.Body is not Expr.Sequence sequence || !HasUnshadowedInvocation(arm, call))
                        continue;

                    bool known = false;
                    foreach (var item in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(item).Any(node => ReferenceEquals(node, call)))
                            return known;

                        if (item is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Tuple value }
                            && input.Name == name.Name && value.Items.Count == width)
                            known = true;
                    }
                }

                return false;
            }
            );

        private bool TryEmitPairedValidationStages(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable observed, Erlang.Pattern.Variable input, Erlang.Pattern.Variable group,
                        Erlang.Pattern.Variable spec, var pattern, Erlang.Pattern.Variable acc],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable key,
                                Erlang.Pattern.Variable width]
                                }, Value: Expr.Variable name
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable expected, Value: Expr.Call getExpected },
                            Expr.Match { Pattern: Erlang.Pattern.Variable baseline, Value: Expr.Call getBaseline },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                                Value: Expr.Variable actual
                            } pair,
                            Expr.Match { Pattern: Erlang.Pattern.Variable one } scalarStep,
                            Expr.Match { Pattern: Erlang.Pattern.Variable two, Value: Expr.Case pairStep },
                            Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable id, Expr.Variable table] } lookup, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Variable current },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable position] },
                                        Erlang.Pattern.Variable alternative, Erlang.Pattern.Variable ignored]
                                        }]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable x, Value: Expr.Call getLeft },
                                        Expr.Match { Pattern: Erlang.Pattern.Variable y, Value: Expr.Call getRight },
                                        Expr.Match { Pattern: Erlang.Pattern.Variable u, Value: Expr.Call convertLeft },
                                        Expr.Match { Pattern: Erlang.Pattern.Variable v, Value: Expr.Call convertRight },
                                        Expr.Match { Pattern: Erlang.Pattern.Variable three } extraStep, Expr.Case finalStep]
                                    }
                                }]
                            } choice]
                        }
                    }]
                || ReadEventRecord(pattern) is not { Alias: null } record || !record.Fields.TryGetValue(table.Name, out int tableSlot)
                || name.Name != input.Name || observed.Name != actual.Name || current.Name != two.Name || id.Name != input.Name || missing.Value is TupleTerm
                || !MatchesVariables(getExpected.Arguments, spec) || !MatchesVariables(getBaseline.Arguments, spec)
                || !MatchesVariables(getLeft.Arguments, alternative) || !MatchesVariables(getRight.Arguments, alternative)
                || !MatchesVariables(convertLeft.Arguments, x) || !MatchesVariables(convertRight.Arguments, y)
                || !new[] { getExpected, getBaseline, getLeft, getRight, convertLeft, convertRight, lookup }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !HasProvenRecordInput(
                    function,
                    4,
                    record.Tag.Name,
                    record.Count
                ) || !HasAssignedTupleColumn(function, 1, 3))
                return false;

            var names = new HashSet<string>(record.Fields.Keys, StringComparer.Ordinal);
            if (!BindOnce(
                names,
                observed,
                input,
                group,
                spec,
                acc,
                key,
                width,
                expected,
                baseline,
                a,
                b,
                one,
                two,
                source,
                position,
                alternative,
                x,
                y,
                u,
                v,
                three
            ) || !IsWildcard(unused) && !names.Add(unused.Name)
                || !IsWildcard(ignored) && !names.Add(ignored.Name))
                return false;

            Erlang.Pattern.Variable[] keys = [group, key, width];
            foreach (var (variable, field) in record.Fields)
            {
                var context = new Erlang.Pattern.Variable(variable);
                if (ReadPairValidationStage(
                    scalarStep,
                    pairStep,
                    a,
                    b,
                    expected,
                    baseline,
                    acc,
                    context,
                    keys,
                    [],
                    names
                ) is not { } direct
                    || ReadPairValidationStage(
                        extraStep,
                        finalStep,
                        u,
                        v,
                        expected,
                        baseline,
                        two,
                        context,
                        keys,
                        [source, position],
                        names
                    ) is not { } related)
                    continue;

                EmitPairedValidationStages(
                    tableSlot,
                    field,
                    pair,
                    choice,
                    missing.Value,
                    ok,
                    getExpected,
                    getBaseline,
                    lookup,
                    getLeft,
                    getRight,
                    convertLeft,
                    convertRight,
                    direct,
                    related
                );

                return true;
            }

            return false;
        }

        private void EmitPairedValidationStages(
            int table,
            int context,
            Expr.Match pair,
            Expr.Case choice,
            Term missing,
            Atom ok,
            Expr.Call getExpected,
            Expr.Call getBaseline,
            Expr.Call lookup,
            Expr.Call getLeft,
            Expr.Call getRight,
            Expr.Call convertLeft,
            Expr.Call convertRight,
            PairValidationStage direct,
            PairValidationStage related
        )
        {
            int compare = Label();
            int detail = Label();
            int series = Label();
            int extend = Label();
            int retain = Label();
            int next = Label();
            int compareExtra = Label();
            int detailExtra = Label();
            int seriesExtra = Label();
            int extendExtra = Label();
            int invalidExtra = Label();
            int scalar = Label();
            int done = Label();
            int invalid = Label();
            int badSeriesExtra = Label();
            int badDetailExtra = Label();
            int badSelection = Label();
            int badSeries = Label();
            int badDetail = Label();
            int mismatch = Label();
            EmitFrameAllocation(6, 11);
            EmitFrameInitialization(0, 4);
            for (int i = 5; i >= 0; i--)
                SaveOutgoingX(i, 10 - i);

            SaveRequestField(4, table, 4);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(getExpected, location);
            at = SwapAndCall(7, getBaseline, at);
            SaveOutgoingX(0, 3);
            TestPair(10, mismatch);
            Project(10, 0, 2);
            Project(10, 1, 10);
            at = Stage(
                direct,
                at,
                compare,
                detail,
                series,
                extend,
                retain,
                invalid,
                badDetail,
                badSeries
            );
            SaveOutgoingX(0, 10);
            owner.Op(Jump, LabelTag, next);
            Mark(retain);
            owner.MoveRegister(
                YRegisterTag,
                5,
                YRegisterTag,
                10
            );
            Mark(next);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(9, 0);
            ClearDetailSlots(4, 9);
            at = EmitBranchCall(lookup, at);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                2,
                ok,
                badSelection,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 3, badSelection);
            SaveRequestField(1, 0, 9);
            TestPair(9, badSelection);
            SaveRequestField(1, 1, 5);
            ReloadOutgoingY(5, 0);
            at = EmitBranchCall(getLeft, at);
            at = SwapAndCall(5, getRight, at);
            at = SwapAndCall(5, convertLeft, at);
            at = SwapAndCall(5, convertRight, at);
            SaveOutgoingX(0, 4);
            Stage(
                related,
                at,
                compareExtra,
                detailExtra,
                seriesExtra,
                extendExtra,
                done,
                invalidExtra,
                badDetailExtra,
                badSeriesExtra
            );
            BadBoolean(invalidExtra, related.Reject);
            Mark(scalar);
            owner.Op(ExactEqualTest, LabelTag, badSelection);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(missing);
            Mark(done);
            ReloadOutgoingY(10, 0);
            owner.EmitFrameReturn(11);
            BadBoolean(invalid, direct.Reject);
            EmitBooleanCaseFailure(badSeriesExtra, CaseSourceLocation(related.Series));
            EmitBooleanCaseFailure(badDetailExtra, CaseSourceLocation(related.Scalar));
            EmitBooleanCaseFailure(badSelection, CaseSourceLocation(choice));
            EmitBooleanCaseFailure(badSeries, CaseSourceLocation(direct.Series));
            EmitBooleanCaseFailure(badDetail, CaseSourceLocation(direct.Scalar));
            Mark(mismatch);
            if (pair.SourceLine > 0)
                owner.EmitLine(new BeamSourceLocation(pair.PreprocessorFile ?? location.File, pair.SourceLine));

            owner.Op(BadMatch, YRegisterTag, 10);

            BeamSourceLocation Stage(
                PairValidationStage stage,
                BeamSourceLocation previous,
                int test,
                int save,
                int sequence,
                int update,
                int skip,
                int failedBoolean,
                int failedCheck,
                int failedSeries
            )
            {
                bool extra = stage.Difference is not null;
                int value = extra ? 5 : 2;
                int vector = extra ? 4 : 10;
                int acc = extra ? 10 : 5;
                ReloadOutgoingY(value, 0);
                previous = EmitBranchCall(stage.Reject, previous);
                if (extra)
                {
                    Project(9, 0, 2);
                    Project(9, 1, 9);
                }
                else
                {
                    Project(9, 1, 1);
                    Project(9, 2, 0);
                    Project(6, context, 6);
                }

                EmitTagPair(
                    0,
                    Term.A(ErlangBooleanAtoms.False),
                    test,
                    Term.A(ErlangBooleanAtoms.True),
                    sequence,
                    failedBoolean
                );
                Mark(test);
                ReloadOutgoingY(7, 1);
                ReloadOutgoingY(value, 0);
                previous = EmitBranchCall(stage.Intersect, previous);
                previous = EmitBranchCall(stage.Check, previous);
                EmitBooleanSelector(save, sequence, failedCheck);
                if (stage.Difference is { } subtract)
                {
                    ReloadOutgoingY(7, 1);
                    ReloadOutgoingY(value, 0);
                    ClearDetailSlots(value);
                    previous = EmitBranchCall(subtract, previous);
                    ReloadOutgoingY(6, 1);
                    previous = EmitBranchCall(stage.DisplayLeft, previous);
                    owner.Op(Swap, YRegisterTag, 7);
                    owner.Operand(XRegisterTag, 0);
                    ReloadOutgoingY(6, 1);
                }
                else
                {
                    ReloadOutgoingY(6, 1);
                    ReloadOutgoingY(value, 0);
                    ClearDetailSlots(value);
                    previous = EmitBranchCall(stage.DisplayLeft, previous);
                    ReloadOutgoingY(7, 2);
                    SaveOutgoingX(0, 2);
                    ReloadOutgoingY(6, 1);
                    owner.MoveToX0(XRegisterTag, 2);
                }

                previous = EmitBranchCall(stage.DisplayRight, previous);
                EmitOwnedRecordHeap(3 + (extra ? 8 : 6) * ConsHeapWords, 1);
                EmitWindowSingleton(XRegisterTag, 0, 0);
                EmitDigitCons(YRegisterTag, extra ? 7 : 2);
                EmitDigitCons(YRegisterTag, 0);
                EmitDigitCons(YRegisterTag, 1);
                EmitDigitCons(YRegisterTag, 8);
                if (extra)
                {
                    EmitDigitCons(YRegisterTag, 9);
                    EmitDigitCons(YRegisterTag, 2);
                }

                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(stage.Tag.Name)), (XRegisterTag, 0));
                EmitRecordCons(YRegisterTag, acc);
                SaveOutgoingX(0, acc);
                Mark(sequence);
                ReloadOutgoingY(3, 1);
                if (extra)
                    ClearDetailSlots(7);

                ReloadOutgoingY(vector, 0);
                previous = EmitBranchCall(stage.Merge, previous);
                previous = EmitBranchCall(stage.Detect, previous);
                EmitBooleanSelector(update, skip, failedSeries);
                if (extra)
                {
                    EmitOwnedRecordHeap(4, 0);
                    owner.EmitTagMatchTuple(
                        0,
                        (AtomTag, owner.Intern(stage.Kind.Name)),
                        (YRegisterTag, 2),
                        (YRegisterTag, 9)
                    );
                }

                ReloadOutgoingY(0, 5);
                ReloadOutgoingY(1, 4);
                if (!extra)
                    ReloadOutgoingY(3, 2);

                ReloadOutgoingY(6, 6);
                ReloadOutgoingY(8, 3);
                owner.EmitConstant(stage.Seed, 7);
                if (extra)
                {
                    ReloadOutgoingY(3, 2);
                    ReloadOutgoingY(vector, 1);
                    ReloadOutgoingY(acc, 8);
                    EmitProtectedProjectionTail(stage.Extend, 11, previous);

                    return previous;
                }

                ReloadOutgoingY(acc, 8);
                ReloadOutgoingY(vector, 1);
                ClearDetailSlots(acc, vector);
                owner.EmitConstant(stage.Kind, 0);

                return EmitBranchCall(stage.Extend, previous);
            }

            BeamSourceLocation SwapAndCall(int slot, Expr.Call call, BeamSourceLocation previous)
            {
                owner.Op(Swap, YRegisterTag, slot);
                owner.Operand(XRegisterTag, 0);

                return EmitBranchCall(call, previous);
            }

            void TestPair(int slot, int failure)
            {
                owner.Op(IsTuple, LabelTag, failure);
                owner.Operand(YRegisterTag, slot);
                owner.Op(TestArity, LabelTag, failure);
                owner.Operand(YRegisterTag, slot);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            void Project(int slot, int index, int output)
            {
                owner.Op(GetTupleElement, YRegisterTag, slot);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, output);
            }

            void BadBoolean(int label, Expr.Call test)
            {
                Mark(label);
                owner.EmitConstant(Term.A(ErlangErrorReasons.BadArgument), 0);
                owner.EmitLine(CallLocation(test, location));
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 11);
            }
        }
    }
}
