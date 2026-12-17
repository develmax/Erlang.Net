using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // An unconverted suffix consumes the remaining list without another call.
        // Only the cursor must survive the last decoder. From that point onward
        // the live prefix grows in X registers, one tagged field at a time.
        private bool TryEmitTaggedSequenceSuffix(
            Expr.Call matcher,
            int matcherEntry,
            Expr.Sequence sequence,
            Expr.Case extra,
            Expr.Tuple result,
            Atom tag,
            string remaining,
            HashSet<string> bindings
        )
        {
            int fields = result.Items.Count - 1;
            if (fields < 2 || fields + 2 >= FirstReservedXRegister || sequence.Items.Count != 2 * fields + 4
                || !HasOrdinaryClosedTryTarget(matcher) || recursiveClosure is not null || owner.OnLoadFunction is not null)
            {
                return false;
            }

            var parts = new SequenceRequired[fields];
            var calls = new List<CheckedSequenceRead>();
            var wrappers = new Atom?[fields];
            for (int index = 0; index < fields; index++)
            {
                if (ReadRequiredPart(
                    sequence.Items[2 * index + 1],
                    sequence.Items[2 * index + 2],
                    remaining,
                    result.Items[index + 1],
                    bindings
                ) is not { } part)
                {
                    return false;
                }

                parts[index] = part;
                remaining = part.Rest.Name;
                if (part.Read is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, var body] })
                {
                    wrappers[index] = wrapper;
                    if (body is Expr.Variable source && source.Name == part.Payload.Name)
                    {
                        continue;
                    }

                    if (index + 1 != fields || ReadSequenceCall(body, part.Payload.Name) is null)
                    {
                        return false;
                    }

                    part = part with
                    {
                        Read = body
                    };
                }

                if (calls.Count != index || ReadCheckedSequence(part, bindings) is not { Measurement: null, Conversion: null, Enumeration: null, Rejection: null } check
                    || !HasOrdinaryClosedTryTarget(check.Invocation.Call)
                    || ReadSequenceCall(part.Read, part.Payload.Name) is null && check.Bounds is null)
                {
                    return false;
                }

                calls.Add(check);
            }

            if (calls.Count == 0 || wrappers[^1] is null || !IsIgnoredListTail(extra, remaining)
                || calls.All(call => call.Bounds is null))
            {
                return false;
            }

            bool allCalled = calls.Count == fields;
            int frame = allCalled ? fields : calls.Count == 1 ? 1 : calls.Count + 1;
            int trimmed = 0;
            int cursor = 0;
            var missing = new int[fields];
            var invalid = new int[calls.Count];
            var inputs = new (int Tag, int Register)[fields];
            var outputs = new int[calls.Count - 1];
            var previous = location;
            EmitGeneralFrame(2, slots: frame);
            EmitSequenceDecoderCall(
                matcher,
                null,
                matcherEntry,
                ref previous
            );
            for (int index = 0; index < calls.Count; index++)
            {
                var check = calls[index];
                var read = check.Invocation;
                bool last = index + 1 == fields;
                int sourceTag = index == 0 ? XRegisterTag : YRegisterTag;
                int next = index == 0 ? frame - 1 : frame - index - 2;
                Split(index, sourceTag, cursor);
                owner.Op(last ? GetHead : GetList, sourceTag, cursor);
                owner.Operand(XRegisterTag, 0);
                if (!last)
                {
                    owner.Operand(YRegisterTag, next);
                }

                owner.EmitConstant(read.Options, 1);
                if (last)
                {
                    if (fields == 2)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            1
                        );
                        outputs[0] = 1;
                    }

                    trimmed = 1;
                    EmitRangeTrim(trimmed, frame - trimmed);
                }
                else if (index > 0)
                {
                    owner.InitStackSlot(cursor);
                }

                EmitSequenceDecoderCall(
                    read.Call,
                    null,
                    read.Entry,
                    ref previous
                );
                if (index < outputs.Length)
                {
                    outputs[index] = index == 0 ? frame - 2 : cursor;
                    SaveOutgoingX(0, outputs[index]);
                }

                if (check.Bounds is { } bounds)
                {
                    invalid[index] = Label();
                    EmitRangeTests(read.Call, bounds, invalid[index]);
                }

                cursor = next;
            }

            int recordWords = fields + 2;
            if (allCalled)
            {
                EmitTaggedRegisterResult(wrappers[^1]!, additionalHeapWords: recordWords);
            }
            else
            {
                for (int index = calls.Count; index < fields; index++)
                {
                    bool last = index + 1 == fields;
                    int output = index - calls.Count + 1;
                    int sourceTag = output == 1 ? YRegisterTag : XRegisterTag;
                    int source = output == 1 ? cursor : output;
                    Split(index, sourceTag, source);
                    EmitOwnedRecordHeap(3 + (last ? recordWords : 0), output == 1 ? 1 : output + 1);
                    owner.Op(last ? GetHead : GetList, sourceTag, source);
                    owner.Operand(XRegisterTag, output);
                    if (!last)
                    {
                        owner.Operand(XRegisterTag, output + 1);
                    }

                    EmitTaggedValue(wrappers[index]!, output, output);
                }
            }

            owner.EmitTupleHeader(XRegisterTag, fields + 1);
            owner.LiteralOperand(tag);
            foreach (int slot in outputs)
            {
                owner.Operand(YRegisterTag, slot - trimmed);
            }

            for (int register = 0; register <= fields - calls.Count; register++)
            {
                owner.Operand(XRegisterTag, register);
            }

            owner.EmitFrameReturn(frame - trimmed);
            for (int index = invalid.Length - 1; index >= 0; index--)
            {
                if (invalid[index] != 0)
                {
                    Mark(invalid[index]);
                    EmitSequenceCheckExit(calls[index], frame);
                }
            }

            for (int index = fields - 1; index >= 0; index--)
            {
                EmitColumnMatchFailure(
                    missing[index],
                    parts[index].Split,
                    inputs[index].Tag,
                    inputs[index].Register
                );
            }

            return true;

            void Split(int index, int inputTag, int register)
            {
                inputs[index] = (inputTag, register);
                missing[index] = Label();
                owner.Op(IsNonemptyList, LabelTag, missing[index]);
                owner.Operand(inputTag, register);
            }
        }
    }
}
