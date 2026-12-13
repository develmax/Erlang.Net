using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIncreasingConsLoop(FunctionDefinition function)
        {
            int arity = function.Arity;
            int counter = arity - 1;
            int accumulator = counter - 1;
            var signature = (function.Name, arity);
            if (arity < 3 || recursiveClosure is not null || !CanUseEntryTypeFacts()
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative(signature)
                || function.IsInlineFailure || !entries.TryGetValue(signature, out int entry)
                || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable fresh,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus,
                                Left: Expr.Variable old,
                                Right: Expr.Literal { Value: Integer step }
                            } advance
                        },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Patterns: [],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Greater,
                                    Left: Expr.Variable test,
                                    Right: Expr.Variable bound
                                },
                                Body: Expr.Variable result
                            },
                            {
                                Patterns: [],
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: Expr.Call { Module: null, DynamicRemote: false } recur
                            }]
                        }]
                    }
                } clause]
                || !HasUnconditionalParameters(clause)
                || step.Value.Sign <= 0 || step.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || test.Name != fresh.Name || (recur.Function, recur.Arguments.Count) != signature
                || recur.Arguments[counter] is not Expr.Variable next || next.Name != fresh.Name
                || recur.Arguments[accumulator] is not Expr.List { Items: [var head], Tail: Expr.Variable tail }
                || result.Name != tail.Name)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            int limit = Array.FindIndex(parameters, variable => variable.Name == bound.Name);
            if (!DistinctBindings([.. parameters, fresh]) || parameters[counter].Name != old.Name
                || parameters[accumulator].Name != result.Name || limit < 0 || limit >= accumulator)
            {
                return false;
            }

            for (int i = 0; i < accumulator; i++)
            {
                if (recur.Arguments[i] is not Expr.Variable pass || pass.Name != parameters[i].Name)
                {
                    return false;
                }
            }

            var calls = new List<Expr.Call>();
            while (head is Expr.Call { Arguments: [var argument] } call && TryResolveOrdinaryCallTarget(call, out _))
            {
                calls.Add(call);
                head = argument;
            }

            if (calls.Count == 0 || head is not Expr.List { Tail: null, Items: [Expr.Variable prefix, Expr.Variable item] }
                || item.Name != fresh.Name)
            {
                return false;
            }

            int source = Array.FindIndex(parameters, parameter => parameter.Name == prefix.Name);
            if (source < 0 || source >= accumulator)
            {
                return false;
            }

            // Only the verified back edge can forward the increment. The limit
            // is unchanged there. A captured fun or an unknown seed defeats both facts.
            long minimum = long.MaxValue;
            if (!HasOnlyLocalCalls(
                function,
                arity,
                (caller, site) =>
            {
                if (ReferenceEquals(site, recur))
                {
                    return true;
                }

                if ((caller.Name, caller.Arity) == signature
                    || site.Arguments[counter] is not Expr.Literal { Value: Integer seed }
                    || seed.Value.Sign < 0 || seed.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger - step.Value
                    || !HasUnboundedIntegerSuccess(site.Arguments[limit], []))
                {
                    return false;
                }

                minimum = Math.Min(minimum, (long)seed.Value);

                return true;
            }
            ) || minimum == long.MaxValue)
            {
                return false;
            }

            // The old counter dies at the add. Its successor uses the same X
            // register, so the GC prefix does not grow for the recursive arm.
            int more = Label();
            var at = location;
            owner.EmitArithmeticLine(advance.SourceLine, ref at);
            EmitCheckedArithmetic(advance.Operator, arity);
            owner.EmitTypedRegister(counter, IntegerTypeBits, lower: minimum);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, counter);
            owner.Op(IsLess, LabelTag, more);
            owner.EmitTypedRegister(limit, IntegerTypeBits);
            owner.EmitTypedRegister(counter, IntegerTypeBits, lower: minimum + (long)step.Value);
            owner.MoveRegister(
                XRegisterTag,
                accumulator,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);

            // Only this arm calls out. All carried values cross those calls,
            // including the new counter and the old list, before the final cons.
            Mark(more);
            EmitFrameAllocation(arity, arity, 2 * ConsHeapWords);
            for (int register = counter; register >= 0; register--)
            {
                SaveOutgoingX(register, counter - register);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, counter), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, counter - source), 0, 0);
            for (int i = calls.Count - 1; i >= 0; i--)
            {
                at = EmitBranchCall(calls[i], at);
            }

            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, counter - accumulator);
            owner.Operand(XRegisterTag, accumulator);
            for (int register = counter; register >= 0; register--)
            {
                if (register != accumulator)
                {
                    ReloadOutgoingY(counter - register, register);
                }
            }

            EmitTailLocal(owner.LocalCallTarget(function.Name, arity, entry), arity, arity);

            return true;
        }

        private bool HasUnboundedIntegerSuccess(Expr value, HashSet<(string Name, int Arity)> active)
        {
            switch (value)
            {
                case Expr.Sequence { Items.Count: > 0 } sequence:
                    return HasUnboundedIntegerSuccess(sequence.Items[^1], active);
                case Expr.Block block:
                    return HasUnboundedIntegerSuccess(block.Body, active);
                case Expr.If { Clauses.Count: > 0 } branches:
                    return branches.Clauses.All(branch => HasUnboundedIntegerSuccess(branch.Body, active));
                case Expr.Case { Clauses.Count: > 0 } decision:
                    return decision.Clauses.All(branch => HasUnboundedIntegerSuccess(branch.Body, active));
                case Expr.Call { Module: null, DynamicRemote: false } call
                    when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var definition):
                    var target = (call.Function, call.Arguments.Count);
                    if (definition.IsInlineFailure || definition.Clauses.Count == 0
                        || owner.IsDeclaredNative(target) || !active.Add(target))
                    {
                        return false;
                    }

                    bool known = definition.Clauses.All(branch => HasUnboundedIntegerSuccess(branch.Body, active));
                    active.Remove(target);

                    return known;
                default:
                    return ReadArithmeticCallRange(value) is (null, null);
            }
        }

        private bool TryEmitPairedListAccumulator(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || function.Clauses is not [var first, var second])
            {
                return false;
            }

            bool startsWithList = first.Patterns is [Pattern.List { Items.Count: 2 }, _, _];
            Clause empty = startsWithList ? second : first;
            Clause loop = startsWithList ? first : second;
            if (empty is not
                {
                    Guard: null,
                    Patterns:
                    [
                        Pattern.Literal { Value: Nil } or Pattern.List { Items.Count: 0, Tail: null },
                        Pattern.Variable emptyLeft,
                        Pattern.Variable emptyRight
                    ],
                    Body: Expr.Tuple { Items: [Expr.Call reverseLeft, Expr.Call reverseRight] }
                }
                || !DistinctBindings(emptyLeft, emptyRight)
                || !IsReversal(reverseLeft, emptyLeft) || !IsReversal(reverseRight, emptyRight)
                || loop is not
                {
                    Guard: null,
                    Patterns:
                    [
                        Pattern.List { Items: [Pattern.Variable leftHead, Pattern.Variable rightHead], Tail: Pattern.Variable rest },
                        Pattern.Variable leftValues,
                        Pattern.Variable rightValues
                    ],
                    Body: Expr.Call
                    {
                        Module: null,
                        DynamicRemote: false,
                        Arguments: [Expr.Variable tail, Expr.List left, Expr.List right]
                    } recur
                }
                || !DistinctBindings(
                    leftHead,
                    rightHead,
                    rest,
                    leftValues,
                    rightValues
                )
                || recur.Function != function.Name || tail.Name != rest.Name
                || !Prepends(left, leftHead, leftValues) || !Prepends(right, rightHead, rightValues)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int fail = owner.nextLabel - 2;
            int finish = Label();
            const int pairArity = 2;
            const int inputCount = 3;
            const int frameSlots = 1;

            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.EmitNonemptyList(4, fail);
            owner.Op(TestHeap, BeamWire.UnsignedTag, pairArity * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, inputCount + pairArity);
            owner.EmitListParts(
                4,
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            Accumulate(3, 1);
            Accumulate(0, 2);
            owner.MoveToX0(XRegisterTag, 4);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, inputCount);
            owner.Operand(LabelTag, entry);

            Mark(finish);
            owner.EmitNilTest(XRegisterTag, 0, fail);
            EmitFrameAllocation(inputCount, frameSlots);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitCallLine(reverseLeft, location);
            Call(ListModuleNames.Module, ListModuleNames.Reverse, 1);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitCallLine(reverseRight, CallLocation(reverseLeft, location));
            Call(ListModuleNames.Module, ListModuleNames.Reverse, 1);
            owner.Op(TestHeap, BeamWire.UnsignedTag, pairArity + 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(frameSlots);

            return true;

            bool IsReversal(Expr.Call call, Pattern.Variable argument) =>
                call.Function == ListModuleNames.Reverse
                && call.Arguments is [Expr.Variable input] && input.Name == argument.Name
                && TryResolveOrdinaryCallTarget(call, out string? module) && module == ListModuleNames.Module;

            static bool Prepends(Expr.List candidate, Pattern.Variable element, Pattern.Variable accumulator) =>
                candidate is { Items: [Expr.Variable head], Tail: Expr.Variable tail }
                && head.Name == element.Name && tail.Name == accumulator.Name;

            void Accumulate(int head, int accumulator)
            {
                owner.Op(PutList, XRegisterTag, head);
                owner.Operand(XRegisterTag, accumulator);
                owner.Operand(XRegisterTag, accumulator);
            }
        }
    }
}
