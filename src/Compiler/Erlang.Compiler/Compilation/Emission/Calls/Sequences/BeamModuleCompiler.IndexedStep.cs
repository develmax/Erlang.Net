using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record GuardedCursorStep(
            Term Marker,
            Expr.Call Attribute,
            Term Missing,
            Expr.Call Head,
            Expr.Call Predicate,
            Term Special,
            Term Accepted,
            Expr.Call Compare
        );

        private GuardedCursorStep? ReadGuardedCursorStep(FunctionDefinition function)
        {
            if (owner.IsDeclaredNative((function.Name, 4)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, var ignored],
                    Body: Expr.Tuple { Items: var pair }
                },
                {
                    Patterns: [Erlang.Pattern.Variable line, var unused, Erlang.Pattern.Variable state, Erlang.Pattern.Variable position],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Call guarded, Right: Expr.Literal marker },
                    Body: Expr.Case
                    {
                        Value: Expr.Call attribute, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal absent], Body: Expr.Tuple
                            {
                                Items: [
                                Expr.List { Items.Count: 0, Tail: null }, Expr.Variable old]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable item], Body: Expr.Tuple
                            {
                                Items: [
                                Expr.List { Items.Count: 0, Tail: null }, Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable tail }]
                            }
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable previous,
                        Erlang.Pattern.Variable acc, Erlang.Pattern.Variable context],
                    Body: Expr.Case
                    {
                        Value: Expr.Case
                        {
                            Value: Expr.Tuple
                            {
                                Items: [
                            Expr.Call head, Expr.Call { Arguments: [Expr.Call repeated] } predicate]
                            }, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal special, var x] }], Body: Expr.Literal yes },
                            { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var y, Erlang.Pattern.Literal key] }], Body: Expr.Literal same },
                            { Guard: null, Patterns: [var any], Body: Expr.Literal no }]
                        }, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal accept],
                            Body: Expr.Case
                            {
                                Value: Expr.Call compare, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom empty }], Body: Expr.Tuple { Items: var unchanged } },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                                Erlang.Pattern.Variable name, Erlang.Pattern.Variable entry]
                                    }], Body: Expr.Tuple
                                    {
                                        Items: [
                                                    Expr.Variable selected, Expr.List { Items: [Expr.Variable appended], Tail: Expr.Variable retained }]
                                    }
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal decline], Body: Expr.Tuple { Items: var fallback } }]
                    }
                }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(a, b) || !IndependentVariables([ignored], a, b) || !MatchesVariables(pair, a, b)
                || !DistinctBindings(
                    line,
                    state,
                    position,
                    item
                ) || !IndependentVariables(
                    [unused],
                    line,
                    state,
                    position,
                    item
                )
                || old.Name != state.Name || tail.Name != state.Name || value.Name != item.Name
                || !MatchesVariables(attribute.Arguments, line, position) || !TryResolveOrdinaryCallTarget(attribute, out _)
                || !DistinctBindings(
                    input,
                    previous,
                    acc,
                    context,
                    name,
                    entry
                ) || !IsWildcard(x) || !IsWildcard(y) || !IsWildcard(any)
                || !yes.Value.Equals(same.Value) || !yes.Value.Equals(accept.Value) || !no.Value.Equals(decline.Value) || no.Value.Equals(yes.Value)
                || !IsHead(guarded, line) || !IsHead(head, input) || !IsHead(repeated, input)
                || !TryResolveOrdinaryCallTarget(predicate, out _) || !MatchesVariables(unchanged, previous, acc)
                || !MatchesVariables(fallback, previous, acc) || selected.Name != name.Name || appended.Name != entry.Name || retained.Name != acc.Name
                || !MatchesVariables(
                    compare.Arguments,
                    input,
                    previous,
                    context
                ) || compare is not { Module: null, DynamicRemote: false }
                || !localFunctions.TryGetValue((compare.Function, 3), out var method)
                || ReadComparedCursor(method) is not { } output || !output.Miss.Equals(empty))
            {
                return null;
            }

            return new(
                marker.Value,
                attribute,
                absent.Value,
                head,
                predicate,
                special.Value,
                key.Value,
                compare
            );

            bool IsHead(Expr.Call call, Erlang.Pattern.Variable value) =>
                call.Function == AutoImportNames.Hd && MatchesVariables(call.Arguments, value) && owner.ResolvesErlangBif(call);
        }

        private bool TryEmitGuardedCursorStep(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadGuardedCursorStep(function) is not { } plan)
            {
                return false;
            }
            int more = Label();
            int append = Label();
            int ordinary = Label();
            int matched = Label();
            int same = Label();
            owner.EmitNilTest(XRegisterTag, 0, more);
            EmitOwnedRecordHeap(3, 3);
            Pair(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.instructions.WriteByte(Return);
            Mark(more);
            Head(ordinary);
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(plan.Marker);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(2, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitBranchCall(plan.Attribute, location);
            owner.Op(ExactEqualTest, LabelTag, append);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Missing);
            EmitOwnedRecordHeap(3, 0);
            PairWithNil(YRegisterTag);
            Mark(append);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            Push(0);
            PairWithNil(XRegisterTag);
            Mark(ordinary);
            owner.EmitCallLine(plan.Head, location);
            Head(0);
            EmitBranchFrame(5, 0);
            owner.MoveToX0(XRegisterTag, 4);
            var at = EmitBranchCall(plan.Predicate, CallLocation(plan.Head, location));
            owner.Op(ExactNotEqualTest, LabelTag, matched);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(plan.Special);
            owner.Op(ExactEqualTest, LabelTag, same);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Accepted);
            Mark(matched);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 0);
            owner.EmitSlotKills([0, 1, 4]);
            EmitBranchCall(plan.Compare, at);
            owner.Op(IsTuple, LabelTag, same);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            Push(2);
            Pair(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(5);
            Mark(same);
            EmitOwnedRecordHeap(3, 0);
            Pair(
                YRegisterTag,
                3,
                YRegisterTag,
                2
            );
            owner.EmitFrameReturn(5);

            return true;

            void Head(int fail)
            {
                owner.Op(BifOne, LabelTag, fail);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Hd, 1));
                owner.EmitTypedRegister(0, NonNilTypeBits);
                owner.Operand(XRegisterTag, 4);
            }

            void Pair(
                int tag1,
                int one,
                int tag2,
                int two
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(tag1, one);
                owner.Operand(tag2, two);
            }

            void PairWithNil(int tag)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(tag, 0);
                owner.EmitFrameReturn(1);
            }

            void Push(int slot)
            {
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, slot);
                owner.Operand(XRegisterTag, 0);
            }
        }

        private sealed record IndexedCursorStep(
            Expr.Call Read,
            Term Seed,
            Term End,
            Expr.Call Step,
            Expr.Binary Advance,
            Integer Stride,
            Expr.Call Length,
            Expr.Binary Add,
            Expr.Call Loop,
            long First,
            long Second
        );

        private IndexedCursorStep? ReadIndexedCursorStep(FunctionDefinition function)
        {
            if (owner.IsDeclaredNative((function.Name, 4)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable prior, Erlang.Pattern.Variable acc,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable row, Erlang.Pattern.Variable column] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, var seed] } read,
                        Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Literal end], Body: Expr.Variable result },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable data], Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                        Erlang.Pattern.Variable changed, Erlang.Pattern.Variable updated]
                                    },
                                    Value: Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable line, Expr.Variable last,
                                            Expr.Variable current, Expr.Tuple { Items: var position }]
                                    } step
                                },
                                    Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable stream, Expr.Variable next,
                                        Expr.Variable state, Expr.Tuple
                                    {
                                        Items: [
                                            Expr.Binary
                                        {
                                            Operator: ErlangOperators.Plus, Left: Expr.Variable index,
                                            Right: Expr.Literal { Value: Integer stride }
                                        } advance,
                                            Expr.Binary
                                        {
                                            Operator: ErlangOperators.Plus, Left: Expr.Variable offset,
                                            Right: Expr.Call { Function: AutoImportNames.Length } length
                                        } add]
                                    }]
                                } loop]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    prior,
                    acc,
                    row,
                    column,
                    data,
                    changed,
                    updated
                ) || result.Name != acc.Name
                || source.Name != input.Name || current.Name != acc.Name || line.Name != data.Name || last.Name != prior.Name
                || !MatchesVariables(position, row, column) || stream.Name != input.Name || next.Name != changed.Name || state.Name != updated.Name
                || index.Name != row.Name || offset.Name != column.Name || stride.Value.Sign <= 0 || loop.Function != function.Name
                || !MatchesVariables(length.Arguments, data) || !owner.ResolvesErlangBif(length) || !TryFoldSourceConstant(seed, out var literal)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(step, out _)
                || !localFunctions.TryGetValue((step.Function, 4), out var target) || ReadGuardedCursorStep(target) is null)
            {
                return null;
            }

            // The two counters are monotone, and the preceding token stays a list
            // along all exits of the checked step. A nonrecursive seed is required.
            long? first = null;
            long? second = null;
            bool proven = HasOnlyLocalCalls(
                function,
                4,
                (caller, site) =>
            {
                if (caller.Name == function.Name && caller.Arity == 4)
                {
                    return caller.Clauses is [{ Body: Expr.Case { Clauses: [_, { Body: Expr.Sequence { Items: [_, var tail] } }] } }]
                        && ReferenceEquals(tail, site);
                }
                if (site.Arguments is not [_, Expr.List { Items.Count: 0, Tail: null }, _, Expr.Tuple
                    {
                        Items: [
                        Expr.Literal { Value: Integer a }, Expr.Literal { Value: Integer b }]
                    }]
                    || TermOrderLowerBound(a) is not long start || TermOrderLowerBound(b) is not long amount)
                {
                    return false;
                }
                first = Math.Min(first ?? start, start);
                second = Math.Min(second ?? amount, amount);

                return true;
            }
            );

            return proven && first.HasValue && second.HasValue
                ? new(
                    read,
                    literal,
                    end.Value,
                    step,
                    advance,
                    stride,
                    length,
                    add,
                    loop,
                    first.Value,
                    second.Value
                )
                : null;
        }

        private bool HasFramedCursorInput(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                ReadGuardedCursorStep(caller) is { } step && ReferenceEquals(function.Arity == 2 ? step.Attribute : step.Compare, site)
                && HasOnlyLocalCalls(caller, 4, (driver, call) => ReadIndexedCursorStep(driver) is { } cursor && ReferenceEquals(cursor.Step, call))
            );

        private bool TryEmitIndexedCursorStep(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadIndexedCursorStep(function) is not { } plan)
            {
                return false;
            }
            int body = Label();
            EmitBranchFrame(4, 1);
            owner.EmitConstant(plan.Seed, 1);
            var at = EmitBranchCall(plan.Read, location);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, body);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.End);
            ReloadOutgoingY(2, 0);
            owner.EmitFrameReturn(5);
            Mark(body);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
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
            EmitRangeTrim(2, 3);
            at = EmitBranchCall(plan.Step, at);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitArithmeticLine(plan.Advance.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Advance.Operator, 2);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: plan.First);
            owner.LiteralOperand(plan.Stride);
            owner.Operand(XRegisterTag, 1);
            at = EmitLength(at);
            owner.EmitTuplePart(
                0,
                1,
                3,
                YRegisterTag
            );
            owner.EmitArithmeticLine(plan.Add.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Add.Operator, 4);
            owner.EmitTypedRegister(3, IntegerTypeBits, lower: plan.Second);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(2, 0);
            EmitRetiredBranch(plan.Loop, 3, at);

            return true;

            BeamSourceLocation EmitLength(BeamSourceLocation previous)
            {
                owner.EmitCallLine(plan.Length, previous);
                EmitUnaryGc(plan.Length.Function, 2);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);

                return CallLocation(plan.Length, previous);
            }
        }

        private bool TryEmitIndexedCursorOutput(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                    }], Body: var body
                }]
                || !DistinctBindings(input, first, second)
                || ReadColumnList(body, 1, 3) is not { Values: [Expr.Call convert, Expr.Variable a, Expr.Variable b] } output
                || a.Name != first.Name || b.Name != second.Name || !MatchesVariables(convert.Arguments, input)
                || !TryResolveOrdinaryCallTarget(convert, out _)
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (consumer, site) =>
                    ReferenceEquals(consumer.Arity == 2 ? ReadPrefixedCursor(consumer)?.Form : ReadComparedCursor(consumer)?.Form, site)
                    && HasFramedCursorInput(consumer)
                ))
            {
                return false;
            }

            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(convert, location);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                2,
                YRegisterTag
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(output.Prefix[0], 0);
            EmitRetiredBranch(output.Call, 1, at);

            return true;
        }
    }
}
