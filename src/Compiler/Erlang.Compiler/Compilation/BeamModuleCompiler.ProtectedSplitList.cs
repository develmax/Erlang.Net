using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedListItem(
            Expr.Call Call,
            Term Start,
            Term End,
            Term Extra
        );

        private BoundRejection? ReadSplitFailure(Expr expression, Erlang.Pattern.Variable line, Erlang.Pattern.Variable text)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable position, Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable input] }
                ]
                } reject
                || !HasOrdinaryClosedTryTarget(reject) || position.Name != line.Name || input.Name != text.Name)
            {
                return null;
            }

            return new BoundRejection(reject, reason.Value);
        }

        private bool TryEmitProtectedSplitList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: var tuple, Value: Expr.Variable actual },
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable payload, var seed] } split,
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.List { Items: var parts, Tail: null }], Guard: null,
                                Body: Expr.Case
                                {
                                    Value: Expr.Catch { Operand: Expr.List { Items: var items, Tail: null } },
                                    Clauses: [
                                    {
                                        Patterns: [Erlang.Pattern.Variable value], Guard: var check, Body: Expr.Variable returned
                                    },
                                    { Patterns: [Erlang.Pattern.Variable invalid], Guard: null, Body: var malformed }
                                        ]
                                }
                            },
                            { Patterns: [Erlang.Pattern.Variable wrongLength], Guard: null, Body: var unexpected }
                            ]
                        }
                    ]
                    }
                }]
                || !ReadListFields(tuple, out var fields) || actual.Name != input.Name || !DistinctBindings([.. fields, input])
                || !HasTupleAliasInputs(function, fields.Length)
                || payload.Name != fields[2].Name || !HasOrdinaryClosedTryTarget(split)
                || ReadSeparatedAccumulator(localFunctions[(split.Function, 2)]) is null || !TryFoldSourceConstant(seed, out var initial)
                || parts.Count < 2 || parts.Count > 64 || parts.Count != items.Count || parts.Any(IsWildcard)
                || !IndependentVariables(parts, [.. fields, input, value]) || IsWildcard(value)
                || !IndependentVariables(parts, [.. fields, input, invalid]) || !IndependentVariables(fields, input, wrongLength)
                || !IsUnaryBif(check, AutoImportNames.IsList, value) || value.Name != returned.Name
                || ReadSplitFailure(malformed, fields[1], fields[2]) is not { } failure
                || ReadSplitFailure(unexpected, fields[1], fields[2]) is not { } other
                || failure.Target.Function != other.Target.Function || !failure.Reason.Equals(other.Reason))
            {
                return false;
            }

            // On every successful path through the producer the first cell
            // exists, every element is a list, and the last tail is nil.
            Erlang.Pattern.Variable[] reserved = [.. fields, input, .. parts.Cast<Erlang.Pattern.Variable>()];
            List<ProtectedListItem> calls = [];
            for (int i = 0; i < parts.Count; i++)
            {
                if (ReadInlineValueChoice(items[i], reserved, false) is not
                    {
                        Input: Expr.Variable selected,
                        Other: { Arguments: [_, var start, var end, var extra] } convert
                    } || selected.Name != ((Erlang.Pattern.Variable)parts[i]).Name
                    || !TryFoldSourceConstant(start, out var low) || !TryFoldSourceConstant(end, out var high)
                    || !TryFoldSourceConstant(extra, out var context))
                {
                    return false;
                }

                calls.Add(new ProtectedListItem(
                    convert,
                    low,
                    high,
                    context
                ));
            }

            int done = Label();
            int bad = Label();
            int count = calls.Count;
            int lineSlot = count + 1;
            int handler = count + 2;
            int frame = handler + 1;
            EmitFrameAllocation(1, frame);
            owner.EmitSlotKills([.. Enumerable.Range(0, count), handler]);
            for (int field = 1; field <= 2; field++)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, handler - field);
            }

            owner.EmitConstant(initial, 1);
            ReloadOutgoingY(count, 0);
            var at = EmitBranchCall(split, location);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            for (int i = 1; i < count; i++)
            {
                owner.EmitNonemptyList(0, bad);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    count - i,
                    XRegisterTag,
                    0
                );
            }

            owner.Op(IsNil, LabelTag, bad);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Op(CatchEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, done);
            for (int i = 0; i < count; i++)
            {
                var item = calls[i];
                int slot = i == 0 ? 0 : count - i;
                owner.EmitConstant(item.End, 2);
                if (i == 0)
                {
                    owner.EmitConstant(item.Extra, 3);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(item.Start, 1);
                }
                else
                {
                    owner.EmitConstant(item.Start, 1);
                    owner.EmitConstant(item.Extra, 3);
                    ReloadOutgoingY(slot, 0);
                    owner.InitStackSlot(slot);
                }

                at = EmitBranchCall(item.Call, at);
                if (i + 1 < count)
                {
                    SaveOutgoingX(0, slot);
                }
            }

            EmitOwnedRecordHeap(count * ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            for (int slot = 2; slot < count; slot++)
            {
                EmitFormatCons(
                    YRegisterTag,
                    slot,
                    XRegisterTag,
                    0,
                    0
                );
            }

            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            Mark(done);
            owner.Op(CatchEnd, YRegisterTag, handler);
            EmitProjectionTest(IsList, 0, bad);
            owner.EmitFrameReturn(frame);
            Mark(bad);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(failure.Reason);
            owner.Operand(YRegisterTag, count);
            ReloadOutgoingY(lineSlot, 0);
            EmitProtectedProjectionTail(failure.Target, frame, location);

            return true;
        }
    }
}
