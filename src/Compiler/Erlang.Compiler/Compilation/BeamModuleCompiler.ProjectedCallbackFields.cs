using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedCallbackFields(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable head, Erlang.Pattern.Variable record],
                        Body: Expr.Sequence
                        {
                            Items: [_, .., Expr.Apply { Function: Expr.Variable target, Arguments: [Expr.Variable first, ..] } apply]
                        } body
                    }]
                || !DistinctBindings(head, record) || first.Name != head.Name
                || apply.Arguments.Count != body.Items.Count - 1 || apply.Arguments.Count + 2 >= FirstReservedXRegister)
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { head.Name, record.Name };
            var fields = new SortedDictionary<int, int>();
            Expr.RecordAccess? shape = null;
            int callback = -1;
            foreach (var expression in body.Items.SkipLast(1))
            {
                if (expression is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable key,
                        Value: Expr.RecordAccess { Value: Expr.Variable input } access
                    }
                    || IsWildcard(key) || !names.Add(key.Name) || input.Name != record.Name
                    || access.Index <= 0 || access.Index >= access.Arity
                    || shape is not null && (shape.Name != access.Name || shape.Arity != access.Arity))
                {
                    return false;
                }

                shape ??= access;
                int destination = Array.FindIndex(apply.Arguments.ToArray(), argument =>
                    argument is Expr.Variable variable && variable.Name == key.Name);
                if (key.Name == target.Name)
                {
                    callback = access.Index;
                    destination = apply.Arguments.Count;
                }

                if (destination < 1 || !fields.TryAdd(access.Index, destination))
                {
                    return false;
                }
            }

            if (shape is null || callback < 0 || fields.Values.Distinct().Count() != fields.Count
                || !HasProvenRecordInput(
                    function,
                    1,
                    shape.Name,
                    shape.Arity
                )
                || ReadCallbackFieldConstants(
                    function,
                    shape,
                    callback,
                    apply.Arguments.Count
                ) is not { } known)
            {
                return false;
            }

            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            int remaining = fields.Keys.Count(index => !known.ContainsKey(index));
            int next = 2;
            EmitFrameAllocation(2, 0);
            foreach (var (field, destination) in fields)
            {
                if (known.TryGetValue(field, out var literal))
                {
                    constants.Add((destination, literal));
                    continue;
                }

                int register = --remaining == 0 ? 1 : next++;
                owner.EmitTuplePart(1, field, register);
                if (register != destination)
                {
                    moves.Add((destination, register));
                }
            }

            owner.EmitOrderedTailMoves(moves, constants);
            bool added = owner.provenCallbackSites.Add(apply);
            try
            {
                EmitFunctionValueCallOpcode(apply);
            }
            finally
            {
                if (added)
                {
                    owner.provenCallbackSites.Remove(apply);
                }
            }
            owner.EmitFrameReturn();

            return true;
        }

        // Meet all constructors reaching this specific parameter. Recursive
        // forwarding is allowed only on the same, unchanged formal value.
        // A reference escape, a native producer, or a shadowing scope makes
        // the proof fail. The function reference itself may denote a NIF:
        // the only fact used about it is its arity.
        private Dictionary<int, Term>? ReadCallbackFieldConstants(
            FunctionDefinition function,
            Expr.RecordAccess shape,
            int callback,
            int arity
        )
        {
            var seen = new HashSet<(string, int, int)>();
            Dictionary<int, Term>? known = null;

            return Visit(function, 1) ? known : null;

            bool Visit(FunctionDefinition target, int index)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)))
                {
                    return false;
                }

                if (!seen.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, invocation) =>
                {
                    var actual = invocation.Arguments[index];
                    if (actual is Expr.Variable forwarded)
                    {
                        var clause = caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, invocation));
                        if (clause is null || forwarded.Name == VariableScopeNames.Wildcard)
                        {
                            return false;
                        }

                        int parameter = Array.FindIndex(clause.Patterns.ToArray(), pattern =>
                            pattern is Erlang.Pattern.Variable variable && variable.Name == forwarded.Name);

                        return parameter >= 0 && Visit(caller, parameter);
                    }

                    if (actual is Expr.Call producer && HasOrdinaryClosedTryTarget(producer))
                    {
                        var local = localFunctions[(producer.Function, producer.Arguments.Count)];

                        return local.Clauses.Count > 0 && local.Clauses.All(row => Join(row.Body));
                    }

                    return Join(actual);
                }
                );
            }

            bool Join(Expr expression)
            {
                if (expression is not Expr.RecordConstruction { Wildcard: null } record
                    || record.Definition.Name != shape.Name || record.Definition.Fields.Count + 1 != shape.Arity
                    || record.Fields.Select(field => field.Name).Distinct(StringComparer.Ordinal).Count() != record.Fields.Count)
                {
                    return false;
                }

                var values = record.Fields.ToDictionary(field => field.Name, field => field.Value, StringComparer.Ordinal);
                var constants = new Dictionary<int, Term>();
                for (int index = 1; index < shape.Arity; index++)
                {
                    var field = record.Definition.Fields[index - 1];
                    var source = values.GetValueOrDefault(field.Name, field.Value);
                    if (index == callback)
                    {
                        if (source is not Expr.FunctionReference reference || reference.Arity != arity
                            || !entries.ContainsKey((reference.Name, reference.Arity)))
                        {
                            return false;
                        }
                    }
                    else if (TryFoldSourceConstant(source, out var value) && value is Integer or Atom or Nil)
                    {
                        constants.Add(index, value);
                    }
                }

                if (known is null)
                {
                    known = constants;
                }
                else
                {
                    foreach (int index in known.Keys.ToArray())
                    {
                        if (!constants.TryGetValue(index, out var literal) || !literal.Equals(known[index]))
                        {
                            known.Remove(index);
                        }
                    }
                }

                return true;
            }
        }
    }
}
