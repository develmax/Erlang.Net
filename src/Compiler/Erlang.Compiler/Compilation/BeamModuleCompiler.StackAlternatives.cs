using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitStackAlternatives(
            FunctionDefinition function,
            StackReduction fallback,
            bool states,
            bool values
        )
        {
            if (function.Clauses.Count < 3 || fallback.Pop is not null || fallback.Values.Length != 1)
            {
                return false;
            }

            if (states && values && TryEmitGuardedStackAlternatives(function, fallback))
            {
                return true;
            }

            var alternatives = new SortedDictionary<Atom, (StackReduction? Plan, Action<int> Emit)>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is { Guard: null, Body: Expr.Call tail }
                    && row.Patterns[1] is Erlang.Pattern.Literal { Value: Atom token }
                    && ForwardsOtherColumns(row, 1, tail) && HasOrdinaryClosedTryTarget(tail)
                    && tail.Arguments[1] is Expr.Literal { Value: Integer state })
                {
                    if (!alternatives.TryAdd(token, (null, _ =>
                    {
                        owner.EmitConstant(state, 1);
                        EmitPreparedTail(tail, location);
                    }
                    )))
                    {
                        return false;
                    }

                    continue;
                }

                if (ReadStackReduction(row) is not { Key: { } key, Pop: null, Values.Length: 1 } reduction
                    || PlanStackAction(reduction, states, values) is not { } emit
                    || !alternatives.TryAdd(key, (reduction, emit)))
                {
                    return false;
                }
            }

            if (PlanStackAction(fallback, states, values) is not { } finish)
            {
                return false;
            }

            var labels = alternatives.Keys.Reverse().ToDictionary(key => key, _ => Label());
            int other = Label();
            EmitAtomMatrixSelection(1, other, alternatives.Keys.Select(key => (key, labels[key])));

            // On an input proven proper, failure of a single head match always
            // reports nil. Share that exit only for an identical source location.
            var exits = new Dictionary<BeamSourceLocation, (int Label, Expr.Match Match)>();
            foreach (var (key, action) in alternatives.Reverse())
            {
                Mark(labels[key]);
                action.Emit(action.Plan is null ? 0 : Failure(action.Plan.Read));
            }

            Mark(other);
            finish(Failure(fallback.Read));
            foreach (var (target, match) in exits.Values)
            {
                EmitColumnMatchFailure(
                    target,
                    match,
                    AtomTag,
                    NilAtomIndex
                );
            }

            return true;

            int Failure(Expr.Match read)
            {
                if (values)
                {
                    return 0;
                }

                var site = new BeamSourceLocation(read.PreprocessorFile ?? location.File, read.SourceLine);
                if (!exits.TryGetValue(site, out var exit))
                {
                    exit = (Label(), read);
                    exits.Add(site, exit);
                }

                return exit.Label;
            }
        }
    }
}
