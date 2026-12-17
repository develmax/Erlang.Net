using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetainedTailStep(EntryCall Plan, int Payload, Term? Marker)
        {
            internal IEnumerable<int> Sources()
            {
                foreach (var move in Plan.SavedInputs ?? [])
                {
                    yield return move.Source;
                }

                if (Payload >= 0)
                {
                    yield return Payload;
                }
            }
        }

        private List<RetainedTailStep>? ReadRetainedTailSteps(Expr body, string[] slots)
        {
            IReadOnlyList<Expr> steps = body is Expr.Sequence sequence ? sequence.Items : [body];
            var result = new List<RetainedTailStep>();
            foreach (var step in steps)
            {
                if (step is not Expr.Call call)
                {
                    return null;
                }

                if (ReadEntryCall(call, [], slots) is { } direct)
                {
                    result.Add(new(direct, -1, null));
                }
                else if (call.Arguments is [_, Expr.List { Items: [Expr.Literal tag, Expr.Variable input], Tail: null }]
                    && Array.IndexOf(slots, input.Name) >= 0
                    && ReadEntryCall(
                        call,
                        [],
                        slots,
                        preparedOperand: 1
                    ) is { } wrapped)
                {
                    result.Add(new(wrapped, Array.IndexOf(slots, input.Name), tag.Value));
                }
                else
                {
                    return null;
                }
            }

            return result.Count == 0 ? null : result;
        }

        // Project the live variables into the high end of the current frame. Read arguments
        // from dead slots first, then move retained values and load a surviving X0 last.
        private void EmitRetainedTailSteps(List<RetainedTailStep> steps, int frame, BeamSourceLocation at)
        {
            var slots = Enumerable.Range(0, frame).ToArray();
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                var plan = step.Plan;
                if (step.Marker is not null)
                {
                    EmitOwnedRecordHeap(4, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, slots[step.Payload]), null, 0);
                    EmitBranchCons(() => owner.LiteralOperand(step.Marker), 0, 1);
                }

                var loads = plan.SavedInputs?.Select(p => (p.Destination, Source: slots[p.Source])).ToList();
                if (i == steps.Count - 1)
                {
                    owner.EmitOrderedTailMoves(plan.Moves, plan.Constants, loads);
                    EmitPreparedFrameTail(plan, at, frame);

                    return;
                }

                int[] retained = steps.Skip(i + 1).SelectMany(s => s.Sources()).Distinct().OrderBy(s => slots[s]).ToArray();
                int removed = frame - retained.Length;
                int deferred = (plan.SavedInputs ?? []).Where(p => p.Destination == 0 && retained.Contains(p.Source))
                    .Select(p => p.Source).DefaultIfEmpty(-1).Single();
                owner.EmitOrderedTailMoves(
                    plan.Moves,
                    plan.Constants,
                    loads,
                    deferX0StackLoad: deferred >= 0
                );
                if (removed > 0)
                {
                    var occupied = retained.Select(s => slots[s]).ToHashSet();
                    var free = new Queue<int>(Enumerable.Range(removed, retained.Length).Where(s => !occupied.Contains(s)));
                    foreach (int id in retained)
                    {
                        if (slots[id] < removed)
                        {
                            int destination = free.Dequeue();
                            owner.MoveRegister(
                                YRegisterTag,
                                slots[id],
                                YRegisterTag,
                                destination
                            );
                            slots[id] = destination;
                        }
                        slots[id] -= removed;
                    }
                    frame = retained.Length;
                    EmitRangeTrim(removed, frame);
                }

                if (deferred >= 0)
                {
                    ReloadOutgoingY(slots[deferred], 0);
                }
                at = EmitBranchCall(plan.Call with { Module = plan.Module }, at);
            }
        }

        private bool TryEmitMeasuredTailMatrix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable measured, Value: Expr.Call { Arguments: [Expr.Variable input] } read },
                            Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [
                                        Expr.Variable data,
                                        Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Variable limit, Right: Expr.Variable count
                                } difference
                                    ]
                            } decide, Clauses: [var a, var b, var c, var d]
                        }
                        ]
                    }
                } row
            ]
                || function.Arity < 2 || !HasUnconditionalParameters(row) || measured.Name != count.Name
                || !TryResolveOrdinaryCallTarget(read, out var target) || !HasOrdinaryClosedTryTarget(decide)
                || b is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom first }] }
                || d is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom second }] } || first.Equals(second)
                || !HasExhaustiveLiteralResults(decide, [first, second]))
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            string[] names = args.Reverse().Select(value => value.Name).ToArray();
            int initial = Array.FindIndex(args, arg => arg.Name == input.Name);
            int oldLimit = Array.IndexOf(names, limit.Name);
            int payload = Array.IndexOf(names, data.Name);
            if (!DistinctBindings([.. args, measured]) || initial < 0 || oldLimit < 0 || payload < 0 || payload == oldLimit)
            {
                return false;
            }

            names[oldLimit] = measured.Name;
            var regions = new List<(Term Bound, List<RetainedTailStep> High, List<RetainedTailStep> Low)>();
            foreach (var (guarded, fallback, key) in new[] { (a, b, first), (c, d, second) })
            {
                if (guarded is not
                    {
                        Patterns: [Erlang.Pattern.Literal same],
                        Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable test, Right: Expr.Literal bound }
                    }
                    || !same.Value.Equals(key) || test.Name != measured.Name
                    || ReadRetainedTailSteps(guarded.Body, names) is not { } high
                    || ReadRetainedTailSteps(fallback.Body, names) is not { } low)
                {
                    return false;
                }
                regions.Add((bound.Value, high, low));
            }

            int other = Label();
            EmitBranchFrame(args.Length, 0);
            if (initial != 0)
            {
                owner.MoveToX0(XRegisterTag, initial);
            }

            var at = EmitBranchCall(read with { Module = target }, location);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Minus, 2));
            owner.Operand(YRegisterTag, oldLimit);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, oldLimit);
            ReloadOutgoingY(payload, 0);
            at = EmitBranchCall(decide, at);
            owner.EmitAtomTest(0, first.Name, other);
            for (int index = 0; index < regions.Count; index++)
            {
                if (index > 0)
                {
                    Mark(other);
                }

                int low = Label();
                owner.Op(IsLess, LabelTag, low);
                owner.LiteralOperand(regions[index].Bound);
                owner.EmitTypedRegister(oldLimit, NumberTypeBits, registerTag: YRegisterTag);
                EmitRetainedTailSteps(regions[index].High, args.Length, at);
                Mark(low);
                EmitRetainedTailSteps(regions[index].Low, args.Length, at);
            }

            return true;
        }
    }
}
