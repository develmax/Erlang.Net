using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RowAction(
            Atom Selector,
            Erlang.Pattern.Variable Row,
            Erlang.Pattern.Variable Values,
            Expr Body
        )
        {
            public bool Fresh(params Erlang.Pattern.Variable[] names) => DistinctBindings([Row, Values, .. names]);
        }

        private bool ProvesTaggedAlternative(
            Expr.Call call,
            Erlang.Pattern.Variable argument,
            Atom tag,
            Atom other
        ) =>
            CanUseEntryTypeFacts() && call is { Module: null, DynamicRemote: false }
                && MatchesVariables(call.Arguments, argument) && !owner.IsDeclaredNative((call.Function, 1))
                && localFunctions.TryGetValue((call.Function, 1), out var definition)
                && ReadNestedLookupResult(definition) is { } result && result.Tag.Equals(tag) && other.Equals(result.Default);

        private bool TryEmitRowActions(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 3 || function.Clauses.Count < 2)
            {
                return false;
            }

            var partitions = new SortedDictionary<Atom, RowAction>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key },
                        Erlang.Pattern.Variable row, Erlang.Pattern.Variable values]
                    }
                    || !DistinctBindings(row, values) || !partitions.TryAdd(key, new(
                        key,
                        row,
                        values,
                        clause.Body
                    )))
                {
                    return false;
                }
            }

            var arms = partitions.Values.Reverse().ToArray();
            if (ReadRowUpdate(arms[0]) is not { } update || ReadRowValidation(arms[1], update.Result) is not { } validate)
            {
                return false;
            }

            var reads = new List<(Atom Tag, int Size, Action<int> Emit)>();
            foreach (var arm in arms.Skip(2))
            {
                if (ReadRowFetch(arm) is not { } fetch)
                {
                    return false;
                }
                reads.Add((arm.Selector, fetch.Size, fetch.Emit));
            }

            // Reserve the shared success continuation before the read-only
            // partitions, then place failure exits in source evaluation order.
            var writeLabels = Enumerable.Range(0, 4).Select(_ => Label()).ToArray();
            var testLabels = Enumerable.Range(0, 9).Select(_ => Label()).ToArray();
            var table = new List<(Term, int)> { (arms[0].Selector, writeLabels[0]), (arms[1].Selector, testLabels[0]) };
            foreach (var read in reads)
            {
                table.Add((read.Tag, Label()));
                for (int i = 1; i < read.Size; i++)
                {
                    Label();
                }
            }
            int unmatched = Label();
            int missing = Label();
            int malformed = Label();
            owner.EmitMembershipSelect(0, failure, table.AsEnumerable().Reverse());
            update.Emit(
                writeLabels,
                testLabels[7],
                unmatched,
                missing
            );
            validate.Emit(testLabels, malformed);
            for (int i = 0; i < reads.Count; i++)
            {
                reads[i].Emit(table[i + 2].Item2);
            }
            Mark(unmatched);
            EmitCaseEnd(CaseSourceLocation(update.Choice));
            EmitRowFailure(
                missing,
                update.Match,
                XRegisterTag,
                0
            );
            EmitRowFailure(
                malformed,
                validate.Match,
                YRegisterTag,
                1
            );

            return true;
        }

        private void EmitRowFailure(
            int label,
            Expr.Match match,
            int kind,
            int index
        )
        {
            Mark(label);
            if (match.SourceLine > 0)
            {
                owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
            }
            owner.Op(BadMatch, kind, index);
        }

        private (int Size, Action<int> Emit)? ReadRowFetch(RowAction arm)
        {
            if (arm.Body is not Expr.Case
                {
                    Value: Expr.Call query, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Variable row]
                        }], Body: Expr.Call use
                    },
                    { Guard: null, Patterns: [var any], Body: var other }]
                }
                || !arm.Fresh(row) || !IsWildcard(any) || !MatchesVariables(query.Arguments, arm.Row)
                || !MatchesVariables(use.Arguments, arm.Values, row)
                || !TryResolveOrdinaryCallTarget(query, out _) || !TryResolveOrdinaryCallTarget(use, out _))
            {
                return null;
            }

            if (AttributeLiteral.TryNormalizeConstant(other, out var constant))
            {
                return (2, start =>
                {
                    Begin(start, 1);
                    Mark(start + 1);
                    owner.EmitConstant(constant, 0);
                    owner.EmitFrameReturn(1);
                }
                );
            }
            if (other is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [var key] } retry, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom found },
                        Erlang.Pattern.Variable next]
                        }], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable rows, Value: Expr.Call convert }, Expr.Call send]
                        }
                    },
                    { Guard: null, Patterns: [var fallback], Body: Expr.Call finish }]
                }
                || !arm.Fresh(next, rows) || !IsWildcard(fallback) || !AttributeLiteral.TryNormalizeConstant(key, out var initial)
                || !MatchesVariables(convert.Arguments, arm.Values) || !MatchesVariables(send.Arguments, rows, next)
                || !MatchesVariables(finish.Arguments, arm.Values)
                || new[] { retry, convert, send, finish }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            return (3, start =>
            {
                var at = Begin(start, 2);
                Mark(start + 1);
                owner.EmitConstant(initial, 0);
                at = EmitBranchCall(retry, at);
                SaveOutgoingX(0, 0);
                owner.EmitCatchTagTest(0, found.Name, start + 2);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                var restored = EmitBranchCall(convert, at);
                owner.EmitTuplePart(
                    0,
                    1,
                    1,
                    YRegisterTag
                );
                EmitBranchTail(send, 1, restored);
                Mark(start + 2);
                ReloadOutgoingY(1, 0);
                EmitBranchTail(finish, 2, at);
            }
            );

            BeamSourceLocation Begin(int start, int size)
            {
                Mark(start);
                EmitFrameAllocation(3, size);
                EmitFrameInitialization(0, size - 1);
                SaveOutgoingX(2, size - 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(query, location);
                owner.EmitCatchTagTest(0, tag.Name, start + 1);
                owner.EmitTuplePart(0, 1, 1);
                ReloadOutgoingY(size - 1, 0);
                EmitBranchTail(use, size, at);

                return at;
            }
        }

        private (Term Result, Expr.Case Choice, Expr.Match Match, Action<int[], int, int, int> Emit)? ReadRowUpdate(RowAction arm)
        {
            if (arm.Body is not Expr.Sequence
                {
                    Items: [Expr.Case
                    {
                        Value: Expr.Call check, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Literal { Value: Integer a }]
                            }], Body: var remove
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal same,
                        Erlang.Pattern.Literal { Value: Integer b }]
                            }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable fresh, Value: Expr.Call build }, var add]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }], Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom found },
                            Erlang.Pattern.Variable row]
                                    }, Value: Expr.Call lookup
                                } required,
                        Expr.Match { Pattern: Erlang.Pattern.Variable replacement, Value: Expr.Call merge }, var erase, var insert]
                            }
                        }]
                    } choice, var done]
                }
                || !tag.Equals(same.Value) || a.Value <= b.Value || !arm.Fresh(row, replacement) || !arm.Fresh(fresh)
                || !ProvesTaggedAlternative(
                    check,
                    arm.Values,
                    tag,
                    other
                ) || !MatchesVariables(build.Arguments, arm.Row, arm.Values)
                || !MatchesVariables(lookup.Arguments, arm.Row) || !MatchesVariables(merge.Arguments, row, arm.Values)
                || new[] { build, lookup, merge }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || ReadSelfEnvelope(remove) is not { } deleted || deleted.Argument != arm.Row.Name
                || ReadSelfEnvelope(add) is not { } created || created.Argument != fresh.Name
                || ReadSelfEnvelope(erase) is not { } removed || removed.Argument != arm.Row.Name
                || ReadSelfEnvelope(insert) is not { } updated || updated.Argument != replacement.Name
                || !AttributeLiteral.TryNormalizeConstant(done, out var result))
            {
                return null;
            }

            return (result, choice, required, (
                labels,
                success,
                unmatched,
                missing
            ) =>
            {
                Mark(labels[0]);
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(check, location);
                owner.Op(IsTuple, LabelTag, labels[3]);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitMembershipSelect(1, unmatched, [(b, labels[2]), (a, labels[1])]);
                Mark(labels[1]);
                EmitOwnedRecordHeap(6, 0);
                EmitSelfEnvelope(
                    deleted,
                    1,
                    YRegisterTag,
                    at,
                    [0, 1]
                );
                JumpTo(success);
                Mark(labels[2]);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([0, 1]);
                var line = EmitBranchCall(build, at);
                EmitOwnedRecordHeap(6, 1);
                EmitSelfEnvelope(
                    created,
                    0,
                    XRegisterTag,
                    line
                );
                JumpTo(success);
                Mark(labels[3]);
                ReloadOutgoingY(1, 0);
                line = EmitBranchCall(lookup, at);
                owner.EmitCatchTagTest(0, found.Name, missing);
                owner.EmitTuplePart(0, 1, 0);
                ReloadOutgoingY(0, 1);
                owner.EmitSlotKills([0]);
                line = EmitBranchCall(merge, line);
                EmitOwnedRecordHeap(6, 1);
                EmitReceiverSelf(1);
                owner.EmitTupleHeader(XRegisterTag, 2, 2);
                owner.LiteralOperand(removed.Tag);
                owner.Operand(YRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                SaveOutgoingX(0, 1);
                owner.EmitConstant(removed.Target, 0);
                owner.EmitArithmeticLine(removed.Message.SourceLine, ref line);
                owner.instructions.WriteByte(Send);
                EmitOwnedRecordHeap(6, 0);
                EmitSelfEnvelope(
                    updated,
                    1,
                    YRegisterTag,
                    line,
                    [1]
                );
                JumpTo(success);
            }
            );
        }

        private (Action<int[], int> Emit, Expr.Match Match)? ReadRowValidation(RowAction arm, Term success)
        {
            if (arm.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable exists, Value: Expr.Case
                        {
                            Value: Expr.Call lookup, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom found },
                            Erlang.Pattern.Variable ignored]
                                }], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } yes }
                            },
                            { Guard: null, Patterns: [var any], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } no } }]
                        }
                    },
                    Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom key },
                            Erlang.Pattern.Literal { Value: Integer a }]
                            }], Guard: var valid, Body: var passed
                        },
                        {
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal repeated,
                            Erlang.Pattern.Literal { Value: Integer b }]
                            }], Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso,
                                Left: var absent, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.NumericEqual,
                                    Left: Expr.Call { Function: AutoImportNames.Length } length, Right: Expr.Literal { Value: Integer count }
                                }
                            },
                            Body: var accepted
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal same, var skip] }], Body: var denied },
                        { Patterns: [Erlang.Pattern.Literal { Value: Atom other }], Guard: var present, Body: var ok },
                        {
                            Guard: null, Patterns: [var fallback], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.List
                                    {
                                        Items: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                Erlang.Pattern.Variable column, Erlang.Pattern.Variable value]
                                        }], Tail: Erlang.Pattern.Variable rest
                                    },
                                    Value: Expr.Variable source
                                } required,
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom reason }, Expr.Variable name] }]
                            }
                        }]
                    }]
                }
                || !arm.Fresh(exists, column) || !IndependentVariables(
                    [value, rest],
                    arm.Row,
                    arm.Values,
                    exists,
                    column
                )
                || !IndependentVariables([ignored], arm.Row, arm.Values) || !IsWildcard(any) || !IsWildcard(skip) || !IsWildcard(fallback)
                || a.Value <= b.Value || !key.Equals(repeated.Value) || !key.Equals(same.Value)
                || !ProvesTaggedAlternative(
                    query,
                    arm.Values,
                    key,
                    other
                )
                || !MatchesVariables(lookup.Arguments, arm.Row) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !MatchesVariables(length.Arguments, arm.Values) || !owner.ResolvesErlangBif(length)
                || !Check(valid, yes, exists) || !Check(present, yes, exists) || !Check(absent, no, exists)
                || !AttributeLiteral.TryNormalizeConstant(denied, out var error) || !Same(passed) || !Same(accepted) || !Same(ok)
                || name.Name != column.Name || arm.Values.Name != source.Name)
            {
                return null;
            }

            return ((labels, malformed) =>
            {
                Mark(labels[0]);
                EmitFrameAllocation(3, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(2, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(lookup, location);
                owner.EmitCatchTagTest(0, found.Name, labels[1]);
                owner.EmitConstant(yes, 0, YRegisterTag);
                JumpTo(labels[2]);
                Mark(labels[1]);
                owner.EmitConstant(no, 0, YRegisterTag);
                Mark(labels[2]);
                ReloadOutgoingY(1, 0);
                EmitBranchCall(query, at);
                owner.Op(IsTuple, LabelTag, labels[6]);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitMembershipSelect(0, labels[5], [(b, labels[4]), (a, labels[3])]);
                Mark(labels[3]);
                Test(ExactEqualTest, labels[5]);
                JumpTo(labels[7]);
                Mark(labels[4]);
                Test(ExactNotEqualTest, labels[5]);
                owner.Op(GcBifOne, LabelTag, labels[5]);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Op(ExactNotEqualTest, LabelTag, labels[7]);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    OtpSizeUpperBound
                );
                owner.LiteralOperand(count);
                Mark(labels[5]);
                owner.EmitConstant(error, 0);
                owner.EmitFrameReturn(2);
                Mark(labels[6]);
                Test(ExactEqualTest, labels[8]);
                Mark(labels[7]);
                owner.EmitConstant(success, 0);
                owner.EmitFrameReturn(2);
                Mark(labels[8]);
                owner.Op(IsNonemptyList, LabelTag, malformed);
                owner.Operand(YRegisterTag, 1);
                owner.Op(GetHead, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleCheck(0, 2, malformed);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, 0, 0);
                EmitLookupTag(reason, 0);
                owner.EmitFrameReturn(2);
            }, required);

            bool Same(Expr expression) => AttributeLiteral.TryNormalizeConstant(expression, out var constant) && success.Equals(constant);

            static bool Check(Expr? guard, Atom expected, Erlang.Pattern.Variable binding) =>
                guard is Expr.Binary
                {
                    Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                    Left: Expr.Variable tested, Right: Expr.Literal literal
                }
                    && binding.Name == tested.Name && expected.Equals(literal.Value);

            void Test(byte instruction, int failure)
            {
                owner.Op(instruction, LabelTag, failure);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(yes);
            }
        }
    }
}
