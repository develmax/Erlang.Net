using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAcquiredAction(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var inputs, Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable source, var options] } acquire, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom ok },
                            Erlang.Pattern.Variable item]
                                }], Body: Expr.Sequence { Items: [Expr.Call act, Expr.Call release, ..] } work
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable unused], Body: var other }]
                        }
                    }]
                || !IndependentVariables(inputs, item) || IsWildcard(item) || inputs.Any(IsWildcard) || !IndependentVariables([unused], inputs.Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryFoldSourceConstant(options, out var flags) || !TryFoldSourceConstant(other, out var failure)
                || !MatchesVariables(release.Arguments, item) || !new[] { acquire, act, release }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int slots = function.Arity;
            var parameters = inputs.Cast<Erlang.Pattern.Variable>().ToArray();
            int replaced = Array.FindIndex(parameters, input => input.Name == source.Name);
            if (replaced < 1)
                return false;

            var saved = parameters.Where((_, i) => i != replaced).Append(item).ToArray();
            var stack = saved.Select((name, i) => (name.Name, Slot: slots - 1 - i)).ToDictionary(entry => entry.Name, entry => entry.Slot);
            if (work.Items.Count == 2 && MatchesVariables(act.Arguments, parameters.Select((input, i) => i == replaced ? item : input).ToArray()))
            {
                int reject = Label();
                var at = Acquire(reject);
                SaveRequestField(0, 1, 0);
                for (int i = 0; i < saved.Length; i++)
                {
                    var value = saved[slots - 1 - i];
                    ReloadOutgoingY(i, value.Name == item.Name ? replaced : Array.FindIndex(parameters, input => input.Name == value.Name));
                }

                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    slots - 1
                );
                EmitRangeTrim(slots - 1, 1);
                at = EmitBranchCall(act, at);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(release, 1, at);
                Reject(reject);

                return true;
            }

            if (work.Items is not [_, _, Expr.Call
                {
                    Arguments: [Expr.RecordAccess { Value: Expr.Variable root } first,
                    Expr.RecordAccess second, var literal]
                } finish, var returnValue]
                || !SameRecord(first, second) || !stack.TryGetValue(root.Name, out int recordSlot) || recordSlot == 0
                || !TryResolveOrdinaryCallTarget(finish, out _) || !TryFoldSourceConstant(literal, out var extra)
                || !TryFoldSourceConstant(returnValue, out var answer) || act.Arguments is not [Expr.Fun { SelfName: null } callback, Expr.Variable data]
                || !stack.TryGetValue(data.Name, out int dataSlot))
                return false;

            var available = parameters.Append(item).ToDictionary(name => name.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(callback, available);
            if (captures.Keys.Any(name => !stack.ContainsKey(name)))
                return false;

            int rejected = Label();
            int badRecord = Label();
            var previous = Acquire(rejected);
            owner.EmitClosureAllocation(captures.Count, 1, 1);
            SaveRequestField(0, 1, 0);
            variables = stack;
            entryCaptureOrder = parameters.Select((name, i) => (name.Name, i)).ToDictionary(entry => entry.Name, entry => entry.i);
            EmitGeneralClosure(callback, heapChecked: true);
            ReloadOutgoingY(dataSlot, 1);
            int[] expired = Enumerable.Range(1, slots - 1).Where(i => i != recordSlot).ToArray();
            if (expired.Length != 0)
                ClearDetailSlots(expired);

            previous = EmitBranchCall(act, previous);
            ReloadOutgoingY(0, 0);
            ClearDetailSlots(0);
            previous = EmitBranchCall(release, previous);
            owner.EmitRecordTest(
                badRecord,
                YRegisterTag,
                recordSlot,
                Term.A(first.Name),
                first.Arity
            );
            owner.EmitTuplePart(
                recordSlot,
                first.Index,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                recordSlot,
                second.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(extra, 2);
            EmitRangeTrim(slots, 0);
            EmitBranchCall(finish, previous);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(0);
            Reject(rejected);
            Mark(badRecord);
            if (first.SourceLine > 0)
                owner.EmitLine(new BeamSourceLocation(first.PreprocessorFile ?? location.File, first.SourceLine));

            owner.Op(BadRecord, YRegisterTag, recordSlot);

            return true;

            BeamSourceLocation Acquire(int miss)
            {
                EmitFrameAllocation(slots, slots);
                EmitFrameInitialization(0, 1);
                for (int i = slots - 1; i >= 0; i--)
                    if (i != replaced)
                        SaveOutgoingX(i, stack[parameters[i].Name]);

                owner.EmitOrderedTailMoves([(0, replaced)], [(1, flags)]);
                var at = EmitBranchCall(acquire, location);
                EmitDetailRecordTest(
                    0,
                    2,
                    ok,
                    miss
                );

                return at;
            }

            void Reject(int miss)
            {
                Mark(miss);
                owner.EmitConstant(failure, 0);
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
