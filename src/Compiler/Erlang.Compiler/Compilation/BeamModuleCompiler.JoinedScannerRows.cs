using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record AlignedAppend(Expr.Bits Expression, List<BinaryConstructionSegment> Segments);

        private AlignedAppend? ReadAlignedAppend(Expr expression, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right)
        {
            if (expression is not Expr.Bits { Segments: [var a, var b] } bits
                || !IsByteString(a) || !IsByteString(b) || a.Size is not null || b.Size is not null
                || a.Value is not Expr.Variable first || first.Name != left.Name
                || b.Value is not Expr.Variable second || second.Name != right.Name)
            {
                return null;
            }

            return new(bits, ReadBinaryConstruction(bits));
        }

        private BeamSourceLocation EmitAlignedAppend(
            AlignedAppend plan,
            int leftTag,
            int left,
            int rightTag,
            int right,
            int output,
            int live,
            int words,
            BeamSourceLocation at
        )
        {
            owner.EmitArithmeticLine(plan.Expression.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                live,
                BitSyntaxDefaults.BinaryUnit,
                output,
                plan.Segments.Count,
                words
            );
            EmitBinaryConstructionSegment(plan.Segments[0]);
            owner.Operand(leftTag, left);
            owner.LiteralOperand(((Expr.Literal)plan.Segments[0].Size).Value);
            EmitBinaryConstructionSegment(plan.Segments[1]);
            owner.EmitTypedRegister(
                right,
                MatchableTypeBits,
                registerTag: rightTag,
                unit: BitSyntaxDefaults.BinaryUnit
            );
            owner.LiteralOperand(((Expr.Literal)plan.Segments[1].Size).Value);

            return at;
        }

        private sealed record JoinedScanResult(
            byte[] Prefix,
            Term Tag,
            Expr.Binary Append,
            Term Label,
            AlignedAppend Payload,
            EntryCall[]? Convert
        );

        private JoinedScanResult? ReadJoinedScanResult(Clause row, bool empty)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var source, var item, var list, Erlang.Pattern.Variable value, Erlang.Pattern.Variable length, var a, var b]
                }
                || !IsEffectWildcard(a) || !IsEffectWildcard(b) || ReadAlignedPrefix(source) is not { } open
                || !DistinctBindings(open.Tail, value, length))
            {
                return null;
            }

            Expr result = row.Body;
            EntryCall[]? convert = null;
            string? expected = null;
            if (empty)
            {
                if (!IsEmptyListPattern(item) || !IsEmptyListPattern(list))
                {
                    return null;
                }
            }
            else
            {
                if (item is not Erlang.Pattern.Variable head || list is not Erlang.Pattern.Variable rest
                    || row.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable key, Clauses: [
                                { Guard: null, Patterns: [var nil], Body: Expr.Variable same },
                                { Guard: null, Patterns: [var other], Body: Expr.List { Items: [var transform], Tail: Expr.Variable cells } }]
                            }
                        }, var final]
                    }
                    || !DistinctBindings(
                        open.Tail,
                        head,
                        rest,
                        value,
                        length,
                        bound
                    )
                    || head.Name != key.Name || rest.Name != same.Name || rest.Name != cells.Name
                    || !IsEmptyListPattern(nil) || !IsEffectWildcard(other)
                    || ReadProjectionChain(transform, head.Name) is not { } chain)
                {
                    return null;
                }

                convert = chain;
                expected = bound.Name;
                result = final;
            }

            if (result is not Expr.Tuple
                {
                    Items: [Expr.Literal tag, Expr.Tuple
                    {
                        Items: [
                    Expr.List { Items: [Expr.Binary { Operator: ErlangOperators.Append, Right: Expr.Variable count } append] } prefix,
                    var binary]
                    }]
                }
                || count.Name != length.Name || !TryFoldSourceConstant(append.Left, out var label)
                || (empty ? prefix.Tail is not null : prefix.Tail is not Expr.Variable tail || tail.Name != expected)
                || ReadAlignedAppend(binary, value, open.Tail) is not { } payload)
            {
                return null;
            }

            return new(
                open.Prefix,
                tag.Value,
                append,
                label,
                payload,
                convert
            );
        }

        private void EmitJoinedScanResult(JoinedScanResult plan)
        {
            bool empty = plan.Convert is null;
            if (empty)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
            }
            else
            {
                ReloadOutgoingY(1, 1);
            }

            EmitFrameInitialization(empty ? 3 : 1, empty ? 4 : 2, empty ? 1 : null);
            owner.EmitConstant(plan.Label, 0);
            var at = location;
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            EmitAppend();
            EmitAlignedAppend(
                plan.Payload,
                YRegisterTag,
                2,
                YRegisterTag,
                0,
                1,
                1,
                ConsHeapWords + 3 + 3,
                at
            );
            owner.Op(PutList, XRegisterTag, 0);
            if (empty)
            {
                owner.LiteralOperand(Nil.Value);
            }
            else
            {
                owner.Operand(YRegisterTag, 3);
            }

            owner.Operand(XRegisterTag, 0);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(4);
        }

        private bool TryEmitJoinedScannerRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                var limit, var empty, var fast, var complete, var three, var two, var one,
                {
                    Guard: null, Patterns: [var boundary, Erlang.Pattern.Variable current, Erlang.Pattern.Variable rows, ..],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable suffix, var reset, Expr.List { Items: [var projection], Tail: Expr.Variable accumulated }, ..]
                    } commit
                } advance,
                {
                    Guard: null, Patterns: [BitPattern { Segments: [var next, var rest] }, Erlang.Pattern.Variable input,
                        Erlang.Pattern.Variable items, Erlang.Pattern.Variable body, Erlang.Pattern.Variable count, Erlang.Pattern.Variable allowance, Erlang.Pattern.Variable total],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable data, Expr.List { Items: [Expr.Variable byteValue], Tail: Expr.Variable prior },
                        Expr.Variable same, Expr.Variable content, Expr.Variable size,
                        Expr.Call { Arguments: [Expr.Variable budget, var amount] } update, Expr.Variable keep]
                    } step
                }]
                || ReadScanLimit(limit) is not { } first || ReadScanResume(empty) is not { Prefix.Length: 0 } blank
                || ReadJoinedScanResult(fast, true) is not { Prefix: [var a, var b, var c, var d] } immediate
                || ReadJoinedScanResult(complete, false) is not { } joined
                || !immediate.Prefix.SequenceEqual(joined.Prefix)
                || ReadScanResume(three) is not { } third || !third.Prefix.SequenceEqual(immediate.Prefix.Take(3))
                || ReadScanResume(two) is not { } second || !second.Prefix.SequenceEqual(immediate.Prefix.Take(2))
                || ReadScanResume(one) is not { } initial || !initial.Prefix.SequenceEqual(immediate.Prefix.Take(1))
                || ReadAlignedPrefix(boundary) is not { } open || !open.Prefix.SequenceEqual(second.Prefix)
                || advance.Patterns.Skip(3).Any(p => p is not Erlang.Pattern.Variable)
                || suffix.Name != open.Tail.Name || !IsNilExpression(reset) || rows.Name != accumulated.Name
                || ReadProjectionChain(projection, current.Name) is not { } chain
                || !HasOrdinaryClosedTryTarget(commit) || commit.Function != function.Name || commit.Arguments.Count != function.Arity
                || !IsByte(next.Specification) || next.Value is not Erlang.Pattern.Variable octet
                || ReadBinaryTailBinding(rest) is not { } tail || !DistinctBindings(
                    octet,
                    tail,
                    input,
                    items,
                    body,
                    count,
                    allowance,
                    total
                )
                || data.Name != tail.Name || octet.Name != byteValue.Name || input.Name != prior.Name || items.Name != same.Name
                || body.Name != content.Name || count.Name != size.Name || allowance.Name != budget.Name || total.Name != keep.Name
                || !TryFoldSourceConstant(amount, out var delta) || !TryResolveOrdinaryCallTarget(update, out var module)
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name)
            {
                return false;
            }

            var retained = advance.Patterns.Skip(3).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([open.Tail, current, rows, .. retained])
                || !MatchesVariables(commit.Arguments.Skip(3).ToArray(), retained)
                || !HasAlignedScannerCallers(function))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            EmitScanLimit(first);
            EmitScanEntry(7, blank, failure);
            int nonempty = Label();
            int ready = Label();
            int partialThree = Label();
            int partialTwo = Label();
            int commitRow = Label();
            int partialOne = Label();
            int appendByte = Label();
            EmitScanKey(8, a, appendByte);
            EmitScanByteMatch(7, b, partialOne);
            // After the complete shorter delimiter, a retry consumes the
            // shorter delimiter itself. The first byte is no longer live.
            SaveScanPosition(7, 8);
            EmitScanByte(7, 9, partialTwo);
            EmitScanKey(9, c, partialTwo);
            EmitScanByteMatch(7, d, partialThree);
            EmitFrameAllocation(8, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            EmitScanSuffix(7, 0, 8);
            owner.EmitNilTest(XRegisterTag, 1, nonempty);
            owner.EmitNilTest(XRegisterTag, 2, ready);
            EmitJoinedScanResult(immediate);
            Mark(nonempty);
            owner.MoveToX0(XRegisterTag, 1);
            EmitProjectionChain(joined.Convert!);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 3);
            Mark(ready);
            EmitJoinedScanResult(joined);

            Mark(partialThree);
            ResumeAtScanPosition(
                7,
                10,
                partialTwo,
                third
            );
            Mark(partialTwo);
            ResumeAtScanPosition(
                7,
                8,
                commitRow,
                second
            );
            Mark(commitRow);
            EmitFrameAllocation(8, 6);
            EmitFrameInitialization(0, 1);
            for (int i = 6; i >= 2; i--)
            {
                SaveOutgoingX(i, 7 - i);
            }

            EmitScanSuffix(7, 0, 8);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitProjectionChain(chain);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 5);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(2, 5);
            ReloadOutgoingY(3, 4);
            ReloadOutgoingY(4, 3);
            owner.EmitConstant(Nil.Value, 1);
            ReloadOutgoingY(1, 6);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                commit,
                null,
                [],
                []
            ), at, 6);
            Mark(partialOne);
            ResumeAtScanPosition(
                7,
                9,
                appendByte,
                initial
            );
            Mark(appendByte);
            EmitFrameAllocation(9, 7);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(8, 1);
            SaveOutgoingX(6, 2);
            for (int i = 4; i >= 1; i--)
            {
                SaveOutgoingX(i, 7 - i);
            }

            EmitScanSuffix(7, 0, 8);
            owner.EmitConstant(delta, 1);
            owner.MoveToX0(XRegisterTag, 5);
            at = EmitBranchCall(update with { Module = module }, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 6);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(3, 4);
            ReloadOutgoingY(4, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                5
            );
            ReloadOutgoingY(2, 6);
            ReloadOutgoingY(5, 2);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                step,
                null,
                [],
                []
            ), at, 7);

            return true;
        }
    }
}
