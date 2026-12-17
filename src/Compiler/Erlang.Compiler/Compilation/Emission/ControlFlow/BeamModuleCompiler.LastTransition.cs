using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CounterEdit(
            Expr.Call Step,
            Expr.Binary Add,
            Integer Increment,
            Term Tag,
            int Result
        );
        private sealed record LastTransition(
            Integer First,
            Integer Low,
            Integer High,
            Expr.Call Init,
            Expr.Call Push,
            int Read,
            CounterEdit Start,
            CounterEdit Continue,
            Term Empty,
            EventRecord Error,
            int Code,
            Integer One,
            Integer Two,
            Atom Outer,
            Term Inner,
            Expr.Call Tail,
            Term Default
        );

        private CounterEdit? ReadCounterEdit(
            Expr expression,
            BranchRecord state,
            string count,
            Erlang.Pattern.Variable value,
            Expr.Call step
        )
        {
            if (expression is not Expr.Tuple
                {
                    Items: [Expr.Literal tag, Expr.RecordUpdate
                    {
                        Value: Expr.Variable original, Fields: [
                        {
                            Index: var position, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus,
                                Left: Expr.Variable input, Right: Expr.Literal { Value: Integer increment }
                            } add
                        },
                        { Index: var slot, Value: Expr.Variable result }]
                    } update]
                }
                || position != state.Position || position >= slot || original.Name != state.Alias.Name || count != input.Name
                || state.Tag.Name != update.Name || state.Arity != update.Arity || result.Name != value.Name || !ReturnsLiteralPair(step))
            {
                return null;
            }

            return new(
                step,
                add,
                increment,
                tag.Value,
                slot
            );
        }

        private static bool IsThreadedEdit(
            Expr expression,
            BranchRecord state,
            int field,
            string name
        ) =>
            expression is Expr.RecordUpdate { Value: Expr.Variable input, Fields: [{ Index: var slot, Value: Expr.Variable value }] } update
                && input.Name == state.Alias.Name && state.Tag.Name == update.Name && update.Arity == state.Arity && slot == field && name == value.Name;

        private LastTransition? ReadLastTransition(CheckedLast row)
        {
            if (row.State.Field is not Erlang.Pattern.Variable count || row.Branches is not [
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                    Guard: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable key, Right: Expr.Literal { Value: Integer first } },
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Call init },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable b, Value: Expr.Call
                            {
                                Arguments: [Expr.RecordAccess { Value: Expr.Variable source } read, var firstEdit]
                            } push
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable c, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable arg, var secondEdit]
                            } apply
                        }, var initial]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable from, Right: Expr.Literal { Value: Integer low } },
                        Right: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable to, Right: Expr.Literal { Value: Integer high } }
                    },
                    Body: Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call step }, var continued] }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var empty },
                {
                    Patterns: [var pattern], Guard: Expr.GuardAlternatives
                    {
                        Items: [
                        Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable one, Right: Expr.Literal { Value: Integer x } },
                        Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable two, Right: Expr.Literal { Value: Integer y } }]
                    },
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom outer }, Expr.Tuple
                        {
                            Items: [Expr.Literal inner, Expr.Variable code]
                        }]
                    }
                },
                { Guard: null, Patterns: [var whole], Body: Expr.Call tail },
                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var fallback }]
                || count.Name != key.Name || count.Name != from.Name || count.Name != to.Name
                || !DistinctBindings([.. row.Scope, a, b, c]) || !DistinctBindings([.. row.Scope, value])
                || !MatchesVariables(init.Arguments, row.State.Alias) || !ReturnsLiteralPair(init) || !ReturnsLiteralPair(push)
                || source.Name != row.State.Alias.Name || read.Name != row.State.Tag.Name || read.Arity != row.State.Arity
                || !IsThreadedEdit(
                    firstEdit,
                    row.State,
                    read.Index,
                    a.Name
                ) || !IsThreadedEdit(
                    secondEdit,
                    row.State,
                    read.Index,
                    b.Name
                )
                || arg.Name != row.Scope[0].Name || !MatchesVariables(step.Arguments, row.Scope[0], row.State.Alias)
                || ReadCounterEdit(
                    initial,
                    row.State,
                    count.Name,
                    c,
                    apply
                ) is not { } start
                || ReadCounterEdit(
                    continued,
                    row.State,
                    count.Name,
                    value,
                    step
                ) is not { } next
                || TermOrderLowerBound(low) is null || TermOrderLowerBound(high) is null || high.Value < low.Value
                || low.Value + next.Increment.Value < long.MinValue || high.Value + next.Increment.Value > long.MaxValue
                || !TryFoldSourceConstant(empty, out var nil) || !TryFoldSourceConstant(fallback, out var alternative)
                || ReadEventRecord(pattern) is not { Alias: { } binding, Fields.Count: 1 } special
                || !special.Fields.TryGetValue(code.Name, out int index) || one.Name != code.Name || two.Name != code.Name
                || ReadEventRecord(whole) is not { Alias: { } saved, Fields.Count: 0 } record || !special.Tag.Equals(record.Tag) || special.Count != record.Count
                || !DistinctBindings([.. row.Scope, binding, new Erlang.Pattern.Variable(code.Name)]) || !DistinctBindings([.. row.Scope, saved])
                || !IndependentVariables([ignored], row.Scope) || !MatchesVariables(
                    tail.Arguments,
                    row.Scope[0],
                    row.Scope[1],
                    row.State.Alias,
                    saved
                )
                || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return null;
            }

            return new(
                first,
                low,
                high,
                init,
                push,
                read.Index,
                start,
                next,
                nil,
                special,
                index,
                x,
                y,
                outer,
                inner.Value,
                tail,
                alternative
            );
        }

        private void EmitCounterEdit(
            CounterEdit edit,
            CheckedLast row,
            int stateSlot,
            BeamSourceLocation at,
            LastTransition? range = null
        )
        {
            owner.EmitArithmeticLine(edit.Add.SourceLine, ref at);
            EmitCheckedArithmetic(edit.Add.Operator, 1);
            if (range is null)
            {
                owner.Operand(YRegisterTag, 1 - stateSlot);
            }
            else
            {
                owner.EmitTypedRegister(
                    1 - stateSlot,
                    NumberTypeBits,
                    (long)range.Low.Value,
                    (long)range.High.Value,
                    registerTag: YRegisterTag
                );
            }
            owner.LiteralOperand(edit.Increment);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(row.State.Arity + 4, 2);
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, row.State.Arity);
            owner.EmitTypedRegister(stateSlot, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, row.State.Position + 1);
            if (range is null)
            {
                owner.EmitTypedRegister(1, NumberTypeBits);
            }
            else
            {
                owner.EmitTypedRegister(
                    1,
                    NumberTypeBits,
                    (long)(range.Low.Value + edit.Increment.Value),
                    (long)(range.High.Value + edit.Increment.Value)
                );
            }
            owner.Operand(BeamWire.UnsignedTag, edit.Result + 1);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(edit.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
        }

        private bool TryEmitCheckedLastDispatch(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [var first, var second]
                || ReadCheckedLast(first) is not
                {
                    State.Field: Erlang.Pattern.Literal { Value: Atom marker },
                    Check: Expr.Literal { Value: Atom expected }
                } initial
                || ReadCheckedLast(second) is not
                {
                    State.Field: Erlang.Pattern.Variable count, Check: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable value, Right: Expr.Literal threshold
                    }
                } current
                || !initial.Outer.Equals(current.Outer) || initial.Width != current.Width || initial.Nested != current.Nested
                || !initial.Inner.Equals(current.Inner) || initial.Count != current.Count || initial.Flag != current.Flag || initial.List != current.List
                || !initial.State.Tag.Equals(current.State.Tag) || initial.State.Arity != current.State.Arity || value.Name != count.Name
                || ReadTupleCommit(initial) is not { } commit || ReadLastTransition(current) is not { } next)
            {
                return false;
            }
            int[] branches = Enumerable.Range(0, 9).Select(_ => Label()).ToArray();
            int scalar = Label();
            int empty = Label();
            int wrong = Label();
            int reject = Label();
            int known = Label();
            int special = Label();
            int forward = Label();
            int check = Label();
            int increment = Label();
            int range = Label();
            int exceeded = Label();
            int unexpected = Label();
            int invalid = Label();
            int tryCase = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                initial.Outer,
                initial.Width
            );
            owner.EmitTuplePart(1, initial.Nested, 3);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                3,
                initial.Inner,
                initial.Count
            );
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                2,
                initial.State.Tag,
                initial.State.Arity
            );
            owner.EmitTuplePart(2, initial.State.Position, 4);
            owner.EmitTuplePart(3, initial.Flag, 3);
            owner.EmitTuplePart(1, initial.List, 5);
            owner.EmitAtomTest(4, marker.Name, known);
            owner.EmitAtomTest(3, expected.Name, reject);
            EmitFrameAllocation(6, 7);
            owner.EmitSlotKills([0, 1, 2, 6]);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            SaveOutgoingX(0, 5);
            EmitLastTuple(
                initial,
                scalar,
                empty,
                wrong,
                commit.Tag,
                commit.Width,
                true
            );
            EmitLookupCommit(
                commit,
                tryCase,
                wrong,
                CallLocation(initial.Last, location),
                branches
            );
            Mark(scalar);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.False, wrong);
            Mark(empty);
            owner.EmitConstant(commit.Empty, 0);
            owner.EmitFrameReturn(7);
            Mark(wrong);
            owner.EmitConstant(commit.Error, 0);
            owner.EmitFrameReturn(7);
            Mark(reject);
            EmitLiteralRaise(initial.Reject, null);

            Mark(known);
            owner.EmitTuplePart(2, current.State.Position, 4);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Less, 2));
            owner.LiteralOperand(threshold.Value);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 6);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 3);
            owner.EmitTypedRegister(6, AtomTypeBits);
            EmitFrameAllocation(6, 4);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            EmitLastTuple(
                current,
                check,
                increment,
                unexpected,
                next.Error.Tag,
                next.Error.Count,
                false
            );
            owner.EmitTuplePart(0, next.Code, 1);
            owner.Op(NumericNotEqualTest, LabelTag, special);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(next.One);
            owner.Op(NumericEqualTest, LabelTag, forward);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(next.Two);
            Mark(special);
            EmitOwnedRecordHeap(6, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(next.Inner);
            owner.Operand(XRegisterTag, 1);
            EmitWrappingPair(next.Outer, 0);
            owner.EmitFrameReturn(4);
            Mark(forward);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(3, 0);
            EmitRetiredBranch(next.Tail, 4, CallLocation(current.Last, location));

            Mark(check);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.False, unexpected);
            Mark(increment);
            owner.Op(NumericEqualTest, LabelTag, range);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(next.First);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 3);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(next.Init, location);
            Replace();
            owner.EmitTuplePart(
                0,
                next.Read,
                0,
                YRegisterTag
            );
            at = EmitBranchCall(next.Push, at);
            Replace();
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(next.Start.Step, at);
            EmitCounterEdit(
                next.Start,
                current,
                1,
                at
            );
            Mark(range);
            owner.Op(IsGreaterOrEqual, LabelTag, exceeded);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(next.Low);
            owner.Op(IsGreaterOrEqual, LabelTag, exceeded);
            owner.LiteralOperand(next.High);
            owner.EmitTypedRegister(
                0,
                AnyTypeBits,
                lower: (long)next.Low.Value,
                registerTag: YRegisterTag
            );
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(3, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            at = EmitBranchCall(next.Continue.Step, location);
            EmitCounterEdit(
                next.Continue,
                current,
                0,
                at,
                next
            );
            Mark(exceeded);
            owner.EmitConstant(next.Empty, 0);
            owner.EmitFrameReturn(4);
            Mark(unexpected);
            owner.EmitConstant(next.Default, 0);
            owner.EmitFrameReturn(4);
            Mark(invalid);
            EmitLiteralRaise(current.Reject, null);
            Mark(tryCase);
            owner.EmitLine(CallLocation(commit.Decode.Query, location));
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;

            void Replace()
            {
                EmitOwnedRecordHeap(current.State.Arity + 1, 1);
                EmitOwnedRecordUpdate(
                    current.State.Arity,
                    YRegisterTag,
                    0,
                    1,
                    [(next.Read, XRegisterTag, 0, null)],
                    operandType: TupleTypeBits
                );
            }
        }
    }
}
