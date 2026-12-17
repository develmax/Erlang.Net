using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MappedListItem(
            Expr.Call Call,
            Term First,
            Term Second,
            MappedListItem? Alternative = null
        );

        private static bool ReadListFields(Pattern shape, out Erlang.Pattern.Variable[] fields)
        {
            fields = [];
            if (shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable context, Erlang.Pattern.Variable input] } tuple
                || !IndependentVariables(tuple.Items) || tuple.Items.Any(IsWildcard))
            {
                return false;
            }

            fields = [tag, context, input];

            return true;
        }

        private bool TryEmitFixedListResults(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable text, var literal] } split,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: var elements, Tail: null }],
                            Body: Expr.Sequence { Items: var sequence }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Call fallback }
                        ]
                    }
                }]
                || elements.Count < 4 || elements.Count > 64 || elements.Count + 1 != sequence.Count
                || !BindActionCall(ref split) || !TryFoldSourceConstant(literal, out var delimiter)
                || !HasOrdinaryClosedTryTarget(fallback))
            {
                return false;
            }

            Erlang.Pattern.Variable? whole = null;
            if (pattern is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out whole, out pattern) || IsWildcard(whole))
                {
                    return false;
                }
            }

            if (!ReadListFields(pattern, out var fields) || fields[2].Name != text.Name)
            {
                return false;
            }

            Term? reason = null;
            if (whole is not null)
            {
                if (!MatchesVariables(fallback.Arguments, whole))
                {
                    return false;
                }
            }
            else if (fallback.Arguments is [Expr.Variable context, Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable input] }]
                && context.Name == fields[1].Name && input.Name == fields[2].Name)
            {
                reason = tag.Value;
            }
            else
            {
                return false;
            }

            Erlang.Pattern.Variable[] inputs = whole is null ? fields : [.. fields, whole];
            if (!IndependentVariables(elements, inputs) || elements.Any(IsWildcard) || !IndependentVariables(inputs, any))
            {
                return false;
            }

            int count = elements.Count;
            List<Erlang.Pattern.Variable> results = [];
            List<MappedListItem> mapping = [];
            bool projected = whole is not null && sequence[0] is Expr.Match { Value: not Expr.Call };
            Erlang.Pattern.Variable[] reserved = projected
                ? [.. inputs, .. elements.Cast<Erlang.Pattern.Variable>(), .. sequence.OfType<Expr.Match>()
                    .Select(match => match.Pattern).OfType<Erlang.Pattern.Variable>()]
                : [];
            for (int i = 0; i < count; i++)
            {
                if (projected)
                {
                    if (sequence[i] is not Expr.Match { Pattern: Erlang.Pattern.Variable mapped, Value: var choice }
                        || IsWildcard(mapped)
                        || ReadFixedListChoice(
                            choice,
                            reserved,
                            fields,
                            (Erlang.Pattern.Variable)elements[i]
                        ) is not { } plan)
                    {
                        return false;
                    }

                    mapping.Add(plan);
                    results.Add(mapped);
                    continue;
                }

                if (sequence[i] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [Expr.Tuple tuple, var first, var second]
                        } convert
                    } || IsWildcard(result) || !HasOrdinaryClosedTryTarget(convert)
                    || !MatchesVariables(
                        tuple.Items,
                        fields[0],
                        fields[1],
                        (Erlang.Pattern.Variable)elements[i]
                    )
                    || !TryFoldSourceConstant(first, out var low) || !TryFoldSourceConstant(second, out var high))
                {
                    return false;
                }

                results.Add(result);
                mapping.Add(new MappedListItem(convert, low, high));
            }

            if (!IndependentVariables(elements.Concat(results), inputs)
                || sequence[^1] is not Expr.List { Items: var output, Tail: null } || !MatchesVariables(output, results.ToArray()))
            {
                return false;
            }

            if (!HasTupleAliasInputs(function, fields.Length))
            {
                owner.EmitTupleCheck(0, fields.Length, failure);
            }

            bool aliasLive = whole is not null;
            int invalid = Label();
            int frame = count + (aliasLive ? 1 : 2);
            int retained = frame - 1;
            int firstSlot = aliasLive ? count : count - 1;
            int contextSlot = firstSlot;
            int tagSlot = aliasLive ? 0 : retained;
            EmitFrameAllocation(1, frame);
            EmitFrameInitialization(0, count);
            SaveOutgoingX(0, retained);
            if (aliasLive)
            {
                owner.EmitTuplePart(0, 2, 0);
            }
            else
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(YRegisterTag, count);
            }

            owner.EmitConstant(delimiter, 1);
            if (!aliasLive)
            {
                ReloadOutgoingY(count, 0);
            }

            var previous = EmitBranchCall(split, location);
            if (!aliasLive)
            {
                EmitSavedTuplePart(
                    retained,
                    1,
                    YRegisterTag,
                    contextSlot
                );
            }

            for (int i = 0; i < count; i++)
            {
                owner.EmitNonemptyList(0, invalid);
                owner.EmitListParts(
                    0,
                    i == 0 ? XRegisterTag : YRegisterTag,
                    i == 0 ? 1 : firstSlot - i,
                    XRegisterTag,
                    0
                );
            }

            EmitProjectionTest(IsNil, 0, invalid);
            if (projected)
            {
                EmitFixedListChoices(mapping, retained, frame);
                Mark(invalid);
                ReloadOutgoingY(retained, 0);
                EmitProtectedProjectionTail(fallback, frame, location);

                return true;
            }

            int[] slots = new int[count - 1];
            int removed = 0;
            for (int i = 0; i < count; i++)
            {
                var item = mapping[i];
                int target = i == 0 ? 0 : 1;
                // Before trimming the penultimate input we copied the last
                // value into Y1. After trim 1 its new location is Y0.
                int source = !aliasLive && i + 1 == count ? 0 : firstSlot - i - removed;
                EmitOwnedRecordHeap(4, i == 0 ? 2 : 1);
                if (i == 0)
                {
                    EmitSavedTuplePart(
                        retained,
                        0,
                        YRegisterTag,
                        tagSlot
                    );
                    if (aliasLive)
                    {
                        EmitSavedTuplePart(
                            retained,
                            1,
                            YRegisterTag,
                            contextSlot
                        );
                    }
                }

                owner.EmitTagMatchTuple(
                    target,
                    (YRegisterTag, tagSlot - removed),
                    (YRegisterTag, contextSlot - removed),
                    (i == 0 ? XRegisterTag : YRegisterTag, i == 0 ? 1 : source)
                );

                // The next input's tuple consumes its last use. Reuse the
                // previous free slot, or the tag/context on the final item.
                if (i != 0)
                {
                    int free = i + 1 == count ? retained - removed : i == 1 && !aliasLive ? count : aliasLive ? source : source + 1;
                    SaveOutgoingX(0, free);
                    slots[i - 1] = free;
                }

                owner.EmitConstant(item.Second, 2);
                if (target != 0)
                {
                    owner.MoveToX0(XRegisterTag, target);
                }

                owner.EmitConstant(item.First, 1);
                if (i + 1 == count)
                {
                    if (!aliasLive)
                    {
                        int hole = contextSlot - removed;
                        owner.MoveRegister(
                            YRegisterTag,
                            1,
                            YRegisterTag,
                            hole
                        );
                        slots[count - 3] = hole;
                    }

                    Shrink(2);
                }
                else if (!aliasLive && i + 2 == count)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    Shrink(1);
                }
                else if (!aliasLive)
                {
                    int dead = i == 0 ? count : source;
                    EmitFrameInitialization(dead, dead + 1);
                }

                previous = EmitBranchCall(item.Call, previous);
            }

            EmitOwnedRecordHeap(count * ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            foreach (int slot in slots.Reverse())
            {
                EmitFormatCons(
                    YRegisterTag,
                    slot,
                    XRegisterTag,
                    0,
                    0
                );
            }

            owner.EmitFrameReturn(frame - removed);
            Mark(invalid);
            if (aliasLive)
            {
                ReloadOutgoingY(retained, 0);
            }
            else
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(reason!);
                owner.Operand(YRegisterTag, count);
                ReloadOutgoingY(contextSlot, 0);
            }

            EmitProtectedProjectionTail(fallback, frame, location);

            return true;

            void Shrink(int amount)
            {
                removed += amount;
                EmitRangeTrim(amount, frame - removed);
                for (int index = 0; index < slots.Length; index++)
                {
                    slots[index] -= amount;
                }
            }
        }
    }
}
