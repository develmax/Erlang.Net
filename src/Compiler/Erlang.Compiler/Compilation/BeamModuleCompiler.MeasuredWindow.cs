using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasCaseRecordInput(FunctionDefinition function, int index, EventRecord shape)
        {
            if (HasProvenRecordInput(
                function,
                index,
                shape.Tag.Name,
                shape.Count
            ))
            {
                return true;
            }

            return !owner.IsDeclaredNative((function.Name, function.Arity)) && HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
            {
                if (site.Arguments[index] is not Expr.Variable input
                    || caller.Clauses.FirstOrDefault(clause => HasUnshadowedInvocation(clause, site)) is not { } source)
                {
                    return false;
                }

                return LocalFunctionEntries.Walk(source.Body).OfType<Expr.Case>().Any(choice => choice.Clauses.Any(branch =>
                    branch.Patterns is [AliasPattern alias] && TryReadPatternAlias(alias, out var bound, out var pattern)
                    && bound.Name == input.Name && pattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                    && shape.Count == tuple.Items.Count && shape.Tag.Equals(tag) && HasUnshadowedInvocation(branch, site)));
            }
            );
        }

        private sealed record PacketPart(Expr.Call Call, Integer Start, Integer Length);

        private PacketPart? ReadPacketPart(Expr expression, Erlang.Pattern.Variable packet)
        {
            if (expression is not Expr.Call
                {
                    Function: AutoImportNames.BinaryPart, Arguments: [Expr.Variable input,
                    Expr.Literal { Value: Integer start }, Expr.Literal { Value: Integer length }]
                } call
                || input.Name != packet.Name || !owner.ResolvesErlangBif(call))
            {
                return null;
            }

            return new(call, start, length);
        }

        private sealed record EditedPayload(
            PacketPart Head,
            PacketPart Middle,
            BitSegment Integer,
            int Width,
            Expr.Match Match,
            DynamicFields Bits,
            Expr.Binary Change,
            Integer Amount,
            int Offset,
            Integer Start,
            Expr.Binary Delta,
            Integer Decrement,
            Expr.Call Tail,
            Expr.Call Combine,
            Expr.Call Finish
        );

        private EditedPayload? ReadEditedPayload(
            Expr body,
            Erlang.Pattern.Variable packet,
            Erlang.Pattern.Variable state,
            EventRecord record,
            string[] forwarded,
            Erlang.Pattern.Variable[] scope
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable built, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.List
                            {
                                Tail: null, Items: [var head, Expr.Block
                                {
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                            Expr.Match
                                        {
                                            Pattern: BitPattern
                                            {
                                                Segments: [
                                                    { Value: Erlang.Pattern.Variable number, Specification: var integer }]
                                            }, Value: var middle
                                        } match, var bits]
                                    }
                                },
                            Expr.Call
                                {
                                    Function: AutoImportNames.BinaryPart, Arguments: [Expr.Variable input,
                                Expr.Literal { Value: Integer start }, Expr.Binary
                                    {
                                        Operator: ErlangOperators.Minus,
                                        Left: Expr.Variable offset, Right: Expr.Literal { Value: Integer decrement }
                                    } delta]
                                } tail]
                            }]
                        } combine
                    },
                    Expr.Call finish]
                }
                || !DistinctBindings([.. scope, built, number]) || !ReadUnsignedWidth(integer, out int width)
                || ReadPacketPart(head, packet) is not { } first || ReadPacketPart(middle, packet) is not { } second
                || ReadDynamicFields(bits) is not
                {
                    Parts: [
                        {
                            Kind: BitSegmentTypes.Integer, Value:
                    Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable arg, Right: Expr.Literal { Value: Integer amount } } change
                        }]
                } fields
                || arg.Name != number.Name || TermOrderLowerBound(amount) is not long adjustment || adjustment < 0
                || !owner.ResolvesErlangBif(tail) || input.Name != packet.Name || !record.Fields.TryGetValue(offset.Name, out int index)
                || !TryResolveOrdinaryCallTarget(combine, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !MatchesVariables(finish.Arguments, [built, state, .. forwarded.Select(name => new Erlang.Pattern.Variable(name))]))
            {
                return null;
            }

            return new(
                first,
                second,
                integer,
                width,
                match,
                fields,
                change,
                amount,
                index,
                start,
                delta,
                decrement,
                tail,
                combine,
                finish
            );
        }

        private void EmitEditedPayload(
            EditedPayload plan,
            int error,
            int join,
            BeamSourceLocation at
        )
        {
            WritePart(plan.Head, 0);
            WritePart(plan.Middle, 1);
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitBitMatchHeader(
                2,
                error,
                8,
                plan.Width,
                null
            );
            EmitBitSegment(
                plan.Integer,
                plan.Width,
                3,
                XRegisterTag,
                3
            );
            owner.EmitArithmeticLine(plan.Change.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Change.Operator, 4);
            long upper = UnsignedCeiling(plan.Width);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                upper
            );
            owner.LiteralOperand(plan.Amount);
            owner.Operand(XRegisterTag, 1);
            long shift = (long)plan.Amount.Value;
            at = EmitDynamicFields(
                plan.Bits,
                2,
                1,
                0,
                at,
                _ => owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    -shift,
                    upper - shift
                )
            );
            owner.EmitTuplePart(
                7,
                plan.Offset,
                2,
                YRegisterTag
            );
            owner.EmitArithmeticLine(plan.Delta.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Delta.Operator, 3);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(plan.Decrement);
            owner.Operand(XRegisterTag, 2);
            owner.EmitCallLine(plan.Tail, at);
            at = CallLocation(plan.Tail, at);
            EmitPartInstruction(3);
            owner.EmitTypedRegister(
                9,
                MatchableTypeBits,
                registerTag: YRegisterTag,
                unit: BitSyntaxDefaults.BinaryUnit
            );
            owner.LiteralOperand(plan.Start);
            owner.EmitTypedRegister(2, NumberTypeBits);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.EmitSlotKills([7, 9]);
            at = EmitBranchCall(plan.Combine, at);
            ReloadOutgoingY(0, 4);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(6, 3);
            ReloadOutgoingY(8, 1);
            owner.EmitSlotKills([0, 1]);
            EmitBranchCall(plan.Finish, at);
            JumpTo(join);

            void WritePart(PacketPart part, int output)
            {
                owner.EmitCallLine(part.Call, at);
                at = CallLocation(part.Call, at);
                EmitPartInstruction(output);
                if (output == 0)
                {
                    owner.Operand(YRegisterTag, 9);
                }
                else
                {
                    owner.EmitTypedRegister(
                        9,
                        MatchableTypeBits,
                        registerTag: YRegisterTag,
                        unit: BitSyntaxDefaults.BinaryUnit
                    );
                }
                owner.LiteralOperand(part.Start);
                owner.LiteralOperand(part.Length);
                owner.Operand(XRegisterTag, output);
            }
        }

        private sealed record WindowResult(
            string Center,
            string Radius,
            Expr.RecordAccess Read,
            Integer Key,
            Integer Yes,
            Integer No,
            Term Tag,
            Term Wrap,
            int Field,
            int Saved,
            Term Late,
            Term Mismatch
        );

        private WindowResult? ReadWindowResult(
            Expr expression,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable instant,
            Erlang.Pattern.Variable same,
            string payload,
            Erlang.Pattern.Variable[] scope
        )
        {
            if (expression is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: { } check, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable count, Value: Expr.If
                                {
                                    Clauses: [
                                    {
                                        Guard: Expr.Binary
                                        {
                                            Operator: ErlangOperators.NumericEqual,
                                            Left: Expr.RecordAccess { Value: Expr.Variable source } read, Right: Expr.Literal { Value: Integer value }
                                        },
                                        Body: Expr.Literal { Value: Integer yes }
                                    },
                                    { Guard: var otherwise, Body: Expr.Literal { Value: Integer no } }]
                                }
                            },
                        Expr.Tuple
                            {
                                Items: [Expr.Literal tag, Expr.RecordUpdate
                                {
                                    Value: Expr.Variable target, Fields: [
                                    { Index: var field, Value: Expr.Variable stored },
                                    { Index: var other, Value: Expr.Tuple { Items: [Expr.Literal key, Expr.Variable copied] } }]
                                } update]
                            }]
                        }
                    },
                    { Guard: Expr.Variable flag, Body: var late }, { Guard: var fallback, Body: var miss }]
                }
                || CountConjuncts(check).ToArray() is not [Expr.Variable prefix, Expr.Binary
                {
                    Operator: ErlangOperators.Less,
                    Left: Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable center, Right: Expr.Variable radius }, Right: Expr.Variable t1
                },
                    Expr.Binary
                {
                    Operator: ErlangOperators.Greater,
                    Left: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable a, Right: Expr.Variable b }, Right: Expr.Variable t2
                }]
                || !DistinctBindings([.. scope, count]) || !IsDefaultGuard(otherwise) || !IsDefaultGuard(fallback)
                || a.Name != center.Name || b.Name != radius.Name || t1.Name != instant.Name || t2.Name != instant.Name
                || prefix.Name != same.Name || flag.Name != same.Name || state.Name != source.Name || target.Name != state.Name
                || update.Name != read.Name || update.Arity != read.Arity || read.Arity >= RecordUpdateArityLimit || field != read.Index
                || field >= other || stored.Name != count.Name || copied.Name != payload || TermOrderLowerBound(yes) is null
                || TermOrderLowerBound(no) is null || !TryFoldSourceConstant(late, out var stale) || !TryFoldSourceConstant(miss, out var mismatch))
            {
                return null;
            }

            return new(
                center.Name,
                radius.Name,
                read,
                value,
                yes,
                no,
                tag.Value,
                key.Value,
                field,
                other,
                stale,
                mismatch
            );
        }

        private sealed record WindowInput(
            Atom Tag,
            int Width,
            int Index,
            Erlang.Pattern.Variable State,
            Erlang.Pattern.Variable Unused,
            Erlang.Pattern.Variable Bound
        );

        private static WindowInput? ReadWindowInput(AliasPattern alias)
        {
            if (!TryReadPatternAlias(alias, out var state, out var value)
                || value is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple)
            {
                return null;
            }
            WindowInput? result = null;
            for (int i = 1; i < tuple.Items.Count; ++i)
            {
                if (IsWildcard(tuple.Items[i]))
                {
                    continue;
                }
                if (result is not null || tuple.Items[i] is not Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                    })
                {
                    return null;
                }
                result = new(
                    tag,
                    tuple.Items.Count,
                    i,
                    state,
                    first,
                    second
                );
            }

            return result;
        }

        private bool TryEmitMeasuredWindow(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable packet, Erlang.Pattern.Variable ignored, AliasPattern alias, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable instant, Value: var query },
                            Expr.Match { Pattern: var shape, Value: Expr.Variable source },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable size,
                            Value: Expr.Call { Function: AutoImportNames.ByteSize, Arguments: [Expr.Variable payload] } length
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable valid, Value: var checks },
                            Expr.Binary { Operator: ErlangOperators.OrElse, Left: Expr.Variable passed, Right: Expr.Call { Arguments: [var error] } reject },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericEqual, Left: Expr.Call
                                        {
                                            Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer index },
                                        Expr.RecordAccess { Value: Expr.Variable state } field]
                                        } element,
                                        Right: Expr.Literal { Value: Atom key }
                                    }, Body: var full
                                },
                                {
                                    Guard: var otherwise, Body: Expr.Call
                                    {
                                        Arguments: [Expr.Variable parent, Expr.Variable left,
                                    Expr.Variable middle, Expr.Variable right]
                                    } direct
                                }]
                            }
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable same, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso, Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.NumericEqual,
                                    Left: Expr.Variable first, Right: Expr.Call { Function: AutoImportNames.ByteSize } second
                                }, Right: Expr.Call compare
                            }
                        },
                            var conclude]
                    }
                }]
                || ReadWindowInput(alias) is not { } input || ReadEventRecord(shape) is not { Alias: null } record
                || source.Name != data.Name || ReadCountEffect(query) is not { } clock || !owner.ResolvesErlangBif(length)
                || !record.Fields.TryGetValue(payload.Name, out int payloadIndex) || valid.Name != passed.Name
                || !TryFoldSourceConstant(error, out var reason) || ReadStackFreeThrow(reject) is not { } raise
                || CountConjuncts(checks).ToArray() is not [
                    Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable a, Right: Expr.Literal { Value: Integer minimum } },
                    Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable b, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.IntegerDivide, Left: Expr.Variable cap, Right: Expr.Literal { Value: Integer ratio }
                    } division
                },
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable c, Right: Expr.Variable upper }]
                || a.Name != size.Name || b.Name != size.Name || c.Name != size.Name || cap.Name != input.Bound.Name || upper.Name != cap.Name
                || TermOrderLowerBound(minimum) is not long low || low < 0 || low > MaximumBitSize || !owner.ResolvesErlangBif(element)
                || field.Name != input.Tag.Name || field.Arity != input.Width || state.Name != input.State.Name
                || parent.Name != state.Name || !IsDefaultGuard(otherwise) || !TryResolveOrdinaryCallTarget(direct, out _)
                || !record.Fields.TryGetValue(left.Name, out int firstIndex) || !record.Fields.TryGetValue(right.Name, out int lastIndex)
                || size.Name != first.Name || !MatchesVariables(second.Arguments, result) || !owner.ResolvesErlangBif(second)
                || !MatchesVariables(compare.Arguments, new Erlang.Pattern.Variable(payload.Name), result) || !TryResolveOrdinaryCallTarget(compare, out _))
            {
                return false;
            }

            Erlang.Pattern.Variable[] scope = [packet, data, input.State, input.Bound, instant, size, valid, result, same,
                .. record.Fields.Keys.Select(name => new Erlang.Pattern.Variable(name))];
            if (!DistinctBindings(scope) || !IndependentVariables([ignored, input.Unused], scope)
                || ReadWindowResult(
                    conclude,
                    input.State,
                    instant,
                    same,
                    payload.Name,
                    scope
                ) is not { } window
                || window.Read.Name != input.Tag.Name || window.Read.Arity != input.Width || window.Center != middle.Name
                || !record.Fields.TryGetValue(window.Center, out int center) || !record.Fields.TryGetValue(window.Radius, out int radius)
                || ReadEditedPayload(
                    full,
                    packet,
                    input.State,
                    record,
                    [left.Name, middle.Name, right.Name],
                    scope
                ) is not { } plan
                || !HasProvenRecordInput(
                    function,
                    2,
                    input.Tag.Name,
                    input.Width
                ) || !HasCaseRecordInput(function, 3, record))
            {
                return false;
            }

            int simple = Label();
            int common = Label();
            int other = Label();
            int write = Label();
            int late = Label();
            int mismatch = Label();
            int invalid = Label();
            int malformed = Label();
            owner.EmitTuplePart(2, input.Index, 4);
            owner.EmitTupleCheck(4, 2, failure);
            EmitFrameAllocation(5, 10);
            EmitFrameInitialization(0, 6);
            SaveOutgoingX(4, 6);
            SaveOutgoingX(3, 7);
            SaveOutgoingX(2, 8);
            SaveOutgoingX(0, 9);
            owner.EmitConstant(clock.Value, 0);
            var at = EmitBranchCall(clock.Call, location);
            EmitSavedTupleField(
                YRegisterTag,
                7,
                radius,
                5
            );
            EmitSavedTupleField(
                YRegisterTag,
                7,
                payloadIndex,
                4
            );
            owner.EmitCallLine(length, at);
            at = CallLocation(length, at);
            EmitSizeInstruction(length.Function, 0, 1);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(YRegisterTag, 3);
            SaveOutgoingX(0, 2);
            owner.Op(IsGreaterOrEqual, LabelTag, invalid);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                MaximumBitSize,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(minimum);
            owner.EmitTuplePart(
                6,
                1,
                0,
                YRegisterTag
            );
            owner.EmitArithmeticLine(division.SourceLine, ref at);
            EmitCheckedArithmetic(division.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(ratio);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, invalid);
            LengthOperand();
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.Op(IsGreaterOrEqual, LabelTag, invalid);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            LengthOperand();
            EmitSavedTupleField(
                YRegisterTag,
                7,
                center,
                6
            );
            EmitSavedTupleField(
                YRegisterTag,
                7,
                firstIndex,
                1
            );
            EmitSavedTupleField(
                YRegisterTag,
                7,
                lastIndex,
                0
            );
            owner.EmitTuplePart(
                8,
                field.Index,
                0,
                YRegisterTag
            );
            owner.Op(BifTwo, LabelTag, simple);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, element.Function, 2));
            owner.LiteralOperand(index);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitAtomTest(0, key.Name, simple);
            EmitEditedPayload(
                plan,
                malformed,
                common,
                at
            );
            Mark(simple);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(6, 2);
            owner.EmitSlotKills([0, 1, 7, 9]);
            ReloadOutgoingY(8, 0);
            EmitBranchCall(direct, at);
            Mark(common);
            owner.EmitCallLine(second, location);
            EmitSizeInstruction(second.Function, 0, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            LengthOperand();
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitSlotKills([3]);
            ReloadOutgoingY(4, 0);
            EmitBranchCall(compare, CallLocation(second, location));
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, mismatch);
            EmitCheckedArithmetic(ErlangOperators.Minus, 0, late);
            owner.Operand(YRegisterTag, 6);
            owner.Operand(YRegisterTag, 5);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsLess, LabelTag, late);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.Operand(YRegisterTag, 2);
            EmitCheckedArithmetic(ErlangOperators.Plus, 0, late);
            owner.EmitTypedRegister(6, NumberTypeBits, registerTag: YRegisterTag);
            owner.EmitTypedRegister(5, NumberTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsLess, LabelTag, late);
            owner.Operand(YRegisterTag, 2);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.EmitTuplePart(
                8,
                window.Field,
                0,
                YRegisterTag
            );
            owner.Op(NumericEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(window.Key);
            owner.EmitConstant(window.Yes, 0);
            JumpTo(write);
            Mark(other);
            owner.EmitConstant(window.No, 0);
            Mark(write);
            EmitOwnedRecordHeap(input.Width + 7, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(window.Wrap);
            owner.Operand(YRegisterTag, 4);
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, input.Width);
            owner.EmitTypedRegister(8, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, window.Field + 1);
            long yes = (long)window.Yes.Value;
            long no = (long)window.No.Value;
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                Math.Min(yes, no),
                Math.Max(yes, no)
            );
            owner.Operand(BeamWire.UnsignedTag, window.Saved + 1);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(window.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(10);
            Mark(late);
            owner.EmitConstant(window.Late, 0);
            owner.EmitFrameReturn(10);
            Mark(mismatch);
            owner.EmitConstant(window.Mismatch, 0);
            owner.EmitFrameReturn(10);
            Mark(invalid);
            owner.EmitConstant(reason, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitRetiredBranch(raise, 10, location);
            Mark(malformed);
            owner.EmitLine(new(plan.Match.PreprocessorFile ?? location.File, plan.Match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 1);

            return true;

            void LengthOperand() => owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                low,
                MaximumBitSize,
                registerTag: YRegisterTag
            );
        }
    }
}
