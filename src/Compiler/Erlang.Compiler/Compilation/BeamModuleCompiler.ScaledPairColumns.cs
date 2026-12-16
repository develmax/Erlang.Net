using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ScaledColumns(
            Expr.Call First,
            Expr.Call Second,
            Expr.Call Last,
            Expr.Binary ScaleFirst,
            Expr.Binary ScaleSecond,
            Expr.Binary Sum,
            Expr.Binary Total,
            Expr.Call Fetch,
            Expr.Call Project,
            Expr.Binary Combine
        );

        private bool ReadPairDigits(Expr.Call call, Erlang.Pattern.Variable[] cells, int index) =>
            call is { Function: AutoImportNames.ListToInteger, Arguments: [Expr.List { Tail: null } list] }
                && owner.ResolvesErlangBif(call) && MatchesVariables(list.Items, cells[index], cells[index + 1]);

        private ScaledColumns? ReadScaledColumns(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.List { Items.Count: 6, Tail: null } input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus,
                                Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus,
                                    Left: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Multiply, Left: Expr.Call first,
                                        Right: Expr.Literal { Value: Integer }
                                    } scaleFirst,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Multiply, Left: Expr.Call second,
                                        Right: Expr.Literal { Value: Integer }
                                    } scaleSecond
                                } sum, Right: Expr.Call last
                            } total
                        },
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Call
                            {
                                Arguments: [
                            Expr.Call { Arguments.Count: 0 } fetch]
                            } project, Right: Expr.Variable result
                        } combine]
                    }
                }
                || !IndependentVariables(input.Items, saved) || input.Items.Any(IsWildcard) || IsWildcard(saved) || result.Name != saved.Name
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryResolveOrdinaryCallTarget(project, out _))
            {
                return null;
            }

            var cells = input.Items.Cast<Erlang.Pattern.Variable>().ToArray();

            return ReadPairDigits(first, cells, 0) && ReadPairDigits(second, cells, 2) && ReadPairDigits(last, cells, 4)
                ? new(
                    first,
                    second,
                    last,
                    scaleFirst,
                    scaleSecond,
                    sum,
                    total,
                    fetch,
                    project,
                    combine
                ) : null;
        }

        // The final pair is consumed intact, so validate its spine without
        // extracting either element. X3 keeps the original suffix.
        private void EmitPairColumns(
            int count,
            int failure,
            int? shorter = null,
            int shorterWidth = 0
        )
        {
            for (int i = 0; i < count; ++i)
            {
                int cursor = i == 0 ? 1 : i == count - 1 ? count + 1 : 3;
                int miss = shorter.HasValue && i == shorterWidth ? shorter.Value : failure;
                owner.EmitNonemptyList(cursor, miss);
                if (i >= count - 2)
                {
                    owner.Op(GetTail, XRegisterTag, cursor);
                    owner.Operand(XRegisterTag, count + 1);
                }
                else
                {
                    owner.EmitListParts(
                        cursor,
                        XRegisterTag,
                        i == 0 ? 2 : i + 3,
                        XRegisterTag,
                        3
                    );
                }
            }
            owner.EmitNilTest(XRegisterTag, count + 1, failure);
        }

        private void SavePairColumns(int count, int offset)
        {
            SaveOutgoingX(count, offset);
            SaveOutgoingX(3, offset + 1);
            for (int i = count - 1; i >= 5; --i)
            {
                SaveOutgoingX(i, offset + count + 1 - i);
            }
        }

        private void EmitColumnPair(
            int tag,
            int left,
            int right,
            int target
        )
        {
            EmitBranchCons(() => owner.Operand(tag, right), null, target);
            EmitBranchCons(() => owner.Operand(tag, left), target, target);
        }

        private void EmitScaledColumns(ScaledColumns plan, int failure)
        {
            EmitPairColumns(6, failure);
            EmitFrameAllocation(7, 4, 2 * ConsHeapWords);
            EmitFrameInitialization(0, 1);
            SavePairColumns(6, 1);
            EmitColumnPair(
                XRegisterTag,
                2,
                4,
                0
            );
            var at = EmitBranchCall(plan.First, location);
            Scale(plan.ScaleFirst, YRegisterTag);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitColumnPair(
                YRegisterTag,
                3,
                1,
                0
            );
            owner.EmitSlotKills([1, 3]);
            at = EmitBranchCall(plan.Second, at);
            Scale(plan.ScaleSecond, XRegisterTag);
            Add(plan.Sum, 3);
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(3, 1);
            at = EmitBranchCall(plan.Last, at);
            Add(plan.Total, 0);
            at = EmitBranchCall(plan.Fetch, at);
            at = EmitBranchCall(plan.Project, at);
            owner.EmitArithmeticLine(plan.Combine.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Combine.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            void Scale(Expr.Binary scale, int destinationTag)
            {
                owner.EmitArithmeticLine(scale.SourceLine, ref at);
                EmitCheckedArithmetic(scale.Operator, 1);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.LiteralOperand(((Expr.Literal)scale.Right).Value);
                owner.Operand(destinationTag, 0);
            }

            void Add(Expr.Binary add, int slot)
            {
                owner.EmitArithmeticLine(add.SourceLine, ref at);
                EmitCheckedArithmetic(add.Operator, 1);
                owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.Operand(YRegisterTag, slot);
            }
        }

        private sealed record CyclicProjection(
            Expr.Match Fetch,
            Expr.Call Read,
            Expr.Call Convert,
            Expr.Binary Division,
            int Width,
            int Index,
            Expr.Binary Product,
            Expr.Binary Remainder,
            Expr.Binary Compare,
            Expr.Binary Increment,
            Expr.Binary Advance,
            Expr.Binary Same
        );

        private CyclicProjection? ReadCyclicProjection(
            Expr.Match fetch,
            Expr.Match conversion,
            Expr.Match selected,
            Erlang.Pattern.Variable baseValue,
            IEnumerable<Erlang.Pattern.Variable> visible
        )
        {
            if (fetch is not { Pattern: Erlang.Pattern.Tuple fields, Value: Expr.Call { Arguments.Count: 0 } read }
                || conversion is not
                {
                    Pattern: Erlang.Pattern.Variable quotient, Value: Expr.Call
                    {
                        Function: AutoImportNames.Trunc,
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Divide, Left: Expr.Variable projected,
                            Right: Expr.Literal { Value: Integer }
                        } divide]
                    } convert
                }
                || selected is not
                {
                    Pattern: Erlang.Pattern.Variable result, Value: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Less, Left: Expr.Variable test,
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Variable current,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Multiply, Left: Expr.Variable unit,
                                        Right: Expr.Literal { Value: Integer }
                                    } multiply
                                } remainder
                            } compare,
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply,
                                    Left: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Variable input,
                                        Right: Expr.Literal { Value: Integer }
                                    } increment,
                                    Right: Expr.Literal { Value: Integer }
                                }, Right: Expr.Variable first
                            } advance
                        },
                        {
                            Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply,
                                    Left: Expr.Variable unchanged, Right: Expr.Literal { Value: Integer }
                                }, Right: Expr.Variable second
                            } same
                        }]
                    }
                }
                || !DistinctBindings([.. visible, quotient, result])
                || !IndependentVariables(fields.Items, [.. visible, quotient, result])
                || !owner.ResolvesErlangBif(convert) || !TryResolveOrdinaryCallTarget(read, out _)
                    && !(read.Function == AutoImportNames.Date && owner.ResolvesErlangBif(read))
                || current.Name != projected.Name || unit.Name != quotient.Name || input.Name != quotient.Name
                || unchanged.Name != quotient.Name || test.Name != baseValue.Name || first.Name != baseValue.Name || second.Name != baseValue.Name)
            {
                return null;
            }
            int index = FindAtomParameter(fields.Items, projected.Name);
            if (index < 0 || IsWildcard(fields.Items[index]) || fields.Items.Where((_, i) => i != index).Any(item => !IsWildcard(item)))
            {
                return null;
            }

            return new(
                fetch,
                read,
                convert,
                divide,
                fields.Items.Count,
                index,
                multiply,
                remainder,
                compare,
                increment,
                advance,
                same
            );
        }

        private void EmitCyclicProjection(
            CyclicProjection plan,
            int slot,
            int error,
            ref BeamSourceLocation at
        )
        {
            if (plan.Read.Function == AutoImportNames.Date && owner.ResolvesErlangBif(plan.Read))
            {
                Call(plan.Read.Module, plan.Read.Function, 0);
            }
            else
            {
                at = EmitBranchCall(plan.Read, at);
            }
            owner.EmitTupleCheck(0, plan.Width, error);
            owner.EmitTuplePart(0, plan.Index, 0);
            owner.EmitArithmeticLine(plan.Division.SourceLine, ref at);
            EmitDivisionInput(plan.Division.Left, 0, () => owner.Operand(XRegisterTag, 0));
            EmitDivisionInput(plan.Division.Right, 1, () => owner.LiteralOperand(((Expr.Literal)plan.Division.Right).Value));
            EmitFloatDivisionResult(1, 1);
            EmitUnaryGc(plan.Convert.Function, 2);
            owner.EmitTypedRegister(1, FloatTypeBits);
            owner.Operand(XRegisterTag, 1);

            int current = Label();
            int done = Label();
            LiteralOperation(
                plan.Product,
                1,
                2,
                current
            );
            EmitCheckedArithmetic(plan.Remainder.Operator, 3, current);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsLess, LabelTag, current);
            owner.EmitTypedRegister(slot, IntegerTypeBits, registerTag: YRegisterTag);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.EmitArithmeticLine(plan.Increment.SourceLine, ref at);
            LiteralOperation(
                plan.Increment,
                1,
                0,
                0
            );
            LiteralOperation(
                (Expr.Binary)plan.Advance.Left,
                0,
                0,
                0
            );
            Combine(plan.Advance);
            JumpTo(done);
            Mark(current);
            owner.EmitArithmeticLine(((Expr.Binary)plan.Same.Left).SourceLine, ref at);
            LiteralOperation(
                (Expr.Binary)plan.Same.Left,
                1,
                0,
                0
            );
            Combine(plan.Same);
            Mark(done);

            void LiteralOperation(
                Expr.Binary operation,
                int input,
                int target,
                int fail
            )
            {
                EmitCheckedArithmetic(operation.Operator, input + 1, fail);
                owner.EmitTypedRegister(input, IntegerTypeBits);
                owner.LiteralOperand(((Expr.Literal)operation.Right).Value);
                owner.Operand(XRegisterTag, target);
            }

            void Combine(Expr.Binary operation)
            {
                EmitCheckedArithmetic(operation.Operator, 1);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.EmitTypedRegister(slot, IntegerTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 0);
            }
        }

        private sealed record PairedColumns(
            Term[] Keys,
            int[] Sources,
            Expr.Call Default,
            Expr.Call[] Left,
            CyclicProjection Cycle,
            Expr.Call[] Right,
            Expr.Call Finish
        );

        private PairedColumns? ReadPairedColumns(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.List { Items.Count: 12, Tail: null } input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable left, Value: Expr.Case
                            {
                                Value: Expr.List { Tail: null } tested,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Cons keys }], Body: Expr.Call { Arguments.Count: 0 } alternative },
                                {
                                    Guard: null, Patterns: [var wildcard], Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Call first },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Call second },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable c, Value: Expr.Call third },
                                    Expr.Match fetch, Expr.Match divide, Expr.Match { Pattern: Erlang.Pattern.Variable output } adjust,
                                    Expr.Tuple built]
                                    }
                                }]
                            }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable right, Value: Expr.Tuple
                            {
                                Items: [
                            Expr.Call fourth, Expr.Call fifth, Expr.Call sixth]
                            }
                        },
                        Expr.Call { Arguments: [Expr.Tuple result] } finish]
                    }
                }
                || !IsWildcard(wildcard) || input.Items.Any(IsWildcard) || !IndependentVariables(
                    input.Items,
                    a,
                    b,
                    c,
                    left,
                    right,
                    output
                )
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    left,
                    right,
                    output
                ) || !MatchesVariables(
                    built.Items,
                    output,
                    b,
                    c
                )
                || !MatchesVariables(result.Items, left, right) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !TryResolveOrdinaryCallTarget(alternative, out _)
                    && !(alternative.Function == AutoImportNames.Date && owner.ResolvesErlangBif(alternative)))
            {
                return null;
            }

            var cells = input.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            var calls = new[] { first, second, third, fourth, fifth, sixth };
            if (calls.Where((call, i) => !ReadPairDigits(call, cells, i * 2)).Any()
                || ReadCyclicProjection(
                    fetch,
                    divide,
                    adjust,
                    a,
                    [.. cells, a, b, c, left, right]
                ) is not { } cycle)
            {
                return null;
            }

            var literals = new List<Term>();
            var indices = new List<int>();
            Term suffix = keys;
            foreach (var field in tested.Items)
            {
                if (field is not Expr.Variable item || suffix is not Cons cell)
                {
                    return null;
                }
                int index = Array.FindIndex(cells, entry => entry.Name == item.Name);
                if (index < 0 || index >= cells.Length - 2)
                {
                    return null;
                }
                literals.Add(cell.Head);
                indices.Add(index == 0 ? 2 : index + 3);
                suffix = cell.Tail;
            }

            return suffix is Nil ? new(
                literals.ToArray(),
                indices.ToArray(),
                alternative,
                calls[..3],
                cycle,
                calls[3..],
                finish
            ) : null;
        }

        private void EmitPairedConversion(PairedColumns plan, int error)
        {
            int convert = Label();
            EmitFrameAllocation(13, 9);
            SavePairColumns(12, 0);
            for (int i = 0; i < plan.Keys.Length; ++i)
            {
                owner.Op(ExactEqualTest, LabelTag, convert);
                owner.Operand(XRegisterTag, plan.Sources[i]);
                owner.LiteralOperand(plan.Keys[i]);
            }

            owner.EmitSlotKills([5, 6, 7, 8]);
            if (plan.Default.Function == AutoImportNames.Date && owner.ResolvesErlangBif(plan.Default))
            {
                Call(plan.Default.Module, plan.Default.Function, 0);
            }
            else
            {
                EmitBranchCall(plan.Default, location);
            }
            SaveOutgoingX(0, 8);
            int joined = owner.nextLabel + 2;
            JumpTo(joined);
            Mark(convert);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 5);
            EmitColumnPair(
                XRegisterTag,
                2,
                4,
                0
            );
            var at = EmitBranchCall(plan.Left[0], location);
            for (int i = 1; i < plan.Left.Length; ++i)
            {
                int baseSlot = 8 - 2 * (i - 1);
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                EmitColumnPair(
                    YRegisterTag,
                    baseSlot,
                    baseSlot - 1,
                    1
                );
                SaveOutgoingX(0, 9 - i);
                owner.EmitSlotKills(baseSlot == 9 - i ? [baseSlot - 1] : [baseSlot - 1, baseSlot]);
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(plan.Left[i], at);
            }

            SaveOutgoingX(0, 6);
            EmitCyclicProjection(
                plan.Cycle,
                8,
                error,
                ref at
            );
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 7);
            owner.Operand(YRegisterTag, 6);
            SaveOutgoingX(0, 8);
            Mark(Label());
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitColumnPair(
                YRegisterTag,
                4,
                3,
                0
            );
            owner.EmitSlotKills([3, 4]);
            at = EmitBranchCall(plan.Right[0], at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitColumnPair(
                YRegisterTag,
                2,
                0,
                1
            );
            SaveOutgoingX(0, 7);
            owner.EmitSlotKills([2]);
            EmitRangeTrim(1, 8);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(plan.Right[1], at);
            SaveOutgoingX(0, 5);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(5, 3);
            at = EmitBranchCall(plan.Right[2], at);
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(plan.Finish, 3, at);
        }

        private bool TryEmitScaledPairColumns(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, _] } complete,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal shortTag, AliasPattern
                    {
                        Left: Erlang.Pattern.Variable alias,
                        Right: Erlang.Pattern.List { Tail: null } shortList
                    }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Literal next, Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.Literal prefix, Right: Expr.Variable suffix
                        } append]
                    } extend
                },
                { Patterns: [Erlang.Pattern.Literal { Value: Atom other }, _] } weighted]
                || !shortTag.Value.Equals(tag) || other.Equals(tag) || IsWildcard(alias) || suffix.Name != alias.Name
                || !shortList.Items.All(IsWildcard) || shortList.Items.Count is < 1 or > 10
                || !TryResolveOrdinaryCallTarget(extend, out _) || !HasOnlyLocalCalls(function, 2, (_, site) =>
                    site.Arguments[0] is Expr.Literal { Value: Atom key } && (key.Equals(tag) || key.Equals(other)))
                || owner.IsDeclaredNative((function.Name, 2))
                || ReadPairedColumns(complete) is not { } pairs || ReadScaledColumns(weighted) is not { } scales)
            {
                return false;
            }

            int shorter = owner.nextLabel + 4;
            int fallback = shorter + 1;
            int invalid = fallback + 1;
            owner.EmitAtomTest(0, tag.Name, fallback);
            EmitPairColumns(
                12,
                failure,
                shorter,
                shortList.Items.Count
            );
            EmitPairedConversion(pairs, invalid);
            Mark(Label());
            owner.EmitNilTest(XRegisterTag, 3, failure);
            EmitFrameAllocation(2, 0);
            owner.EmitConstant(prefix.Value, 0);
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(next.Value, 0);
            EmitBranchTail(extend, 0, at);
            Mark(Label());
            EmitScaledColumns(scales, failure);
            EmitRowFailure(
                Label(),
                pairs.Cycle.Fetch,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
