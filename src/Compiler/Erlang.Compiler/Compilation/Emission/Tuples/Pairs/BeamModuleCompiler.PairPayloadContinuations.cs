using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairPayloadContinuation(EntryCall? Inner, EntryCall Tail, int Keep);

        // Unlike a single is_tagged_tuple, several disjoint tags of the same
        // width share the arity test and the two fetches. Unknown tags and
        // values of every other shape must return the unmodified scrutinee.
        private bool TryEmitPairPayloadContinuations(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [{ Guard: null, Body: Expr.Case { Value: Expr.Call obtain, Clauses: { Count: >= 3 } rows } } clause]
                || clause.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || rows[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }
                || other.Name != identity.Name || other.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            string[] names = clause.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray();
            if (names.Contains(other.Name) || ReadEntryCall(obtain, names) is not { } initial
                || initial.Moves.Select(m => m.Source).Distinct().Count() != initial.Moves.Count)
            {
                return false;
            }

            var live = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom }, Erlang.Pattern.Variable field] }],
                        Body: Expr.Call consume
                    }
                    || field.Name == VariableScopeNames.Wildcard || names.Contains(field.Name))
                {
                    return false;
                }

                foreach (var argument in consume.Arguments)
                {
                    if (argument is Expr.Call inner)
                    {
                        live.UnionWith(inner.Arguments.OfType<Expr.Variable>().Select(v => v.Name));
                    }
                    else if (argument is Expr.Variable value)
                    {
                        live.Add(value.Name);
                    }
                }
            }

            string[] saved = names.Where(live.Contains).Reverse().ToArray();
            if (saved.Length < 2)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, PairPayloadContinuation>(AtomDispatchOrder);
            foreach (var row in rows.SkipLast(1))
            {
                var pair = (Erlang.Pattern.Tuple)row.Patterns[0];
                var key = (Atom)((Erlang.Pattern.Literal)pair.Items[0]).Value;
                string name = ((Erlang.Pattern.Variable)pair.Items[1]).Name;
                var consumer = (Expr.Call)row.Body;
                string[] sources = [VariableScopeNames.Wildcard, VariableScopeNames.Wildcard, name];
                PairPayloadContinuation plan;
                if (consumer.Arguments is [Expr.Call nested, ..])
                {
                    // A single root across the inner call can be remapped to
                    // the highest slot before trimming. All other slots die.
                    if (ReadEntryCall(nested, sources, saved) is not { } inner
                        || nested.Arguments.OfType<Expr.Variable>().Count(v => v.Name == name) != 1
                        || ReadEntryCall(
                            consumer,
                            [],
                            saved,
                            preparedOperand: 0
                        ) is not { SavedInputs: [{ } survivor] } tail)
                    {
                        return false;
                    }

                    plan = new(inner, tail, survivor.Source);
                }
                else
                {
                    if (ReadEntryCall(consumer, sources, saved) is not { } direct
                        || consumer.Arguments.OfType<Expr.Variable>().Count(v => v.Name == name) != 1)
                    {
                        return false;
                    }

                    plan = new(null, direct, -1);
                }

                if (!arms.TryAdd(key, plan))
                {
                    return false;
                }
            }

            int frame = saved.Length;
            EmitFrameAllocation(names.Length, frame);
            for (int index = 0; index < frame; index++)
            {
                SaveOutgoingX(Array.IndexOf(names, saved[index]), index);
            }
            EmitEntryCall(initial);
            var previous = CallLocation(obtain, location);
            var blocks = arms.Reverse().Select(a => (a.Key, Plan: a.Value, Target: Label())).ToArray();
            int fallback = Label();
            EmitTupleArityGuard(0, 2, fallback);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, fallback, blocks.Reverse().Select(b => (b.Key, b.Target)));
            foreach (var (_, arm, target) in blocks)
            {
                Mark(target);
                var first = arm.Inner ?? arm.Tail;
                owner.EmitOrderedTailMoves(first.Moves, first.Constants, first.SavedInputs);
                if (arm.Inner is null)
                {
                    EmitPreparedFrameTail(arm.Tail, previous, frame);
                    continue;
                }

                if (arm.Keep != frame - 1)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        arm.Keep,
                        YRegisterTag,
                        frame - 1
                    );
                }
                EmitRangeTrim(frame - 1, 1);
                var at = EmitBranchCall(first.Call with { Module = first.Module }, previous);
                owner.EmitOrderedTailMoves([], arm.Tail.Constants, [(arm.Tail.SavedInputs![0].Destination, 0)]);
                EmitPreparedFrameTail(arm.Tail, at, 1);
            }

            Mark(fallback);
            owner.EmitFrameReturn(frame);

            return true;
        }
    }
}
