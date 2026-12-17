using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Resolve the register schedule before comparing exits. Once an atom
        // was selected, writing it back to its own X slot is redundant.
        private bool TryEmitSharedAtomTails(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 1
                || function.Clauses is not [var first, _, _, .., var final]
                || final.Guard is not null || !HasUnconditionalParameters(final)
                || Read(final) is not { } fallback)
            {
                return false;
            }

            int column = Array.FindIndex(first.Patterns.ToArray(), p => p is Erlang.Pattern.Literal { Value: Atom });
            if (column < 0)
            {
                return false;
            }

            // An unchanged selector in a remote call is still live in X0.
            // Separate remote calls retain their distinct source locations.
            bool forward = function.Arity == 1;
            var groups = new List<(EntryCall? Call, Term? Value)>();
            var keys = new SortedDictionary<Atom, int>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Guard is not null || row.Patterns[column] is not Erlang.Pattern.Literal { Value: Atom key })
                {
                    return false;
                }

                var parameters = row.Patterns.ToArray();
                parameters[column] = new Erlang.Pattern.Variable(VariableScopeNames.Wildcard);
                var ordinary = row with { Patterns = parameters };
                if (!HasUnconditionalParameters(ordinary))
                {
                    return false;
                }

                int index;
                if (Read(ordinary) is { } plan)
                {
                    plan.Constants.RemoveAll(pair => pair.Destination == column && pair.Value is Atom value && value.Name == key.Name);
                    if (forward && (plan.Module is null || plan.Call.Arguments is not [Expr.Literal { Value: Atom passed }]
                        || !passed.Equals(key)))
                    {
                        return false;
                    }

                    index = forward ? -1 : groups.FindIndex(group => group.Call is { } call && call.Module == plan.Module
                        && call.Call.Function == plan.Call.Function && call.Call.Arguments.Count == plan.Call.Arguments.Count
                        && call.Moves.SequenceEqual(plan.Moves) && call.Constants.SequenceEqual(plan.Constants));
                    if (index < 0)
                    {
                        index = groups.Count;
                        groups.Add((plan, null));
                    }
                }
                else if (!forward && TryFoldSourceConstant(row.Body, out var result))
                {
                    index = groups.FindIndex(group => group.Value is { } value && TermOrder.Compare(value, result, exact: true) == 0);
                    if (index < 0)
                    {
                        index = groups.Count;
                        groups.Add((null, result));
                    }
                }
                else
                {
                    return false;
                }

                if (!keys.TryAdd(key, index))
                {
                    return false;
                }
            }

            if (!forward && groups.Count >= keys.Count || groups.Count < 2)
            {
                return false;
            }

            // DFS visits sorted keys once per exit. The first source row
            // supplies the call site, the first sorted edge fixes layout.
            var order = keys.Values.Distinct().Reverse().ToArray();
            var labels = order.ToDictionary(index => index, _ => Label());
            int last = Label();
            EmitAtomMatrixSelection(column, last, keys.Select(pair => (pair.Key, labels[pair.Value])));
            foreach (int index in order)
            {
                Mark(labels[index]);
                if (groups[index].Call is { } target)
                {
                    Tail(target);
                }
                else
                {
                    owner.EmitLiteralReturn(groups[index].Value!);
                }
            }

            Mark(last);
            Tail(fallback);

            return true;

            EntryCall? Read(Clause clause)
            {
                if (clause.Body is not Expr.Call call || ReadEntryCall(
                    call,
                    clause.Patterns.Cast<Erlang.Pattern.Variable>().Select(item => item.Name).ToArray(),
                    allowControlTransfer: true) is not
                    { ConstructedArgument: null, FunctionArgument: null, SavedInputs: null, RegisterConstructions: null } target
                    || target.Module is { } module && IsTrappingTailBif(module, call.Function, call.Arguments.Count))
                {
                    return null;
                }

                return target;
            }

            void Tail(EntryCall target)
            {
                EmitEntryCallArguments(target);
                EmitPreparedTail(target.Call with { Module = target.Module }, owner.lastEmittedLine);
            }
        }
    }
}
