using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitFilteredNamedSequenceDecoder(
            IReadOnlyList<Expr> items,
            Pattern.Variable first,
            Pattern.Variable second,
            Pattern.Variable list,
            Expr.Call read
        )
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || items is not [_, ..,
                    Expr.Match
                {
                    Pattern: Pattern.Variable checkedTail,
                    Value: Expr.Call
                    {
                        Module: null,
                        DynamicRemote: false,
                        Arguments: [Expr.Variable extra, var filterOptions]
                    } filter
                },
                    var tailCheck,
                    Expr.Match
                {
                    Pattern: Pattern.Variable output,
                    Value: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple
                },
                    Expr.Variable returned]
                || tuple.Items.Count is < 4 or >= FirstReservedXRegister || items.Count < tuple.Items.Count + 6
                || returned.Name != output.Name
                || !DistinctBindings(
                    first,
                    second,
                    list,
                    checkedTail,
                    output
                )
                || !owner.emptyComprehensionScans.Contains((filter.Function, 2))
                || ReadLocalSingletonArgument(filterOptions) is not Nil
                || !entries.TryGetValue((filter.Function, 2), out int scanner)
                || ReadCheckedDecoderTail(tailCheck, checkedTail.Name) is null)
            {
                return false;
            }

            var reserved = new HashSet<string>(StringComparer.Ordinal)
                { first.Name, second.Name, list.Name, output.Name, checkedTail.Name };
            var required = new List<PrefixedDecodeField>();
            string current = list.Name;
            int member = 1;
            int item = 1;
            // A named default consumes one statement and supplies one result.
            // A mandatory split consumes two statements, a trailing option one.
            (DefaultSequenceField Decoder, SequenceRead Convert)? leading = null;
            if (items[item] is Expr.Match
                {
                    Pattern: Pattern.Tuple { Items: [Pattern.Variable initial, Pattern.Variable continuation] },
                    Value: Expr.Case decision
                })
            {
                if (tuple.Items[member] is not Expr.Variable name || name.Name != initial.Name
                    || !DistinctBindings(initial, continuation) || !reserved.Add(initial.Name) || !reserved.Add(continuation.Name)
                    || ReadNamedDefault(decision, current, reserved) is not { } prefix)
                {
                    return false;
                }

                leading = prefix;
                current = continuation.Name;
                item++;
                member++;
            }

            while (item + 1 < items.Count - 4 && member < tuple.Items.Count
                && items[item] is Expr.Match { Pattern: Erlang.Pattern.List })
            {
                if (ReadRequiredPart(
                    items[item],
                    items[item + 1],
                    current,
                    tuple.Items[member],
                    reserved
                ) is not { } field)
                {
                    return false;
                }

                if (ReadDecodeCall(field.Read, field.Payload.Name, allowRemote: true) is { Convert: null } decoded)
                {
                    required.Add(new(
                        field,
                        decoded.Decode with { Module = decoded.Module },
                        decoded.Entry,
                        decoded.Tags
                    ));
                }
                else if (ReadSequenceNamedValue(field.Read, field.Payload.Name, reserved) is { } named)
                {
                    required.Add(new(
                        field,
                        named.Decode.Call,
                        named.Decode.Entry,
                        named.Decode.Options,
                        named.Rename
                    ));
                }
                else
                {
                    return false;
                }

                current = field.Rest.Name;
                member++;
                item += 2;
            }

            // With two or more mandatory splits, the cursor always occupies
            // the slot immediately above the next tail. A single split has
            // a different interval ordering and is handled elsewhere.
            int count = tuple.Items.Count - member;
            if (required.Count < 2 || count < 1 || items.Count - 4 - item != count)
            {
                return false;
            }

            var suffix = new (DefaultSequenceField? Field, OptionalDecode? Choice)[count];
            for (int index = 0; index < suffix.Length; index++)
            {
                if (items[item++] is not Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable value, Pattern.Variable remaining] },
                        Value: Expr.Case test
                    }
                    || tuple.Items[member++] is not Expr.Variable result || result.Name != value.Name
                    || !DistinctBindings(value, remaining) || !reserved.Add(value.Name) || !reserved.Add(remaining.Name))
                {
                    return false;
                }

                if (ReadDefaultSequenceField(
                    test,
                    current,
                    reserved,
                    allowRemote: true
                ) is { } optional)
                {
                    suffix[index] = (optional, null);
                }
                else if (index + 1 < count && ReadWholeOptionalChoice(test, current, reserved) is { Choices: { } alternatives } choice
                    && alternatives.All(arm => arm.Call.Convert is null))
                {
                    suffix[index] = (null, choice);
                }
                else
                {
                    return false;
                }

                current = remaining.Name;
            }

            if (current != extra.Name)
            {
                return false;
            }

            int frame = tuple.Items.Count;
            var prefixLabels = leading is null ? default : (Missing: Label(), Joined: Label());
            var branches = suffix.Select(part => (
                Arms: part.Choice?.Choices?.Select(arm => (Choice: arm, Label: Label())).ToArray(),
                Missing: Label(),
                Joined: Label()
            )).ToArray();
            int firstFailure = owner.nextLabel + required.Count - 1;
            owner.nextLabel = firstFailure + 1;
            EmitGeneralFrame(2, slots: frame);
            owner.EmitCallLine(read, location);
            Call(read.Module, read.Function, 2);
            var results = new List<int>();
            var failures = new List<(int Label, int? Slot, Expr.Match Match)>();
            int firstSlot = frame - 1;
            var previous = CallLocation(read, location);
            if (leading is { } start)
            {
                results.Add(firstSlot);
                SaveOutgoingX(0, firstSlot);
                previous = EmitTaggedOptionalDecoder(
                    start.Decoder,
                    start.Convert,
                    firstSlot,
                    firstSlot - 1,
                    prefixLabels,
                    previous,
                    sourceInX0: true,
                    leaveInRegisters: true
                );
                firstSlot--;
            }

            var tail = EmitRequiredSequencePrefix(
                required,
                firstSlot,
                firstFailure,
                previous,
                results,
                failures
            );

            int slot = tail.Tail;
            previous = tail.Location;
            for (int index = 0; index < suffix.Length; index++)
            {
                int cursor = slot - index;
                results.Add(cursor);
                var (arms, missing, joined) = branches[index];
                if (arms is not null)
                {
                    EmitTaggedOptionalChoices(
                        suffix[index].Choice!,
                        cursor,
                        cursor - 1,
                        false,
                        missing,
                        joined,
                        arms,
                        previous
                    );
                    previous = CallLocation(arms[^1].Choice.Call.Decode, previous);
                }
                else
                {
                    previous = EmitTaggedOptionalDecoder(
                        suffix[index].Field!,
                        null,
                        cursor,
                        cursor - 1,
                        (missing, joined),
                        previous,
                        sourceInX0: false,
                        leaveInRegisters: index + 1 == count
                    );
                }
            }

            // The closed empty scan still runs and can fail on malformed
            // input. Its only normal result is nil, so the exit is dead.
            owner.EmitConstant(Nil.Value, 1);
            owner.EmitCallLine(filter, previous);
            owner.EmitFieldCall(2, scanner);
            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            owner.LiteralOperand(tag);
            foreach (int result in results)
            {
                owner.Operand(YRegisterTag, result);
            }

            owner.EmitFrameReturn(frame);
            EmitDecoderFailures(failures);

            return true;
        }
    }
}
