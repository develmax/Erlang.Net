using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A fresh aggregate feeds a checked call. No projection of the
        // returned tuple survives, so only the tag and arity tests remain.
        // Allocate caller inputs in increasing last-use order (beam_trim).
        private bool TryEmitCheckedSetupSequence(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable argument, Value: var aggregate },
                            Expr.Match { Pattern: var pattern, Value: Expr.Call { Arguments: [Expr.Variable input] } first } check,
                            Expr.Call, .., Expr.Call]
                    } sequence
                } clause]
                || clause.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([argument, .. clause.Patterns.Cast<Erlang.Pattern.Variable>()])
                || input.Name != argument.Name || !BindColumnCall(ref first)
                || ReadEventRecord(pattern) is not { Alias: null } result
                || aggregate is not (Expr.Tuple or Expr.List)
                || LocalFunctionEntries.Walk(aggregate).Any(e => e is not (Expr.Tuple or Expr.List or Expr.Variable or Expr.Literal)))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().Select((v, i) => (v.Name, i))
                .ToDictionary(p => p.Name, p => p.i, StringComparer.Ordinal);
            if (result.Fields.Keys.Any(key => parameters.ContainsKey(key) || key == argument.Name)
                || ReadCallArgumentConstructions(
                    [aggregate],
                    -1,
                    new Dictionary<string, int>(),
                    inputs: parameters
                ) is not { } plan)
            {
                return false;
            }

            var calls = new List<Expr.Call>();
            var last = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var item in sequence.Items.Skip(2))
            {
                if (item is not Expr.Call call || !BindColumnCall(ref call))
                {
                    return false;
                }

                foreach (var operand in call.Arguments)
                {
                    if (operand is not Expr.Variable source || !parameters.ContainsKey(source.Name))
                    {
                        return false;
                    }

                    last[source.Name] = calls.Count;
                }

                calls.Add(call);
            }

            if (last.Count == 0)
            {
                return false;
            }

            var saved = last.Keys.OrderBy(name => last[name]).ThenByDescending(name => parameters[name]).ToArray();
            var slots = saved.Select((name, slot) => (name, slot)).ToDictionary(p => p.name, p => p.slot, StringComparer.Ordinal);
            EmitFrameAllocation(function.Arity, saved.Length, plan.Constructions.Sum(c => c.HeapWords));
            for (int slot = 0; slot < saved.Length; slot++)
            {
                SaveOutgoingX(parameters[saved[slot]], slot);
            }

            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            var previous = EmitBranchCall(first, location);
            int bad = Label();
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                0,
                result.Tag,
                result.Count
            );

            int removed = 0;
            for (int i = 0; i < calls.Count; i++)
            {
                var call = calls[i];
                int count = call.Arguments.Count;
                var args = call.Arguments.Cast<Expr.Variable>().ToArray();
                for (int j = count - 1; j >= 0; j--)
                {
                    ReloadOutgoingY(slots[args[j].Name] - removed, j);
                    if (last[args[j].Name] != i || i == calls.Count - 1
                        || args.Take(j).Any(value => last[value.Name] == i))
                    {
                        continue;
                    }

                    int keep = removed;
                    while (keep < saved.Length && last[saved[keep]] == i)
                    {
                        keep++;
                    }

                    EmitRangeTrim(keep - removed, saved.Length - keep);
                    removed = keep;
                }

                if (i == calls.Count - 1)
                {
                    EmitProtectedProjectionTail(call, saved.Length - removed, previous);
                }
                else
                {
                    previous = EmitBranchCall(call, previous);
                }
            }

            EmitColumnMatchFailure(
                bad,
                check,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
