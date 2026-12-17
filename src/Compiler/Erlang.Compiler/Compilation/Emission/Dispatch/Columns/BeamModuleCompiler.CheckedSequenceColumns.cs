using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedSequenceRead(
            SequenceRead Invocation,
            TaggedBranchRange? Bounds = null,
            ForwardedChoiceMeasurement? Measurement = null,
            Expr.Call? Conversion = null,
            DecodedEnum? Enumeration = null,
            (SortedDictionary<int, Atom> Alternatives, Expr.Call Exit, List<Atom> Tags)? Rejection = null
        );

        private CheckedSequenceRead? ReadCheckedSequence(SequenceRequired part, HashSet<string> reserved)
        {
            if (ReadSequenceCall(part.Read, part.Payload.Name) is { } direct)
            {
                return new(direct);
            }

            if (ReadDecodeCall(part.Read, part.Payload.Name) is { Convert: { } conversion } converted)
            {
                return new(new(converted.Decode, converted.Entry, converted.Tags), Conversion: conversion);
            }

            if (ReadDecodedEnum(part.Read) is { } enumeration && !reserved.Contains(enumeration.Fallback)
                && ReadSequenceCall(enumeration.Call, part.Payload.Name) is { } invocation)
            {
                return new(invocation, Enumeration: enumeration);
            }

            if (part.Read is Expr.Case { Value: Expr.Call call } decision
                && decision.Clauses.Count >= 3
                && decision.Clauses[^1] is { Guard: null, Patterns: [Erlang.Pattern.Variable other] } failed
                && other.Name != VariableScopeNames.Wildcard && !reserved.Contains(other.Name)
                && ReadTaggedExit(failed.Body, other.Name) is { } rejected && IsDecoderIntrinsic(rejected.Call)
                && ReadSequenceCall(call, part.Payload.Name) is { } reader
                && (InferPairFacts(call) & PairFacts.Integer) != 0
                && ReadDecodedAlternatives(decision) is { } alternatives)
            {
                return new(reader, Rejection: (alternatives, rejected.Call, rejected.Tags));
            }

            if (ReadSequenceBounds(part.Read, part.Payload.Name, reserved) is { } bounded
                && IsDecoderIntrinsic(bounded.Bounds.Exit)
                && part.Read is Expr.Block
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable local }, _
                ]
                    }
                } && reserved.Add(local.Name))
            {
                return new(bounded.Read, bounded.Bounds);
            }

            if (ReadForwardedChoiceMeasurement(part.Read, part.Payload.Name, part.Output.Name) is not { } measured
                || part.Read is not Expr.Block
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable value },
                    Expr.Match { Pattern: Erlang.Pattern.Variable size }, _
                ]
                    }
                } || !reserved.Add(value.Name) || !reserved.Add(size.Name))
            {
                return null;
            }

            var decoder = measured.Decoder;

            return new(new(
                decoder.Decode,
                decoder.Entry,
                decoder.Tags,
                decoder.Module
            ), Measurement: measured);
        }

        private void EmitSequenceCheckExit(CheckedSequenceRead item, int frame)
        {
            if (item.Rejection is { } rejected)
            {
                EmitTaggedExit(
                    rejected.Exit,
                    rejected.Tags,
                    location,
                    framed: true,
                    frameSlots: frame
                );
            }
            else if (item.Bounds is { } range)
            {
                EmitRangeExit(range, CallLocation(range.Exit, location), frame);
            }
            else if (item.Measurement is { } measured)
            {
                owner.EmitConstant(measured.Reason, 0);
                owner.EmitCallLine(measured.Exit, location);
                EmitCheckedDecoderExit(measured.Exit, frame);
            }
        }

        private BeamSourceLocation EmitCheckedOptionalColumn(
            DefaultSequenceField field,
            int? input,
            int saved,
            int tail,
            (int Missing, int Joined) labels,
            BeamSourceLocation previous,
            bool resumeInX,
            bool last,
            bool ignoreTail,
            int frame
        )
        {
            bool discard = last && ignoreTail;
            int kind = input.HasValue ? YRegisterTag : XRegisterTag;
            int source = input.GetValueOrDefault();
            if (input is null && !discard)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    saved
                );
            }

            owner.Op(IsNonemptyList, LabelTag, labels.Missing);
            owner.Operand(kind, source);
            owner.Op(discard ? GetHead : GetList, kind, source);
            owner.Operand(XRegisterTag, 0);
            if (!discard)
            {
                owner.Operand(YRegisterTag, tail);
            }

            if (!field.Untagged)
            {
                owner.EmitTupleCheck(0, 2, labels.Missing);
                owner.EmitTupleElement(0, 1);
                owner.Op(ExactEqualTest, LabelTag, labels.Missing);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(field.Tag);
                owner.EmitTupleElement(1, 0);
            }

            EmitOptionalFieldArguments(field.Tags, field.MiddleArgument);
            if (!discard || input.HasValue)
            {
                owner.InitStackSlot(saved);
            }

            EmitSequenceDecoderCall(
                field.Decoder,
                field.Module,
                field.Entry,
                ref previous
            );
            int invalid = 0;
            if (field.Bounds is { } bounds)
            {
                invalid = Label();
                // With no tail copy left, the upper test can branch straight to the join.
                // Only the proven integer domain permits replacing =< U with < U + 1.
                EmitRangeTests(
                    field.Decoder,
                    bounds,
                    invalid,
                    provenInteger: true,
                    upperSuccess: discard ? labels.Joined : null
                );
            }
            else if (field.Measurement is { } measurement)
            {
                invalid = Label();
                previous = EmitForwardedChoiceMeasurementCheck(measurement, invalid, previous);
            }

            int destination = last ? XRegisterTag : YRegisterTag;
            int result = last ? 0 : saved;
            if (field.Enumeration is { } alternatives)
            {
                EmitDecodedEnum(
                    alternatives,
                    result,
                    destination,
                    labels.Joined,
                    resumeInX ? tail : null
                );
            }
            else
            {
                Term? literal = !last && invalid == 0 ? ReadConstantCallResult(field.Decoder) : null;
                if (!last && literal is null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        saved
                    );
                }

                if (resumeInX || last && !discard)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        tail,
                        XRegisterTag,
                        last ? 1 : 0
                    );
                }

                if (literal is not null)
                {
                    owner.EmitConstant(literal, saved, YRegisterTag);
                }

                if (!discard || field.Bounds?.Upper is null)
                {
                    JumpTo(labels.Joined);
                }
            }

            if (invalid != 0)
            {
                Mark(invalid);
                EmitSequenceCheckExit(
                    new(new(field.Decoder, field.Entry, field.Tags), field.Bounds, field.Measurement),
                    frame
                );
            }

            Mark(labels.Missing);
            if (!discard)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    saved,
                    resumeInX || last ? XRegisterTag : YRegisterTag,
                    last ? 1 : resumeInX ? 0 : tail
                );
            }

            owner.EmitConstant(field.Default, result, destination);
            Mark(labels.Joined);

            return previous;
        }
    }
}
