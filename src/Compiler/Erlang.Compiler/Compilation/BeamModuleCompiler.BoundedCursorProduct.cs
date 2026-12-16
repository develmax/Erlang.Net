using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorCode(
            BitSegment Key,
            int Bits,
            BitSegment Payload,
            int Size,
            Integer Kind,
            string Token,
            string Value,
            string Tail
        );

        private static CursorCode? ReadCursorCode(Clause clause, Expr? test)
        {
            if (clause.Patterns is not [BitPattern
                {
                    Segments: [
                    { Value: Erlang.Pattern.Variable token, Specification: var key },
                    { Value: Erlang.Pattern.Variable value, Specification: var data },
                    { Value: Erlang.Pattern.Variable tail, Specification: var rest }]
                }, var list, var counter]
                || !IndependentVariables(
                    [list, counter],
                    token,
                    value,
                    tail
                ) || IsWildcard(token)
                || FixedSize(key) is not int bits || bits <= 0 || bits >= sizeof(long) * BitSyntaxDefaults.BinaryUnit || !IsUnsignedAccumulatorSegment(key, bits)
                || FixedSize(data) is not int size || size <= 0 || !IsUnsignedAccumulatorSegment(data, size)
                || !HasBinaryRemainder(rest)
                || test is not Expr.Binary
                {
                    Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                    Left: Expr.Variable selector, Right: Expr.Literal { Value: Integer kind }
                }
                || selector.Name != token.Name || kind.Value.Sign < 0 || kind.Value > UnsignedCeiling(bits))
            {
                return null;
            }

            return new(
                key,
                bits,
                data,
                size,
                kind,
                token.Name,
                value.Name,
                tail.Name
            );
        }

        private (int Words, Action Emit)? ReadCursorProduct(Expr expression, CursorCode code)
        {
            if (expression is Expr.RecordConstruction { Wildcard: null } construct)
            {
                expression = RecordExpressions.Create(construct);
            }
            if (expression is not Expr.Tuple tuple)
            {
                return null;
            }

            var fields = new List<Action>();
            bool dynamic = false;
            foreach (var field in tuple.Items)
            {
                if (field is Expr.Variable value && value.Name == code.Value)
                {
                    dynamic = true;
                    fields.Add(() => owner.Operand(XRegisterTag, 6));
                }
                else if (field is Expr.Variable key && key.Name == code.Token)
                {
                    fields.Add(() => owner.LiteralOperand(code.Kind));
                }
                else if (TryFoldSourceConstant(field, out var literal))
                {
                    fields.Add(() => owner.LiteralOperand(literal));
                }
                else
                {
                    return null;
                }
            }

            if (!dynamic)
            {
                return null;
            }

            return (fields.Count + 1, () =>
            {
                owner.EmitTupleHeader(XRegisterTag, fields.Count);
                foreach (var emit in fields)
                {
                    emit();
                }
            }
            );
        }

        private bool TryEmitBoundedCursorProduct(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [
                {
                    Patterns: [_, _, Erlang.Pattern.Variable bound], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: var flag, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater,
                            Left: Expr.Variable checkedCount, Right: Expr.Literal { Value: Integer maximum }
                        }
                    }, Body: var overflow
                } limited,
                {
                    Patterns: [_, Erlang.Pattern.Variable list, Erlang.Pattern.Variable count],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable item, Value: var first },
                            Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable remaining, Expr.List { Items: [Expr.Variable appended], Tail: Expr.Variable prior },
                                Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable current,
                                Right: Expr.Literal { Value: Integer step }
                            } advance]
                        } recur]
                    }
                } loop,
                {
                    Patterns: [_, Erlang.Pattern.Variable done, _],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable last, Value: var final },
                            Expr.Call { Arguments: [Expr.List { Items: [Expr.Variable ended], Tail: Expr.Variable rest }] } finish]
                    }
                } stop,
                {
                    Guard: null, Patterns: [BitPattern
                    {
                        Segments: [{ Value: var ignored, Specification: var key },
                        { Value: var tail, Specification: var remainder }]
                    }, var a, var b], Body: var malformed
                },
                {
                    Guard: null, Patterns: [BitPattern { Segments.Count: 0 } or Erlang.Pattern.Literal { Value: BitString { BitLength: 0 } },
                        Erlang.Pattern.Variable empty, var other],
                    Body: Expr.Call { Arguments: [Expr.Variable records, var suffix] } close
                }]
                || ReadCursorCode(limited, flag) is not { } guard || ReadCursorCode(loop, loop.Guard) is not { } next
                || ReadCursorCode(stop, stop.Guard) is not { } terminal
                || !guard.Kind.Equals(next.Kind) || next.Kind.Value >= terminal.Kind.Value
                || next.Bits != terminal.Bits || next.Bits != guard.Bits || next.Size != terminal.Size || next.Size != guard.Size
                || !IsUnsignedAccumulatorSegment(key, next.Bits) || !HasBinaryRemainder(remainder)
                || !IndependentVariables([ignored, tail, a, b]) || !IndependentVariables([other], empty)
                || bound.Name != checkedCount.Name || IsWildcard(bound) || maximum.Value.Sign < 0 || maximum.Value >= long.MaxValue
                || !DistinctBindings(list, count, item) || !DistinctBindings(done, last) || IsWildcard(empty)
                || item.Name == next.Token || item.Name == next.Value || item.Name == next.Tail
                || last.Name == terminal.Token || last.Name == terminal.Value || last.Name == terminal.Tail
                || next.Tail != remaining.Name || appended.Name != item.Name || prior.Name != list.Name
                || count.Name != current.Name || step.Value.Sign <= 0 || recur.Function != function.Name
                || done.Name != rest.Name || last.Name != ended.Name || records.Name != empty.Name
                || !TryFoldSourceConstant(overflow, out var full) || !TryFoldSourceConstant(malformed, out var invalid)
                || !TryFoldSourceConstant(suffix, out var end) || !BindActionCall(ref finish) || !BindActionCall(ref close)
                || ReadCursorProduct(first, next) is not { } store || ReadCursorProduct(final, terminal) is not { } result)
            {
                return false;
            }

            // A transferred cursor is only valid in a private matcher and
            // the count range is inductive only across this advancing edge.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, recur))
                    {
                        return true;
                    }

                    seeded = true;

                    return site.Arguments[2] is Expr.Literal { Value: Integer initial } && initial.Value.IsZero;
                }
            ) || !seeded)
            {
                return false;
            }

            int finishLabel = Label();
            int checkedLimit = Label();
            int proceed = Label();
            int incomplete = Label();
            int exhausted = Label();
            int reject = Label();
            owner.Op(StartBinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 3);
            EmitCursorPosition(3, 0, 4);
            EmitBitMatchHeader(
                3,
                exhausted,
                9,
                next.Bits,
                BitSyntaxDefaults.NumericUnit
            );
            EmitBitSegment(
                next.Key,
                next.Bits,
                4,
                XRegisterTag,
                4
            );
            EmitCursorPosition(3, 5, 5);
            EmitBitMatchHeader(
                3,
                incomplete,
                9,
                next.Size,
                remainder.Unit
            );
            EmitBitSegment(
                next.Payload,
                next.Size,
                6,
                XRegisterTag,
                6
            );
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                UnsignedCeiling(next.Bits)
            );
            owner.EmitMembershipSelectTable(incomplete, [(next.Kind, checkedLimit), (terminal.Kind, finishLabel)]);

            Mark(finishLabel);
            EmitOwnedRecordHeap(result.Words + ConsHeapWords, 7);
            result.Emit();
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            EmitPreparedTail(finish, location);

            Mark(checkedLimit);
            owner.Op(IsGreaterOrEqual, LabelTag, proceed);
            owner.EmitTypedRegister(2, IntegerTypeBits, 0);
            owner.LiteralOperand(Term.I((long)maximum.Value + 1));
            owner.EmitLiteralReturn(full);

            Mark(proceed);
            EmitOwnedRecordHeap(store.Words, 7);
            store.Emit();
            int line = advance.PreprocessorLine > 0 ? advance.PreprocessorLine : advance.SourceLine;
            if (line > 0)
            {
                owner.EmitLine(new BeamSourceLocation(advance.PreprocessorFile ?? location.File, line));
            }
            EmitCheckedArithmetic(advance.Operator, 4);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                (long)maximum.Value
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                1
            );
            owner.MoveToX0(XRegisterTag, 3);
            EmitPreparedTail(recur, location);

            Mark(incomplete);
            owner.Op(SetBinaryPosition, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 5);
            EmitBitMatchHeader(
                3,
                reject,
                3,
                0,
                remainder.Unit
            );
            owner.EmitLiteralReturn(invalid);
            Mark(exhausted);
            owner.Op(SetBinaryPosition, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            EmitBitMatchHeader(
                3,
                reject,
                2,
                0,
                null
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(end, 1);
            EmitPreparedTail(close, location);
            Mark(reject);
            EmitCursorRestore(
                3,
                0,
                0,
                4
            );
            JumpTo(failure);

            return true;
        }
    }
}
