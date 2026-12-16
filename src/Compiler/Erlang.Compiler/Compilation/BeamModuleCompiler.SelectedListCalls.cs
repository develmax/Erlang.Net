using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSelectedListCalls(FunctionDefinition function)
        {
            if (function.Clauses.Count is not (1 or 2) || function.Arity < 3 || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            var failures = new List<Action>();
            var plans = new List<(int Position, Atom? Key, Action Emit)>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable table, ..], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Literal setting, Expr.Literal fallback] } lookup,
                            Clauses.Count: >= 2
                        } decision
                    }
                    || source.Name != table.Name || !TryResolveOrdinaryCallTarget(lookup, out _)
                    || CaseSourceLocation(decision) is not { } at)
                {
                    return false;
                }

                int position = -1;
                Atom? key = null;
                var saved = new Dictionary<string, int>();
                int slots = 0;
                for (int index = row.Patterns.Count - 1; index > 0; index--)
                {
                    if (row.Patterns[index] is Erlang.Pattern.Variable field && !IsWildcard(field)
                        && field.Name != table.Name && saved.TryAdd(field.Name, slots))
                    {
                        slots++;
                    }
                    else if (row.Patterns[index] is Erlang.Pattern.Literal { Value: Atom tag } && position < 0)
                    {
                        position = index;
                        key = tag;
                    }
                    else
                    {
                        return false;
                    }
                }

                if (IsWildcard(table) || (position >= 0) != (plans.Count < function.Clauses.Count - 1))
                {
                    return false;
                }

                var calls = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
                foreach (var branch in decision.Clauses)
                {
                    if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom choice }] }
                        || ReadListInvocation(
                            branch.Body,
                            table.Name,
                            saved,
                            CallLocation(lookup, location)
                        ) is not { } send
                        || !calls.TryAdd(choice, send))
                    {
                        return false;
                    }
                }

                plans.Add((position, key, () =>
                {
                    EmitFrameAllocation(function.Arity, slots);
                    for (int index = row.Patterns.Count - 1; index > 0; index--)
                    {
                        if (row.Patterns[index] is Erlang.Pattern.Variable field)
                        {
                            SaveOutgoingX(index, saved[field.Name]);
                        }
                    }

                    owner.EmitConstant(fallback.Value, 2);
                    owner.EmitConstant(setting.Value, 1);
                    EmitBranchCall(lookup, location);
                    int reject = Label();
                    EmitOrderedKeyArms(0, calls, reject);
                    failures.Add(() =>
                    {
                        Mark(reject);
                        EmitCaseEnd(at);
                    });
                }
                ));
            }

            foreach (var plan in plans)
            {
                int next = 0;
                if (plan.Key is not null)
                {
                    next = Label();
                    owner.EmitAtomTest(plan.Position, plan.Key.Name, next);
                }

                plan.Emit();
                if (next > 0)
                {
                    Mark(next);
                }
            }

            foreach (var emit in failures)
            {
                emit();
            }

            return true;
        }

        private Action? ReadListInvocation(
            Expr body,
            string table,
            Dictionary<string, int> saved,
            BeamSourceLocation at
        )
        {
            Expr.Call? flatten = null;
            var fields = new Dictionary<string, int>(saved);
            Action? prepare = null;
            if (body is Expr.Call { Arguments: [Expr.Call inner] } wrapper && TryResolveOrdinaryCallTarget(wrapper, out _))
            {
                flatten = wrapper;
                body = inner;
            }
            else if (body is Expr.Sequence
            {
                Items: [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable first,
                    Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable a, Expr.Literal missing] } read
                },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable second,
                    Value: Expr.Call { Arguments: [Expr.Literal other, Expr.Variable b, Expr.Literal absent] } again
                }, var tail]
            }
                && a.Name == b.Name && saved.TryGetValue(a.Name, out int slot) && DistinctBindings(first, second)
                && TryResolveOrdinaryCallTarget(read, out _) && TryResolveOrdinaryCallTarget(again, out _))
            {
                if (first.Name == table || second.Name == table || !fields.TryAdd(first.Name, slot) || !fields.TryAdd(second.Name, -1))
                {
                    return null;
                }

                // The second lookup is the final use of the original argument.
                // Read it before reusing its slot for the first result.
                fields.Remove(a.Name);
                prepare = () =>
                {
                    Load(slot, 1);
                    owner.EmitConstant(missing.Value, 2);
                    owner.EmitConstant(key.Value, 0);
                    at = EmitBranchCall(read, at);
                    Load(slot, 1);
                    SaveOutgoingX(0, slot);
                    owner.EmitConstant(absent.Value, 2);
                    owner.EmitConstant(other.Value, 0);
                    at = EmitBranchCall(again, at);
                };
                body = tail;
            }

            if (body is not Expr.Call { Arguments: [Expr.Literal format, Expr.List { Items.Count: > 0, Tail: null } args] } send
                || !TryResolveOrdinaryCallTarget(send, out _) || args.Items.Any(item => item is not Expr.Variable))
            {
                return null;
            }

            var items = args.Items.Cast<Expr.Variable>().Reverse().Select(item => fields.GetValueOrDefault(item.Name, -2)).ToArray();
            if (items.Contains(-2) || items.Skip(1).Contains(-1) || (items[0] < 0) != (prepare is not null))
            {
                return null;
            }

            return () =>
            {
                prepare?.Invoke();
                EmitOwnedRecordHeap(items.Length * ConsHeapWords, prepare is null ? 0 : 1);
                for (int i = 0; i < items.Length; i++)
                {
                    int input = items[i];
                    EmitBranchCons(() => owner.Operand(input < 0 ? XRegisterTag : YRegisterTag, Math.Max(0, input)),
                        i == 0 ? null : 0, i == items.Length - 1 ? 1 : 0);
                }

                if (flatten is null)
                {
                    owner.EmitConstant(format.Value, 0);
                    EmitBranchTail(send, saved.Count, at);
                }
                else
                {
                    EmitRangeTrim(saved.Count, 0);
                    owner.EmitConstant(format.Value, 0);
                    var previous = EmitBranchCall(send, at);
                    EmitBranchTail(flatten, 0, previous);
                }
            };
        }
    }
}
