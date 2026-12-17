using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitStackBoundClosure(
            Expr.Fun callback,
            Dictionary<string, int> bindings,
            int destination,
            int destinationTag = XRegisterTag,
            bool heapChecked = true
        )
        {
            var previous = variables;
            try
            {
                variables = bindings;
                EmitGeneralClosure(
                    callback,
                    heapChecked: heapChecked,
                    destination: destination,
                    destinationTag: destinationTag
                );
            }
            finally
            {
                variables = previous;
            }
        }

        private bool TryEmitRetainedClosureOwner(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable resource, Value: Expr.Call create },
                            _, ..,
                            Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Fun { SelfName: null } callback },
                            Expr.Call { Arguments: [Expr.Variable supplied, Expr.Call generator] } apply,
                            Expr.Variable returned
                        ]
                    } sequence
                } row
            ] || supplied.Name != name.Name || returned.Name != resource.Name
                || !TryResolveOrdinaryCallTarget(apply, out var visitor)
                || !TryResolveOrdinaryCallTarget(create, out var constructor)
                || ReadEntryCall(generator, []) is not { } source)
            {
                return false;
            }

            var parameters = row.Patterns.OfType<Erlang.Pattern.Variable>().ToArray();
            if (parameters.Length != function.Arity || !MatchesVariables(create.Arguments, parameters)
                || !DistinctBindings([.. parameters, resource, name]))
            {
                return false;
            }
            var bindings = parameters.Append(resource).ToDictionary(p => p.Name, _ => (Term)Nil.Value);
            var captures = ClosureCaptures.Capture(callback, bindings);
            if (captures.Count != 1 || !captures.ContainsKey(resource.Name))
            {
                return false;
            }

            var effects = new List<EntryCall>();
            foreach (var item in sequence.Items.Skip(1).SkipLast(3))
            {
                if (item is not Expr.Call { Arguments: [Expr.Variable operand, ..] } action
                    || operand.Name != resource.Name || !TryResolveOrdinaryCallTarget(action, out var module))
                {
                    return false;
                }

                var literals = new List<(int, Term)>();
                for (int i = 1; i < action.Arguments.Count; i++)
                {
                    if (!TryFoldSourceConstant(action.Arguments[i], out var literal))
                    {
                        return false;
                    }
                    literals.Add((i, literal));
                }
                effects.Add(new(
                    action,
                    module,
                    [],
                    literals
                ));
            }

            // The owner crosses every call and survives the visitor. The shorter
            // lived callback occupies the low slot only until the source returns.
            EmitFrameAllocation(function.Arity, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(create with { Module = constructor }, location);
            SaveOutgoingX(0, 1);
            for (int i = 0; i < effects.Count; i++)
            {
                var effect = effects[i];
                owner.EmitOrderedTailMoves([], effect.Constants, i == 0 ? null : [(0, 1)]);
                at = EmitBranchCall(effect.Call with { Module = effect.Module }, at);
            }
            EmitStackBoundClosure(
                callback,
                new() { [resource.Name] = 1 },
                0,
                YRegisterTag,
                heapChecked: false
            );
            EmitEntryCall(source, at);
            at = CallLocation(generator, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(apply with { Module = visitor }, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
