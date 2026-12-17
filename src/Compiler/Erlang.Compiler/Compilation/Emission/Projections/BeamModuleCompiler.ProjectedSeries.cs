using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Once a nonempty list has been proved, tl/1 cannot raise. Keep the
        // original pair alive and use the projection at its last use. Move
        // construction of a fresh head across ++ but never move the conversions.
        private sealed record ProjectedSeries(
            EventRecord Record,
            Expr.Call Collect,
            int Data,
            Expr.Call First,
            int Key,
            int Kept,
            Expr.Call Second,
            int Source,
            Expr.Binary Append,
            Expr.Call Recur,
            Term? State
        );

        private ProjectedSeries? ReadProjectedSeries(
            FunctionDefinition function,
            Clause row,
            Erlang.Pattern.Variable source,
            Erlang.Pattern.Variable context,
            HashSet<string> bound,
            string? cursor
        )
        {
            if (row.Patterns is not [var tuple] || ReadEventRecord(tuple) is not { Alias: null } shape
                || shape.Fields.Keys.Any(bound.Contains)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable value] },
                        Value: Expr.Call { Arguments: [Expr.Variable data, var seed] } collect
                    },
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Append,
                        Left: Expr.List
                        {
                            Items: [Expr.Tuple
                            {
                                Items: [
                                Expr.Call { Arguments: [Expr.Variable key] } first,
                                Expr.Variable kept, Expr.Call { Arguments: [Expr.Variable input] } second, Expr.Variable scalar
                            ]
                            }],
                            Tail: { } tail
                        },
                        Right: Expr.Call { Arguments: [Expr.Variable next, Expr.Variable retained, var advance] } recur
                    } append
                ]
                } || !IsNilExpression(seed)
                || !HasOrdinaryClosedTryTarget(collect) || ReadPairSeries(localFunctions[(collect.Function, 2)]) is null
                || !shape.Fields.TryGetValue(data.Name, out int d) || !shape.Fields.TryGetValue(key.Name, out int k)
                || !shape.Fields.TryGetValue(kept.Name, out int p) || !shape.Fields.TryGetValue(input.Name, out int s)
                || !TryResolveOrdinaryCallTarget(first, out var map) || !TryResolveOrdinaryCallTarget(second, out var convert)
                || !DistinctBindings(list, value) || shape.Fields.ContainsKey(list.Name) || shape.Fields.ContainsKey(value.Name)
                || bound.Contains(list.Name) || bound.Contains(value.Name)
                || scalar.Name != value.Name || !IsDirectStateBif(tail, AutoImportNames.Tl, list.Name)
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || next.Name != source.Name || retained.Name != context.Name)
            {
                return null;
            }

            Term? state = null;
            if (cursor is null)
            {
                if (!TryFoldSourceConstant(advance, out var literal))
                {
                    return null;
                }
                state = literal;
            }
            else if (advance is not Expr.Variable variable || variable.Name != cursor)
            {
                return null;
            }

            return new(
                shape,
                collect,
                d,
                first with { Module = map },
                k,
                p,
                second with { Module = convert },
                s,
                append,
                recur,
                state
            );
        }

        private void EmitProjectedSeries(ProjectedSeries plan, BeamSourceLocation at)
        {
            bool advanced = plan.State is null;
            if (advanced)
            {
                owner.EmitTuplePart(0, plan.Data, 0);
            }
            else
            {
                EmitSavedRecordField(2, plan.Data, 0);
            }
            owner.EmitConstant(Nil.Value, 1);
            if (!advanced)
            {
                EmitFrameInitialization(3, 4);
            }

            at = EmitBranchCall(plan.Collect, at);
            EmitRangeProjection(0, 1, advanced ? 6 : 3);
            EmitSavedRecordField(2, plan.Key, 1);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(plan.First, at);
            EmitSavedRecordField(2, plan.Source, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(plan.Second, at);
            EmitSavedRecordField(1, 0, 1);
            owner.Op(GetTail, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 1);

            if (advanced)
            {
                ReloadOutgoingY(4, 1);
                ReloadOutgoingY(5, 3);
                SaveOutgoingX(0, 5);
                ReloadOutgoingY(3, 2);
            }
            else
            {
                owner.Op(Swap, YRegisterTag, 5);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(4, 1);
                owner.EmitConstant(plan.State!, 2);
            }
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            if (advanced)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(2, 5);
                owner.MoveToX0(XRegisterTag, 3);
            }
            else
            {
                EmitRangeTrim(1, 5);
            }

            at = EmitBranchCall(plan.Recur, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(advanced ? 1 : 0, 0);
            if (advanced)
            {
                EmitFrameInitialization(1, 2);
            }
            else
            {
                EmitRangeTrim(1, 4);
            }

            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(5 + ConsHeapWords, 1);
            EmitSavedRecordField(0, plan.Kept, 1);
            owner.EmitTupleHeader(XRegisterTag, 4, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(YRegisterTag, advanced ? 4 : 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(advanced ? 5 : 4);
        }

        private bool IsSeriesContinuation(
            Expr expression,
            FunctionDefinition function,
            Erlang.Pattern.Variable source,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable cursor
        ) => expression is Expr.Call call && call.Function == function.Name
            && MatchesVariables(
                call.Arguments,
                source,
                context,
                cursor
            ) && HasOrdinaryClosedTryTarget(call);

        private static bool AcceptsFreshDiscards(HashSet<string> names, params Erlang.Pattern[] fields)
        {
            var seen = new HashSet<string>(names, StringComparer.Ordinal);
            foreach (var field in fields)
            {
                if (!IsEffectWildcard(field) && (field is not Erlang.Pattern.Variable variable || !seen.Add(variable.Name)))
                {
                    return false;
                }
            }

            return true;
        }

        private sealed record ProtectedSeries(
            Expr.Case Choice,
            Expr.Call Read,
            Atom Success,
            Atom Skip,
            Atom Done,
            Expr.Call Decode,
            ProjectedSeries Series,
            Expr.Call Continue
        );

        private ProtectedSeries? ReadProtectedSeries(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable context, Erlang.Pattern.Variable locationInput],
                    Body: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable item, Erlang.Pattern.Variable cursor
                                ]
                            }],
                            Body: Expr.Try
                            {
                                After: null, Body: Expr.Call decode,
                                Clauses: [{ Guard: null } value, { Guard: null, Patterns: [var other], Body: Expr.Call resume }],
                                Catches: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var reason, var stack] }], Body: var caught }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom skip }, var unused, Erlang.Pattern.Variable following
                                ]
                            }], Body: var ignored
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom done }, var last] }],
                            Body: var nil
                        }
                        ]
                    } choice
                }
            ] || !DistinctBindings(
                source,
                context,
                locationInput,
                item,
                cursor
            ) || !IsNilExpression(nil) || skip.Equals(success)
                || !MatchesVariables(read.Arguments, source, locationInput) || !TryResolveOrdinaryCallTarget(read, out var module)
                || !MatchesVariables(decode.Arguments, item) || !TryResolveOrdinaryCallTarget(decode, out var transform)
                || !IsSeriesContinuation(
                    resume,
                    function,
                    source,
                    context,
                    cursor
                )
                || !IsSeriesContinuation(
                    caught,
                    function,
                    source,
                    context,
                    cursor
                )
                || !IsSeriesContinuation(
                    ignored,
                    function,
                    source,
                    context,
                    following
                ))
            {
                return null;
            }

            var names = new HashSet<string>([source.Name, context.Name, locationInput.Name], StringComparer.Ordinal);
            if (!AcceptsFreshDiscards(names, last) || !AcceptsFreshDiscards(names, unused, following) || IsWildcard(following)
                || !BindOnce(names, item, cursor) || !AcceptsFreshDiscards(names, other)
                || !AcceptsFreshDiscards(
                    names,
                    kind,
                    reason,
                    stack
                )
                || ReadProjectedSeries(
                    function,
                    value,
                    source,
                    context,
                    names,
                    cursor.Name
                ) is not { } series)
            {
                return null;
            }

            return new(
                choice,
                read with { Module = module },
                success,
                skip,
                done,
                decode with { Module = transform },
                series,
                resume
            );
        }

        private void EmitSeriesContinuation(Expr.Call resume, BeamSourceLocation at, int frame)
        {
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(5, 0);
            EmitPreparedFrameTail(new EntryCall(
                resume,
                null,
                [],
                []
            ), at, frame);
        }

        private bool TryEmitProtectedSeries(FunctionDefinition function)
        {
            if (ReadProtectedSeries(function) is not { } plan)
            {
                return false;
            }

            int item = Label();
            int decode = Label();
            int caught = Label();
            int resume = Label();
            int done = Label();
            int failure = Label();
            EmitFrameAllocation(3, 7);
            owner.EmitSlotKills([0, 1, 2, 3, 6]);
            SaveOutgoingX(1, 4);
            SaveOutgoingX(0, 5);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(plan.Read, location);
            owner.EmitTupleArityDispatch(failure, [(2, done), (3, item)]);
            Mark(item);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 2, 3);
            EmitAtomMatrixSelection(1, failure, new[] { (plan.Success, decode), (plan.Skip, resume) }.OrderBy(p => p.Item1, AtomDispatchOrder));
            Mark(decode);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(TryEnter, YRegisterTag, 6);
            owner.Operand(LabelTag, caught);
            at = EmitBranchCall(plan.Decode, at);
            SaveOutgoingX(0, 2);
            owner.Op(TryEnd, YRegisterTag, 6);
            owner.EmitRecordTest(
                resume,
                XRegisterTag,
                0,
                plan.Series.Record.Tag,
                plan.Series.Record.Count
            );
            EmitProjectedSeries(plan.Series, at);

            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 6);
            EmitSeriesContinuation(plan.Continue, at, 7);
            Mark(resume);
            EmitSeriesContinuation(plan.Continue, at, 7);
            Mark(done);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.Done.Name, failure);
            owner.EmitConstant(Nil.Value, 0);
            owner.EmitFrameReturn(7);
            Mark(failure);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));

            return true;
        }
    }
}
