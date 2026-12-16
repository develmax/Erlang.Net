using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record InterleavedDecodePart(
            SequenceRequired? Required,
            SequenceRead? Reader,
            DefaultSequenceField? Optional,
            CheckedSequenceRead? Check = null
        );

        private bool TryEmitInterleavedNamedSequenceDecoder(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || function.Clauses is not
                [
                    {
                        Guard: null,
                        Patterns: [Pattern.Variable input, Pattern.Variable tags],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable parsed,
                                Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Variable source, Expr.Variable tagInput]
                                } matcher
                            },
                                ..,
                                var tailCheck,
                                Expr.Match
                            {
                                Pattern: Pattern.Variable output,
                                Value: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } result
                            },
                                Expr.Variable returned
                            ]
                        } sequence
                    }
                ]
                || !DistinctBindings(
                    input,
                    tags,
                    parsed,
                    output
                )
                || source.Name != input.Name || tagInput.Name != tags.Name || returned.Name != output.Name
                || !entries.TryGetValue((matcher.Function, 2), out int matcherEntry))
            {
                return false;
            }

            int count = result.Items.Count - 1;
            if (count < 1 || count + 1 >= FirstReservedXRegister)
            {
                return false;
            }

            var bindings = new HashSet<string>(StringComparer.Ordinal) { input.Name, tags.Name, parsed.Name, output.Name };
            var parts = new InterleavedDecodePart[count];
            SequenceRead? rename = null;
            string remaining = parsed.Name;
            int item = 1;
            int end = sequence.Items.Count - 3;
            for (int index = 0; index < count; index++)
            {
                if (item >= end)
                {
                    return false;
                }

                Expr member = result.Items[index + 1];
                if (sequence.Items[item] is Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable value, Pattern.Variable rest] },
                        Value: Expr.Case choice
                    })
                {
                    if (member is not Expr.Variable outputMember || outputMember.Name != value.Name
                        || !DistinctBindings(value, rest) || !bindings.Add(value.Name) || !bindings.Add(rest.Name)
                        || (ReadDefaultSequenceField(
                            choice,
                            remaining,
                            bindings,
                            allowLiteralMiddleArgument: true,
                            allowChecks: true
                        ) ?? ReadBoundedTaggedSequenceField(choice, remaining, bindings)
                        ?? ReadUntaggedOptional(choice, remaining, bindings)) is not { } optional)
                    {
                        return false;
                    }

                    parts[index] = new(null, null, optional);
                    remaining = rest.Name;
                    item++;
                    continue;
                }

                if (item + 1 >= end || ReadRequiredPart(
                    sequence.Items[item],
                    sequence.Items[item + 1],
                    remaining,
                    member,
                    bindings
                ) is not { } required)
                {
                    return false;
                }

                if (index == 0 && ReadSequenceNamedValue(required.Read, required.Payload.Name, bindings) is { } named)
                {
                    parts[index] = new(required, named.Decode, null);
                    rename = named.Rename;
                }
                else if (ReadCheckedSequence(required, bindings) is { } check
                    && (index + 1 < count || check.Enumeration is null))
                {
                    parts[index] = new(
                        required,
                        check.Invocation,
                        null,
                        check
                    );
                }
                else
                {
                    return false;
                }

                remaining = required.Rest.Name;
                item += 2;
            }

            var unexpected = ReadCheckedDecoderTail(tailCheck, remaining);
            if (item != end || unexpected is null && !IsIgnoredListTail(tailCheck, remaining)
                || rename is null && parts.All(part => part.Optional is null
                    && part.Check is { Measurement: null, Bounds: null, Conversion: null, Enumeration: null, Rejection: null }))
            {
                return false;
            }

            // A split writes the rest before the call. Its result can take the old cursor's
            // slot. A branch join in x0 ends the lifetime of the spill for the next rest.
            bool ResumeInX(int index) =>
                index + 1 < count && (parts[index + 1].Optional is null
                    || index + 2 == count && unexpected is null);
            int frame = 0;
            int used = 0;
            bool cursorSaved = false;
            for (int index = 0; index < count; index++)
            {
                bool last = index + 1 == count;
                bool optional = parts[index].Optional is not null;
                if (!cursorSaved && (!last || optional && unexpected is not null))
                {
                    used++;
                }

                if (!last || unexpected is not null)
                {
                    used++;
                }

                frame = Math.Max(frame, used);
                cursorSaved = !optional || !ResumeInX(index);
                if (!cursorSaved)
                {
                    used--;
                }
            }

            var branches = new (int Missing, int Joined)[count];
            for (int index = 0; index < count; index++)
            {
                if (parts[index].Optional is not null)
                {
                    branches[index] = (Label(), Label());
                }
            }

            int hasExtra = unexpected is null ? 0 : Label();
            var missing = new int[count];
            for (int index = count - 1; index >= 0; index--)
            {
                if (parts[index].Required is not null)
                {
                    missing[index] = Label();
                }
            }

            EmitGeneralFrame(2, slots: frame);
            BeamSourceLocation previous = location;
            Invoke(new(matcher, matcherEntry, Nil.Value), withOptions: false);
            var failures = new List<(int Label, int? Slot, Expr.Match Match)>();
            var outputSlots = new List<int>();
            var invalid = new List<(int Label, CheckedSequenceRead Check)>();
            int? inputSlot = null;
            int nextSlot = frame - 1;
            int trimmed = 0;

            for (int index = 0; index < count; index++)
            {
                var part = parts[index];
                bool last = index == count - 1;
                if (part.Optional is { } optional)
                {
                    int saved = inputSlot ?? nextSlot--;
                    bool resume = ResumeInX(index);
                    previous = EmitCheckedOptionalColumn(
                        optional,
                        inputSlot,
                        saved,
                        nextSlot,
                        branches[index],
                        previous,
                        resume,
                        last,
                        unexpected is null,
                        frame
                    );
                    if (!last)
                    {
                        outputSlots.Add(saved);
                    }

                    inputSlot = resume ? null : nextSlot--;
                    continue;
                }

                int kind = inputSlot.HasValue ? YRegisterTag : XRegisterTag;
                int register = inputSlot.GetValueOrDefault();
                failures.Add((missing[index], inputSlot, part.Required!.Split));
                owner.Op(IsNonemptyList, LabelTag, missing[index]);
                owner.Operand(kind, register);
                bool discardTail = last && unexpected is null;
                owner.Op(discardTail ? GetHead : GetList, kind, register);
                owner.Operand(XRegisterTag, 0);
                if (!discardTail)
                {
                    owner.Operand(YRegisterTag, nextSlot);
                }

                owner.EmitConstant(part.Reader!.Options, 1);
                if (discardTail && inputSlot == 1 && outputSlots.Count == 1 && outputSlots[0] == 0)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    outputSlots[0] = 1;
                    trimmed = 1;
                    EmitRangeTrim(trimmed, frame - trimmed);
                }
                else if (discardTail && inputSlot == 0)
                {
                    trimmed = 1;
                    owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, frame - 1);
                }
                else if (inputSlot is int dead)
                {
                    owner.InitStackSlot(dead);
                }

                Invoke(part.Reader, withOptions: false);
                if (index == 0 && rename is not null)
                {
                    Invoke(rename, withOptions: true);
                }
                else if (part.Check?.Measurement is { } measurement)
                {
                    int failure = Label();
                    invalid.Add((failure, part.Check));
                    previous = EmitForwardedChoiceMeasurementCheck(measurement, failure, previous);
                }
                else if (part.Check?.Conversion is { } convert)
                {
                    owner.EmitCallLine(convert, previous);
                    previous = CallLocation(convert, previous);
                    Call(convert.Module, convert.Function, 1);
                }

                if (!last)
                {
                    int outputSlot = inputSlot ?? nextSlot - 1;
                    outputSlots.Add(outputSlot);
                    if (part.Check?.Enumeration is { } enumeration)
                    {
                        EmitDecodedEnum(enumeration, outputSlot);
                    }
                    else if (part.Check?.Rejection is null)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            YRegisterTag,
                            outputSlot
                        );
                    }

                    inputSlot = nextSlot;
                    nextSlot = Math.Min(nextSlot, outputSlot) - 1;
                }

                if (part.Check?.Rejection is { } rejected)
                {
                    int failure = Label();
                    int ready = Label();
                    invalid.Add((failure, part.Check));
                    var choices = rejected.Alternatives.Reverse().Select(arm => (arm.Key, arm.Value, Label: Label())).ToArray();
                    EmitIntegerSelect(choices, failure);
                    foreach (var branch in choices)
                    {
                        Mark(branch.Label);
                        owner.EmitConstant(branch.Value, last ? 0 : outputSlots[^1], last ? XRegisterTag : YRegisterTag);
                        if (branch.Label != choices[^1].Label)
                        {
                            JumpTo(ready);
                        }
                    }

                    Mark(ready);
                }

                if (part.Check?.Bounds is { } bounds)
                {
                    int failure = Label();
                    invalid.Add((failure, part.Check));
                    EmitRangeTests(part.Reader.Call, bounds, failure);
                }
            }

            bool extraInRegister = parts[^1].Optional is not null;
            int extraKind = extraInRegister ? XRegisterTag : YRegisterTag;
            int extraRegister = extraInRegister ? 1 : nextSlot;
            if (unexpected is not null)
            {
                owner.EmitNilTest(extraKind, extraRegister, hasExtra);
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, count + 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTupleHeader(XRegisterTag, count + 1);
            owner.LiteralOperand(tag);
            foreach (int slot in outputSlots)
            {
                owner.Operand(YRegisterTag, slot - trimmed);
            }

            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame - trimmed);
            if (unexpected is { } error)
            {
                Mark(hasExtra);
                EmitCheckedDecoderTailExit(
                    error.Call,
                    error.Tags,
                    extraKind,
                    extraRegister,
                    frame
                );
            }

            foreach (var rejected in invalid.AsEnumerable().Reverse())
            {
                Mark(rejected.Label);
                EmitSequenceCheckExit(rejected.Check, frame);
            }

            EmitDecoderFailures(failures);

            return true;

            void Invoke(SequenceRead call, bool withOptions)
            {
                if (withOptions)
                {
                    owner.EmitConstant(call.Options, 1);
                }

                owner.EmitCallLine(call.Call, previous);
                previous = CallLocation(call.Call, previous);
                owner.EmitFieldCall(2, call.Entry);
            }
        }

        private DefaultSequenceField? ReadUntaggedOptional(
            Expr.Case choice,
            string previous,
            IReadOnlySet<string> bindings
        )
        {
            if (ReadOptionalSequencePart(choice, previous, bindings) is not { Tag: null } optional)
            {
                return null;
            }

            return new(
                new Integer(0),
                optional.Read.Call,
                optional.Read.Entry,
                optional.Read.Options,
                optional.Omitted,
                Untagged: true
            );
        }
    }
}
