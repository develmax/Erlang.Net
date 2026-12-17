using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A protected producer and a later gate both pass through their
        // unselected results. Each of the projected values lives across
        // the gate and the operation, but expires at the final effect.
        private bool TryEmitCaughtProjectionGate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call produce },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable root]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [.., Expr.Case
                                {
                                    Value: Expr.Call gate,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [
                                                        Expr.Match
                                            {
                                                Pattern: Erlang.Pattern.Variable result, Value: Expr.Call operation
                                            },
                                                        Expr.Call effect, Expr.Variable returned]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable declined],
                                        Body: Expr.Variable rejected
                                    }]
                                }]
                            } steps
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable unchanged
                        }]
                    }
                }]
                || !DistinctBindings(input, mode, other) || other.Name != unchanged.Name
                || declined.Name != rejected.Name || result.Name != returned.Name
                || !MatchesVariables(produce.Arguments, input) || !BindColumnCall(ref produce)
                || !BindColumnCall(ref gate) || !BindColumnCall(ref operation) || !BindColumnCall(ref effect))
            {
                return false;
            }

            int count = steps.Items.Count - 1;
            if (count < 2 || count + 1 >= FirstReservedXRegister)
            {
                return false;
            }

            var fields = new Erlang.Pattern.Variable[count];
            var readers = new EntryCall[count];
            for (int i = 0; i < count; i++)
            {
                if (steps.Items[i] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable field, Value: Expr.Call project
                    }
                    || ReadEntryCall(project, [], [root.Name]) is not { SavedInputs: [_] } reader)
                {
                    return false;
                }

                fields[i] = field;
                readers[i] = reader;
            }

            if (!DistinctBindings([input, mode, root, .. fields, result])
                || !DistinctBindings([input, mode, root, .. fields, declined])
                || !MatchesVariables(gate.Arguments, [.. fields, mode])
                || !MatchesVariables(operation.Arguments, [root, .. fields])
                || !MatchesVariables(effect.Arguments, fields))
            {
                return false;
            }

            int caught = Label();
            int passthrough = Label();
            int frame = count + 1;
            int modeSlot = count - 1;
            EmitFrameAllocation(2, frame);
            EmitFrameInitialization(0, modeSlot);
            SaveOutgoingX(1, modeSlot);
            owner.Op(CatchEnter, YRegisterTag, count);
            owner.Operand(LabelTag, caught);
            var at = EmitBranchCall(produce, location);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, count);
            owner.EmitRecordTest(
                passthrough,
                XRegisterTag,
                0,
                key,
                2
            );

            // Reuse the dead handler for the payload. Earlier results are
            // saved from high to low. The latest one still occupies X0.
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                count
            );
            for (int i = 0; i < count; i++)
            {
                var reader = readers[i];
                owner.EmitOrderedTailMoves([], reader.Constants, [(reader.SavedInputs![0].Destination, count)]);
                at = EmitBranchCall(reader.Call with
                {
                    Module = reader.Module
                }, at);
                if (i + 1 < count)
                {
                    SaveOutgoingX(0, modeSlot - i - 1);
                }
            }

            LoadPrefix(modeSlot);
            ReloadOutgoingY(modeSlot, count);
            SaveOutgoingX(0, modeSlot);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, modeSlot);
            at = EmitBranchCall(gate, at);
            EmitColumnComparison(0, success, passthrough);

            var inputs = Enumerable.Range(0, count).Select(index => (index + 1, Slot(index))).ToList();
            inputs.Add((0, count));
            owner.EmitOrderedTailMoves(
                [],
                [],
                inputs,
                [count]
            );
            at = EmitBranchCall(operation, at);

            // Preserve the operation's value across the effect and move
            // it down with the trim. Exceptions still bypass the effect.
            LoadPrefix(count);
            SaveOutgoingX(0, count);
            ReloadOutgoingY(modeSlot, modeSlot);
            EmitRangeTrim(count, 1);
            owner.MoveToX0(XRegisterTag, count);
            EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            Mark(passthrough);
            owner.EmitFrameReturn(frame);

            return true;

            int Slot(int index) => index == modeSlot ? modeSlot : modeSlot - index - 1;

            void LoadPrefix(int temporary)
            {
                for (int index = modeSlot - 1; index >= 0; index--)
                {
                    ReloadOutgoingY(Slot(index), index == 0 ? temporary : index);
                }
            }
        }
    }
}
