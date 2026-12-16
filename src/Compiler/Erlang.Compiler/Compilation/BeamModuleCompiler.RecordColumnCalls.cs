using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecordColumnCall(Expr.Call Call, Term Position, Expr.RecordAccess Column);

        private RecordColumnCall? ReadRecordColumnCall(
            Expr.Call call,
            string key,
            string source,
            Expr.RecordAccess? required = null
        )
        {
            if (call.Arguments is not [Expr.Variable input, Expr.Literal position, Expr.RecordAccess { Value: Expr.Variable record } column, ..]
                || input.Name != key || record.Name != source || column.Index < 1 || column.Index >= column.Arity
                || column.Arity >= RecordUpdateArityLimit || required is not null && !SameField(column, required)
                || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }

            return new(call with { Module = module }, position.Value, column);
        }

        private static bool WritesColumn(Expr.RecordUpdate update, Expr.RecordAccess column) =>
            update is { Value: Expr.Variable target, Fields: [var change] } && column.Value is Expr.Variable read
            && target.Name == read.Name && update.Name == column.Name && update.Arity == column.Arity && change.Index == column.Index;

        private BeamSourceLocation EmitColumnCall(
            RecordColumnCall step,
            int sourceTag,
            int source,
            int keyTag,
            int key,
            BeamSourceLocation at
        )
        {
            owner.EmitTuplePart(
                source,
                step.Column.Index,
                2,
                sourceTag
            );
            owner.EmitConstant(step.Position, 1);
            if (keyTag != XRegisterTag || key != 0)
            {
                owner.MoveRegister(
                    keyTag,
                    key,
                    XRegisterTag,
                    0
                );
            }

            return EmitBranchCall(step.Call, at);
        }

        private void EmitColumnMatch(
            EventRecord row,
            string key,
            int slot,
            int expected,
            int failure
        )
        {
            EmitRangeProjection(0, 1, slot);
            owner.EmitRecordTest(
                failure,
                YRegisterTag,
                slot,
                row.Tag,
                row.Count
            );
            EmitSavedRecordField(slot, row.Fields[key], 1);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, expected);
        }

        private bool TryEmitRecordColumnCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable a, Erlang.Pattern.Variable state, Erlang.Pattern.Variable b],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments.Count: 3 } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var record] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable revised, Value: Expr.Call
                                    {
                                        Arguments: [_, _, _, Expr.RecordUpdate
                                        {
                                            Value: Expr.Variable basis, Fields: [
                                            {
                                                Value: Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Append, Left: Expr.Variable list,
                                                    Right: Expr.List
                                                    {
                                                        Tail: null,
                                                        Items: [Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second] }]
                                                    }
                                                } append
                                            } change]
                                        } update]
                                    } replace
                                },
                                        Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom output }, Expr.RecordUpdate
                                    {
                                        Fields: [{ Value: Expr.Variable payload }]
                                    } result]
                                }
                                    ]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom none }], Body: Expr.Literal returned }
                        ]
                    } choice
                }
            ]
                || ReadRecordColumnCall(read, key.Name, state.Name) is not { } find
                || ReadRecordColumnCall(
                    replace,
                    key.Name,
                    state.Name,
                    find.Column
                ) is not { } write
                || !WritesColumn(result, find.Column) || !none.Equals(returned.Value) || payload.Name != revised.Name
                || ReadEventRecord(record) is not { Alias: { } identity, Fields.Count: 2 } matched
                || !DistinctBindings(
                    key,
                    a,
                    state,
                    b,
                    identity,
                    revised,
                    new Erlang.Pattern.Variable(list.Name)
                )
                || identity.Name != basis.Name || !matched.Fields.ContainsKey(key.Name)
                || !matched.Fields.TryGetValue(list.Name, out int field) || field != change.Index
                || update.Name != matched.Tag.Name || update.Arity != matched.Count || update.Arity >= RecordUpdateArityLimit
                || !(first.Name == b.Name && second.Name == a.Name || first.Name == a.Name && second.Name == b.Name))
            {
                return false;
            }

            int other = Label();
            int mismatch = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                2,
                Term.A(find.Column.Name),
                find.Column.Arity
            );
            EmitBranchFrame(4, 1);
            var at = EmitColumnCall(
                find,
                XRegisterTag,
                2,
                XRegisterTag,
                0,
                location
            );
            EmitCheckedPairSelector(tag, other, mismatch);
            EmitColumnMatch(
                matched,
                key.Name,
                0,
                4,
                mismatch
            );
            EmitOwnedRecordHeap(5, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, first.Name == b.Name ? 1 : 3);
            owner.Operand(YRegisterTag, second.Name == b.Name ? 1 : 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            EmitSavedRecordField(0, field, 0);
            owner.EmitSlotKills([1, 3]);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(matched.Count + 1, 1);
            EmitOwnedRecordUpdate(
                matched.Count,
                YRegisterTag,
                0,
                3,
                [(field, XRegisterTag, 0, null)],
                operandType: ProperListTypeBits,
                forceCopy: true
            );
            EmitSavedRecordField(2, write.Column.Index, 2);
            owner.EmitConstant(write.Position, 1);
            ReloadOutgoingY(4, 0);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 1);
            EmitBranchCall(write.Call, at);
            EmitOwnedRecordHeap(result.Arity + 4, 1);
            EmitOwnedRecordUpdate(
                result.Arity,
                YRegisterTag,
                0,
                0,
                [(find.Column.Index, XRegisterTag, 0, null)]
            );
            EmitWrappingPair(output, 0);
            owner.EmitFrameReturn(1);
            Mark(other);
            owner.EmitAtomTest(0, none.Name, mismatch);
            owner.EmitFrameReturn(5);
            Mark(mismatch);
            EmitCaseEnd(CaseSourceLocation(choice));
            Mark(invalid);
            owner.Op(BadRecord, XRegisterTag, 2);

            return true;
        }
    }
}
