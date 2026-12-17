using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoundReceiverStep(Expr.Call Call, List<FixedValueStep> Steps);

        // For disjoint arms with no join, all dead slots are available to
        // beam_trim. Relocate each live prefix slot to the highest unused
        // position in the surviving suffix. Return the new physical mapping.
        private Dictionary<int, int> TrimDisjointReceiverArm(int frame, params int[] live)
        {
            var slots = Enumerable.Range(0, frame).ToList();
            TrimRemainderFrame(slots, live.ToHashSet(), highestFirst: true);

            return slots.Select((source, index) => (source, index)).ToDictionary(pair => pair.source, pair => pair.index);
        }

        private bool TryEmitRemainderReceiverArms(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, GuardFailure: not null } closure
                || closure.CaptureCount + 1 != function.Arity || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern pattern,
                    Erlang.Pattern.Variable receiver, ..], Body: Expr.Sequence
                    {
                        Items: [_, ..,
                    Expr.Case
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Remainder, Left: Expr.Variable value,
                                Right: Expr.Literal { Value: Integer divisor }
                            } rem,
                            Clauses: [_, _, .., { Guard: null, Patterns: [var wildcard] } fallback]
                        } choice]
                    } body
                } row]
                || !TryReadPatternAlias(pattern, out var alias, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }
                || !IsWildcard(wildcard) || divisor.Value <= 1 || divisor.Value > int.MaxValue || value.Name != first.Name
                || !DistinctBindings(
                    alias,
                    first,
                    second,
                    receiver
                )
                || !IndependentVariables(
                    row.Patterns.Skip(2),
                    alias,
                    first,
                    second,
                    receiver
                )
                || row.Patterns.Skip(2).Any(IsWildcard))
            {
                return false;
            }

            int frame = function.Arity + 2;
            int pair = frame - 1;
            int ownerSlot = pair - 1;
            var slots = row.Patterns.Skip(2).Cast<Erlang.Pattern.Variable>()
                .Select((parameter, i) => (parameter.Name, Slot: ownerSlot - 1 - i))
                .ToDictionary(entry => entry.Name, entry => entry.Slot, StringComparer.Ordinal);
            var prefix = new List<BoundReceiverStep>();
            foreach (var expression in body.Items.SkipLast(1))
            {
                if (ReadEffect(expression) is not { } effect)
                {
                    return false;
                }

                prefix.Add(effect);
            }

            long limit = (long)divisor.Value - 1;
            var arms = new SortedDictionary<long, Action<BeamSourceLocation>>();
            foreach (var arm in choice.Clauses.SkipLast(1))
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer key }] }
                    || key.Value < -limit || key.Value > limit || ReadBranch(arm.Body) is not { } emit
                    || !arms.TryAdd((long)key.Value, emit))
                {
                    return false;
                }
            }

            if (ReadBranch(fallback.Body) is not { } otherwise)
            {
                return false;
            }

            // Fail the aliased pattern before any allocation. The generated
            // function_clause helper takes only the declared parameters.
            int failure = Label();
            EmitTupleArityGuard(0, 2, failure);
            EmitFrameAllocation(function.Arity, frame);
            EmitFrameInitialization(0, 2);
            for (int i = function.Arity - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, pair - i);
            }

            var at = location;
            foreach (var effect in prefix)
            {
                at = EmitFixedValueSteps(effect.Steps, at);
                at = Apply(effect, ownerSlot, at);
            }

            SaveField(0, 1);
            owner.EmitArithmeticLine(rem.SourceLine, ref at);
            EmitChainArithmetic(rem.Operator, 0);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(divisor);
            owner.Operand(XRegisterTag, 0);
            SaveField(1, 0);
            int other = Label();
            var targets = arms.Select(entry => (entry.Key, entry.Value, Label: Label())).ToArray();
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                -limit,
                limit
            );
            owner.EmitMembershipSelectTable(other, targets.Select(entry => ((Term)Term.I(entry.Key), entry.Label)).ToArray());
            foreach (var target in targets.Reverse())
            {
                Mark(target.Label);
                target.Value(at);
            }

            Mark(other);
            otherwise(at);
            Mark(failure);
            EmitClosureFailureCall(1);

            return true;

            void SaveField(int index, int destination)
            {
                owner.Op(GetTupleElement, YRegisterTag, pair);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, destination);
            }

            BoundReceiverStep? ReadEffect(Expr expression) =>
                expression is Expr.Call { Arguments: [Expr.Variable target, var supplied] } call && target.Name == receiver.Name
                && TryResolveOrdinaryCallTarget(call, out _) && ReadFixedValueSteps(supplied) is { } steps
                    ? new(call, steps) : null;

            BeamSourceLocation Apply(BoundReceiverStep effect, int slot, BeamSourceLocation previous)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(slot, 0);

                return EmitBranchCall(effect.Call, previous);
            }

            Action<BeamSourceLocation>? ReadBranch(Expr expression)
            {
                if (expression is Expr.Call
                    {
                        Arguments: [Expr.Variable target, Expr.Variable saved,
                        Expr.Variable item]
                    } direct && target.Name == receiver.Name && item.Name == alias.Name
                    && slots.TryGetValue(saved.Name, out int slot) && TryResolveOrdinaryCallTarget(direct, out _))
                {
                    return previous =>
                    {
                        ReloadOutgoingY(slot, 1);
                        ReloadOutgoingY(pair, 2);
                        ReloadOutgoingY(ownerSlot, 0);
                        EmitProtectedProjectionTail(direct, frame, previous);
                    };
                }

                if (expression is not Expr.Sequence { Items: [var before, Expr.Call operation] }
                    || !TryResolveOrdinaryCallTarget(operation, out _))
                {
                    return null;
                }

                if (ReadEffect(before) is not { Steps: [var preparation] } effect
                    || operation.Arguments is not [Expr.Variable source, var position, var option]
                    || source.Name != receiver.Name)
                {
                    return ReadTwoTupleEffects(before, operation);
                }

                // Move the final X0 constant after the trim. No argument
                // in this producer reads an old stack value.
                if (preparation.Constants.Count == 0 || preparation.Constants[0].Item1 != 0)
                {
                    return null;
                }

                if (position is Expr.Variable whole && whole.Name == alias.Name)
                {
                    if (TryFoldSourceConstant(option, out var constant))
                    {
                        return previous =>
                        {
                            var (mapping, current) = Prepare(previous, ownerSlot, pair);
                            ReloadOutgoingY(mapping[pair], 1);
                            owner.EmitConstant(constant, 2);
                            ReloadOutgoingY(mapping[ownerSlot], 0);
                            EmitProtectedProjectionTail(operation, mapping.Count, current);
                        };
                    }

                    if (option is Expr.Call { Arguments: [Expr.Variable left, Expr.Variable right] } nested
                        && slots.TryGetValue(left.Name, out int a) && slots.TryGetValue(right.Name, out int b)
                        && a != b && TryResolveOrdinaryCallTarget(nested, out _))
                    {
                        return previous =>
                        {
                            var (mapping, current) = Prepare(
                                previous,
                                ownerSlot,
                                pair,
                                a,
                                b
                            );
                            ReloadOutgoingY(mapping[b], 1);
                            ReloadOutgoingY(mapping[a], 0);
                            var kept = TrimDisjointReceiverArm(mapping.Count, mapping[ownerSlot], mapping[pair]);
                            current = EmitBranchCall(nested, current);
                            ReloadOutgoingY(kept[mapping[pair]], 1);
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                XRegisterTag,
                                2
                            );
                            ReloadOutgoingY(kept[mapping[ownerSlot]], 0);
                            EmitProtectedProjectionTail(operation, kept.Count, current);
                        };
                    }
                }

                if (position is Expr.Tuple { Items: [var x, var y] } && Offset(x, first) is { } dx
                    && Offset(y, second) is { } dy && TryFoldSourceConstant(option, out var literal))
                {
                    return previous =>
                    {
                        var (mapping, current) = Prepare(
                            previous,
                            ownerSlot,
                            0,
                            1
                        );
                        Arithmetic(
                            dx,
                            mapping[1],
                            0,
                            ref current
                        );
                        Arithmetic(
                            dy,
                            mapping[0],
                            1,
                            ref current
                        );
                        EmitOwnedRecordHeap(3, 2);
                        owner.EmitTupleHeader(XRegisterTag, 2, 1);
                        owner.Operand(XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                        owner.EmitConstant(literal, 2);
                        ReloadOutgoingY(mapping[ownerSlot], 0);
                        EmitProtectedProjectionTail(operation, mapping.Count, current);
                    };
                }

                return null;

                (Dictionary<int, int>, BeamSourceLocation) Prepare(BeamSourceLocation previous, params int[] live)
                {
                    owner.EmitOrderedTailMoves([], preparation.Constants, deferX0Constant: true);
                    var mapping = TrimDisjointReceiverArm(frame, live);
                    owner.EmitConstant(preparation.Constants[0].Item2, 0);
                    var current = EmitBranchCall(preparation.Call, previous);

                    return (mapping, Apply(effect, mapping[ownerSlot], current));
                }
            }

            Action<BeamSourceLocation>? ReadTwoTupleEffects(Expr before, Expr.Call operation)
            {
                if (before is not Expr.Call
                    {
                        Arguments: [Expr.Variable source, var caption, Expr.Tuple
                        {
                            Items: [Expr.Variable left, Expr.Variable right, ..]
                        } bounds]
                    } report
                    || source.Name != receiver.Name || left.Name != first.Name || right.Name != second.Name
                    || !TryResolveOrdinaryCallTarget(report, out _) || !TryFoldSourceConstant(caption, out var title)
                    || operation.Arguments is not [Expr.Variable target, var text,
                        Expr.Tuple { Items: [var displaced, Expr.Variable y] }, var suffix]
                    || target.Name != receiver.Name || y.Name != second.Name || Offset(displaced, first) is not { } dx
                    || !TryFoldSourceConstant(text, out var message) || !TryFoldSourceConstant(suffix, out var last))
                {
                    return null;
                }

                var constants = new List<Term>();
                foreach (var field in bounds.Items.Skip(2))
                {
                    if (!TryFoldSourceConstant(field, out var value))
                    {
                        return null;
                    }

                    constants.Add(value);
                }

                return previous =>
                {
                    EmitOwnedRecordHeap(bounds.Items.Count + 1, 0);
                    owner.EmitTupleHeader(XRegisterTag, bounds.Items.Count, 2);
                    owner.Operand(YRegisterTag, 1);
                    owner.Operand(YRegisterTag, 0);
                    foreach (var constant in constants)
                    {
                        owner.LiteralOperand(constant);
                    }

                    owner.EmitConstant(title, 1);
                    var mapping = TrimDisjointReceiverArm(
                        frame,
                        ownerSlot,
                        0,
                        1
                    );
                    ReloadOutgoingY(mapping[ownerSlot], 0);
                    var current = EmitBranchCall(report, previous);
                    Arithmetic(
                        dx,
                        mapping[1],
                        0,
                        ref current
                    );
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, mapping[0]);
                    owner.EmitConstant(message, 1);
                    owner.EmitConstant(last, 3);
                    ReloadOutgoingY(mapping[ownerSlot], 0);
                    EmitProtectedProjectionTail(operation, mapping.Count, current);
                };
            }

            static Expr.Binary? Offset(Expr expression, Erlang.Pattern.Variable field) =>
                expression is Expr.Binary
                {
                    Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                    Left: Expr.Variable read, Right: Expr.Literal { Value: Integer }
                } change && read.Name == field.Name
                    ? change : null;

            void Arithmetic(
                Expr.Binary change,
                int slot,
                int destination,
                ref BeamSourceLocation current
            )
            {
                owner.EmitArithmeticLine(change.SourceLine, ref current);
                EmitChainArithmetic(change.Operator, destination);
                if (destination == 0)
                {
                    // Only the operand of the successful rem is integral.
                    owner.EmitTypedRegister(slot, IntegerTypeBits, registerTag: YRegisterTag);
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }

                owner.LiteralOperand(((Expr.Literal)change.Right).Value);
                owner.Operand(XRegisterTag, destination);
            }
        }
    }
}
