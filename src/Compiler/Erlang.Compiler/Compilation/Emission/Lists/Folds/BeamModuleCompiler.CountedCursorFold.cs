using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PackedCursorField(Expr.Binary Shift, Integer Amount, Expr.Binary Combine);

        private sealed record CountedCursorArm(
            BitPatternSegment Marker,
            BitPatternSegment Field,
            int MarkerWidth,
            int FieldWidth,
            long Limit,
            PackedCursorField Pack,
            Expr.Binary? Step,
            Expr.Call? Recur
        );

        private static int? ReadCursorBitWidth(BitPatternSegment part) =>
            part.Specification is
            {
                Type: BitSegmentTypes.Integer,
                Signed: false,
                Endian: BitByteOrders.Big,
                Unit: BitSyntaxDefaults.NumericUnit,
                IsStringLiteral: false
            } && FixedSize(part.Specification) is int width && width is > 0 and <= BitSyntaxDefaults.BinaryUnit
                ? width : null;

        private static Erlang.Pattern.Variable? ReadCursorByteTail(BitPatternSegment part) =>
            IsByteString(part.Specification) && part.Specification.Size is null
                && part.Value is Erlang.Pattern.Variable { Name: not VariableScopeNames.Wildcard } tail ? tail : null;

        private static PackedCursorField? ReadPackedCursorField(Expr expression, string upper, string lower)
        {
            if (expression is not Expr.Binary
                {
                    Operator: ErlangOperators.BitwiseOr or ErlangOperators.Plus,
                    Left: Expr.Binary
                    {
                        Operator: ErlangOperators.ShiftLeft, Left: Expr.Variable high, Right: Expr.Literal { Value: Integer amount }
                    } shift,
                    Right: Expr.Variable low
                } join || high.Name != upper || low.Name != lower || amount.Value < 0 || amount.Value > sizeof(int) * BitSyntaxDefaults.BinaryUnit)
            {
                return null;
            }

            return new(shift, amount, join);
        }

        private static long CursorBitMask(int width) => (1L << width) - 1;

        private static long? ReadCursorGuard(Expr? guard, string name) =>
            guard is Expr.Binary
            {
                Operator: ErlangOperators.Less,
                Left: Expr.Variable variable,
                Right: Expr.Literal { Value: Integer limit }
            } && variable.Name == name && limit.Value > 0 && limit.Value <= int.MaxValue
                ? (long)limit.Value - 1 : null;

        private static CountedCursorArm? ReadCountedCursorArm(Clause clause, string? recursiveName)
        {
            if (clause.Patterns is not
                [
                    BitPattern { Segments: [var marker, var field, var rest] },
                    Erlang.Pattern.Variable counter,
                    Erlang.Pattern.Variable total
                ] || ReadCursorBitWidth(marker) is not int prefix || ReadCursorBitWidth(field) is not int width
                || prefix + width != BitSyntaxDefaults.BinaryUnit || field.Value is not Erlang.Pattern.Variable part
                || ReadCursorByteTail(rest) is not { } tail || ReadCursorGuard(clause.Guard, counter.Name) is not long limit
                || clause.Body is not Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var value }, var final]
                } || !DistinctBindings(
                    counter,
                    total,
                    part,
                    tail,
                    result
                )
                || ReadPackedCursorField(value, total.Name, part.Name) is not { Combine.Operator: ErlangOperators.BitwiseOr } pack)
            {
                return null;
            }

            Expr.Binary? step = null;
            Expr.Call? recur = null;
            if (recursiveName is null)
            {
                if (ReadFixedBitEquality(marker, prefix) is null
                    || final is not Expr.Tuple { Items: [Expr.Variable folded, Expr.Variable remaining] }
                    || folded.Name != result.Name || remaining.Name != tail.Name)
                {
                    return null;
                }
            }
            else
            {
                if (!IsWildcard(marker.Value)
                    || final is not Expr.Call
                    {
                        Module: null,
                        DynamicRemote: false,
                        Arguments:
                        [
                            Expr.Variable more,
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable current, Right: Expr.Literal { Value: Integer increment }
                        } increase,
                            Expr.Variable carried
                        ]
                    } call || call.Function != recursiveName || more.Name != tail.Name || current.Name != counter.Name
                    || carried.Name != result.Name || !increment.Value.IsOne)
                {
                    return null;
                }

                step = increase;
                recur = call;
            }

            return new(
                marker,
                field,
                prefix,
                width,
                limit,
                pack,
                step,
                recur
            );
        }

        private static (CountedCursorArm Last, CountedCursorArm More)? ReadCountedCursorFold(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.Clauses is not [var terminal, var repeated]
                || ReadCountedCursorArm(terminal, null) is not { } last
                || ReadCountedCursorArm(repeated, function.Name) is not { } more
                || last.MarkerWidth != more.MarkerWidth || last.Limit != more.Limit)
            {
                return null;
            }

            return (last, more);
        }

        private FunctionDefinition? ReadCountedCursorSeed(FunctionDefinition caller)
        {
            if (caller.Arity != 1 || caller.IsInlineFailure || !CanEmitClosedTryTuple(caller) || caller.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable forwarded, Expr.Literal { Value: Integer first }, Expr.Literal { Value: Integer initial }]
                    } call
                }
                ] || !DistinctBindings(input) || input.Name != forwarded.Name || !first.Value.IsZero
                || !initial.Value.IsZero || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            return localFunctions[(call.Function, call.Arguments.Count)];
        }

        private bool HasCountedCursorInputs(FunctionDefinition loop, CountedCursorArm recursive)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                loop,
                loop.Arity,
                (forwarder, site) =>
            {
                if (ReferenceEquals(forwarder, loop))
                {
                    return ReferenceEquals(site, recursive.Recur);
                }

                if (!ReferenceEquals(ReadCountedCursorSeed(forwarder), loop)
                    || !ReferenceEquals(site, forwarder.Clauses[0].Body)
                    || !HasOnlyLocalCalls(forwarder, 1, (caller, seed) =>
                        ReferenceEquals(ReadMeasuredPrefixDispatch(caller)?.Fallback.Seed, seed)))
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            ) && seeded;
        }

        private void EmitPackedCursorField(
            PackedCursorField pack,
            (int Tag, int Index, long? Maximum) high,
            (int Tag, int Index, long? Maximum) low,
            int scratch,
            (int Tag, int Index) result,
            int live,
            int combineLive,
            ref BeamSourceLocation at
        )
        {
            owner.EmitArithmeticLine(pack.Shift.SourceLine, ref at);
            EmitChainArithmetic(pack.Shift.Operator, live);
            EmitInteger(high);
            owner.LiteralOperand(pack.Amount);
            owner.Operand(XRegisterTag, scratch);
            owner.EmitArithmeticLine(pack.Combine.SourceLine, ref at);
            EmitChainArithmetic(pack.Combine.Operator, combineLive);
            EmitInteger((XRegisterTag, scratch, high.Maximum << (int)pack.Amount.Value));
            EmitInteger(low);
            owner.Operand(result.Tag, result.Index);

            void EmitInteger((int Tag, int Index, long? Maximum) field)
            {
                owner.EmitTypedRegister(
                    field.Index,
                    IntegerTypeBits,
                    field.Maximum.HasValue ? 0 : null,
                    field.Maximum,
                    field.Tag
                );
            }
        }

        private void EmitCursorCutoff(
            int register,
            long limit,
            long? maximum,
            int failure
        )
        {
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.LiteralOperand(Term.I(limit));
            owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                0,
                maximum
            );
        }

        private void EmitCursorSeek(int context, int position)
        {
            owner.Op(SetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
        }

        private void EmitCursorExtract(
            int context,
            int failure,
            BitPatternSegment field,
            int width,
            int live,
            int destination,
            int unit = BitSyntaxDefaults.BitStringUnit
        )
        {
            EmitBitMatchHeader(
                context,
                failure,
                9,
                width,
                unit
            );
            EmitBitSegment(
                field.Specification,
                width,
                live,
                XRegisterTag,
                destination
            );
        }

        private bool TryEmitCountedCursorFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || ReadCountedCursorFold(function) is not { } plan
                || !HasCountedCursorInputs(function, plan.More)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int original = function.Arity;
            int part = original + 1;
            int checkpoint = part + 1;
            int functionInfo = owner.nextLabel - 2;
            int repeated = Label();
            int restore = Label();
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(ResumeMatchContext));
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitCursorPosition(0, original, original);
            EmitCursorExtract(
                0,
                restore,
                plan.Last.Marker,
                plan.Last.MarkerWidth,
                part,
                part
            );
            EmitCursorPosition(0, checkpoint, checkpoint);
            owner.Op(ExactEqualTest, LabelTag, repeated);
            owner.EmitTypedRegister(
                part,
                IntegerTypeBits,
                0,
                CursorBitMask(plan.Last.MarkerWidth)
            );
            owner.LiteralOperand(((Erlang.Pattern.Literal)plan.Last.Marker.Value).Value);
            EmitCursorExtract(
                0,
                restore,
                plan.Last.Field,
                plan.Last.FieldWidth,
                checkpoint + 1,
                part
            );
            EmitBitMatchHeader(
                0,
                repeated,
                7,
                0,
                BitSyntaxDefaults.BinaryUnit
            );
            EmitByteTailOperands(checkpoint, checkpoint);
            _ = EmitFold(plan.Last, checkpoint + 1, 0);
            EmitOwnedRecordHeap(3, checkpoint + 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, checkpoint);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            Mark(repeated);
            EmitCursorSeek(0, checkpoint);
            EmitCursorExtract(
                0,
                restore,
                plan.More.Field,
                plan.More.FieldWidth,
                part,
                part,
                BitSyntaxDefaults.BinaryUnit
            );
            var at = EmitFold(plan.More, checkpoint, 2);
            var step = plan.More.Step!;
            owner.EmitArithmeticLine(step.SourceLine, ref at);
            EmitChainArithmetic(step.Operator, function.Arity);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                plan.More.Limit
            );
            owner.LiteralOperand(((Expr.Literal)step.Right).Value);
            owner.Operand(XRegisterTag, 1);
            EmitTailLocal(entry, function.Arity, frame: null);

            Mark(restore);
            EmitCursorRestore(
                0,
                original,
                0,
                function.Arity
            );
            JumpTo(functionInfo);

            return true;

            BeamSourceLocation EmitFold(CountedCursorArm arm, int live, int destination)
            {
                EmitCursorCutoff(
                    1,
                    arm.Limit,
                    null,
                    restore
                );
                var previous = location;
                EmitPackedCursorField(
                    arm.Pack,
                    (XRegisterTag, 2, null),
                    (XRegisterTag, part, CursorBitMask(arm.FieldWidth)),
                    destination,
                    (XRegisterTag, destination),
                    live,
                    live,
                    ref previous
                );

                return previous;
            }
        }
    }
}
