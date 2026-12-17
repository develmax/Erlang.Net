using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Every normal return is either [] or a suffix of the supplied proper
        // list. Recursive edges must transfer the suffix to the same argument.
        private bool PreservesProperSuffix(Expr.Call selector, Expr.Call producer)
        {
            if (selector.Module is not null || selector.DynamicRemote || selector.Arguments.Count != 2
                || owner.IsDeclaredNative((selector.Function, 2))
                || !localFunctions.TryGetValue((selector.Function, 2), out var local)
                || !(producer is
                {
                    Module: ErlangModuleNames.Module, Function: AutoImportNames.AtomToList
                        or AutoImportNames.IntegerToList or AutoImportNames.BinaryToList or AutoImportNames.TupleToList,
                    Arguments.Count: 1
                }
                    || HasFixedCallResult(producer, expression => expression is Expr.List { Tail: null }
                        || IsProperLiteral(expression))))
            {
                return false;
            }

            foreach (var clause in local.Clauses)
            {
                if (IsNilExpression(clause.Body))
                {
                    continue;
                }
                if (clause.Patterns is not [_, Erlang.Pattern.List { Items.Count: > 0, Tail: Erlang.Pattern.Variable suffix }]
                    || IsWildcard(suffix))
                {
                    return false;
                }

                if (clause.Body is Expr.Variable tail && tail.Name == suffix.Name)
                {
                    continue;
                }
                if (clause.Body is not Expr.Call { DynamicRemote: false, Module: null, Arguments: [_, Expr.Variable rest] } next
                    || next.Function != selector.Function || rest.Name != suffix.Name)
                {
                    return false;
                }
            }

            return true;

            static bool IsProperLiteral(Expr expression)
            {
                if (expression is not Expr.Literal { Value: var value })
                {
                    return false;
                }

                while (value is Cons cell)
                {
                    value = cell.Tail;
                }

                return value is Nil;
            }
        }

        private sealed record DelayedListHead(Action Emit, int? Register = null);

        // As each value stored in X dies, its register can hold the growing
        // suffix. Inputs coming from stack slots or literals need no X temp.
        private void EmitDelayedListHeads(List<DelayedListHead> heads, int live)
        {
            int? tail = null;
            for (int index = heads.Count - 1; index >= 0; index--)
            {
                var head = heads[index];
                int destination = head.Register ?? tail ?? live;
                EmitBranchCons(head.Emit, tail, destination);
                tail = destination;
            }
        }

        private DelayedListHead? ReadStableListHead(Expr item, Dictionary<string, int> saved)
        {
            if (item is Expr.Variable variable && saved.TryGetValue(variable.Name, out int slot))
            {
                return new(() => owner.Operand(YRegisterTag, slot));
            }

            return TryFoldSourceConstant(item, out var value) ? new(() => owner.LiteralOperand(value)) : null;
        }

        private bool TryEmitRetainedListChoice(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity < 2 || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable pivot, .., Erlang.Pattern.Variable last],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: Expr.Call prepare },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable prepared, Value: Expr.Call
                            {
                                Arguments: [Expr.List { Tail: null } elements]
                            } collect
                        },
                            Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var key, Expr.Call { Arguments: [Expr.Call bif] } convert] } select,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable expected],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom direct }, Expr.Variable previous] }
                            },
                            {
                                Guard: null, Patterns: [var otherwise], Body: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [] } fetch, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable field]
                                        }],
                                        Body: Expr.Tuple
                                        {
                                            Items: [Expr.Literal { Value: Atom wrapped }, Expr.Call
                                            {
                                                Arguments: [Expr.List { Items: [Expr.Variable fresh, ..], Tail: null } expanded]
                                            } finish]
                                        }
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable passthrough }]
                                }
                            }]
                        }]
                    }
                } row]
                || !IsEffectWildcard(otherwise) || !IndependentVariables(row.Patterns)
                || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), initial, prepared, field, other])
                || expected.Name != pivot.Name || previous.Name != prepared.Name
                || field.Name != fresh.Name || other.Name != passthrough.Name
                || !MatchesVariables(prepare.Arguments, last) || !TryFoldSourceConstant(key, out var keyValue)
                || !IsImmediateBif(bif) || !BindActionCall(ref prepare) || !BindActionCall(ref collect)
                || !BindActionCall(ref select) || !BindActionCall(ref convert)
                || !BindActionCall(ref fetch) || !BindActionCall(ref finish))
            {
                return false;
            }

            var effects = elements.Items.OfType<Expr.Call>().ToArray();
            int split = Array.FindIndex(effects, effect => !IsImmediateBif(effect));
            if (split < 0 || effects[split] is not { Arguments: [] } produce || !BindActionCall(ref produce)
                || effects.Skip(split + 1).Any(effect => !IsImmediateBif(effect))
                || effects.Length - split >= FirstReservedXRegister || function.Arity + split >= FirstReservedXRegister)
            {
                return false;
            }

            int frameSize = function.Arity + split;
            int pivotSlot = frameSize - 1;
            int resultSlot = pivotSlot - 1;
            var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [initial.Name] = 0 };
            for (int index = 0; index < function.Arity - 1; index++)
            {
                saved.Add(((Erlang.Pattern.Variable)row.Patterns[index]).Name, pivotSlot - index);
            }

            var items = new List<DelayedListHead>();
            int current = 0;
            foreach (var item in elements.Items)
            {
                if (item is Expr.Call)
                {
                    int register = current - split;
                    current++;
                    if (register < 0)
                    {
                        items.Add(new(() => owner.Operand(YRegisterTag, -register)));
                    }
                    else
                    {
                        items.Add(new(() => owner.Operand(XRegisterTag, register), register));
                    }
                }
                else if (ReadStableListHead(item, saved) is { } stable)
                {
                    items.Add(stable);
                }
                else
                {
                    return false;
                }
            }

            var remaining = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [pivot.Name] = pivotSlot,
                [prepared.Name] = resultSlot
            };
            var alternative = new List<DelayedListHead> { new(() => owner.Operand(XRegisterTag, 0), 0) };
            foreach (var item in expanded.Items.Skip(1))
            {
                if (ReadStableListHead(item, remaining) is not { } stable)
                {
                    return false;
                }

                alternative.Add(stable);
            }

            int different = Label();
            int rejected = Label();
            EmitFrameAllocation(function.Arity, frameSize);
            EmitFrameInitialization(0, split + 1);
            for (int index = function.Arity - 2; index >= 0; index--)
            {
                SaveOutgoingX(index, pivotSlot - index);
            }

            owner.MoveToX0(XRegisterTag, function.Arity - 1);
            var at = EmitBranchCall(prepare, location);
            for (int index = 0; index < split; index++)
            {
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, effects[index].Function, 0));
                owner.Operand(YRegisterTag, split - index);
            }
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(produce, at);

            EmitOwnedRecordHeap(items.Count * ConsHeapWords, 1);
            for (int index = split + 1; index < effects.Length; index++)
            {
                EmitNullaryValue(effects[index], index - split);
            }
            EmitDelayedListHeads(items, effects.Length - split);
            EmitFrameInitialization(0, pivotSlot);
            at = EmitBranchCall(collect, at);

            EmitNullaryValue(bif, 1);
            SaveOutgoingX(0, resultSlot);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(convert, at);
            owner.EmitOrderedTailMoves([(1, 0)], [(0, keyValue)]);
            at = EmitBranchCall(select, at);
            owner.Op(ExactEqualTest, LabelTag, different);
            if (PreservesProperSuffix(select, convert))
            {
                owner.EmitTypedRegister(0, ProperListTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.Operand(YRegisterTag, pivotSlot);
            EmitOwnedRecordHeap(3, 0);
            EmitMessagePair(
                direct,
                YRegisterTag,
                resultSlot,
                0
            );
            owner.EmitFrameReturn(frameSize);

            Mark(different);
            at = EmitBranchCall(fetch, at);
            int type = HasFixedCallResult(fetch, expression => expression is Expr.Tuple) ? TupleTypeBits : 0;
            EmitDetailRecordTest(
                0,
                2,
                accepted,
                rejected,
                type
            );
            EmitOwnedRecordHeap(alternative.Count * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitDelayedListHeads(alternative, 1);
            EmitRangeTrim(frameSize, 0);
            EmitBranchCall(finish, at);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(wrapped, 0);
            owner.EmitFrameReturn();
            Mark(rejected);
            owner.EmitFrameReturn(frameSize);

            return true;
        }
    }
}
