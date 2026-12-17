using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A constant-return arm on a disjoint atom does not require a frame.
        // Only is_tuple can reach it from the tuple group. Arity and tag
        // failures still belong to the original function_clause edge.
        private bool TryEmitOptionalTransformHead(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 2
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var prefix, Erlang.Pattern.Variable ignored], Body: var identity
                })
            {
                return false;
            }

            Atom omitted;
            if (prefix is Erlang.Pattern.Literal { Value: Atom marker } && identity is Expr.Literal { Value: Atom returned }
                && marker.Equals(returned))
            {
                omitted = marker;
            }
            else if (prefix is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var literal)
                && literal is Erlang.Pattern.Literal { Value: Atom exact } && identity is Expr.Variable output
                && !IsWildcard(binding) && binding.Name != ignored.Name && output.Name == binding.Name)
            {
                omitted = exact;
            }
            else
            {
                return false;
            }

            if (function.Clauses.Count != 2)
            {
                return TryEmitProjectedPairFormats(function, omitted, failure)
                    || TryEmitOptionalTaggedRows(function.Clauses.Skip(1), omitted, failure);
            }

            var row = function.Clauses[1];
            if (row is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable other],
                    Body: Expr.Case decision
                }
                && !IsWildcard(key) && key.Name != other.Name
                && ReadOptionalAtomMap(decision, key.Name) is { } keys && keys.Add(omitted))
            {
                int accepted = Label();
                int rejected = Label();
                owner.EmitMembershipSelect(0, rejected, keys.Select(item => ((Term)item, accepted)));
                Mark(accepted);
                owner.instructions.WriteByte(Return);
                Mark(rejected);
                EmitCaseEnd(CaseSourceLocation(decision));

                return true;
            }

            if (row.Patterns is [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable, Erlang.Pattern.Variable] }, _]
                && TryEmitTerminalCaseTuple(function with
                {
                    Clauses = [row]
                }, failure, omitted))
            {
                return true;
            }

            if (TryEmitConditionalRecordFields(row, omitted, failure))
            {
                return true;
            }

            int nonTuple = Label();
            if (!TryEmitTransformedRecordFields(
                function,
                row,
                failure,
                nonTuple
            ))
            {
                owner.nextLabel = nonTuple;

                return false;
            }

            EmitTransformOmission(omitted, nonTuple, failure);

            return true;
        }

        private void EmitTransformOmission(Atom omitted, int label, int failure)
        {
            Mark(label);
            owner.EmitAtomTest(0, omitted.Name, failure);
            owner.instructions.WriteByte(Return);
        }

        private static SortedSet<Atom>? ReadOptionalAtomMap(Expr.Case decision, string binding)
        {
            if (decision.Value is not Expr.Variable selector || selector.Name != binding || decision.Clauses.Count < 2)
            {
                return null;
            }

            var keys = new SortedSet<Atom>(AtomDispatchOrder);
            foreach (var row in decision.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Literal { Value: Atom value }
                    }
                    || !key.Equals(value) || !keys.Add(key))
                {
                    return null;
                }
            }

            return keys;
        }

        private void EmitTaggedPayloadCall(Atom key, Expr.Call call)
        {
            EmitFrameAllocation(4, 0);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(call, location);
            EmitTaggedRegisterResult(key);
            owner.EmitFrameReturn(0);
        }

        // Keep the original argument in X0 on every head failure. A group
        // of aliases may share a single exact payload test and return.
        private bool TryEmitAliasedPairRows(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses.Count < 2)
            {
                return false;
            }

            var keys = new SortedDictionary<Atom, (Atom? Required, Expr.Call? Call)>(AtomDispatchOrder);
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [var head, Erlang.Pattern.Variable state] })
                {
                    return false;
                }

                if (head is AliasPattern alias && TryReadPatternAlias(alias, out var whole, out var product)
                    && product is Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Literal { Value: Atom required }]
                    }
                    && !IsWildcard(whole) && whole.Name != state.Name
                    && row.Body is Expr.Variable returned && returned.Name == whole.Name
                    && keys.TryAdd(key, (required, null)))
                {
                    continue;
                }

                if (head is not Erlang.Pattern.Tuple { Items: [AliasPattern field, Erlang.Pattern.Variable payload] }
                    || !TryReadPatternAlias(field, out var tag, out var literal)
                    || literal is not Erlang.Pattern.Literal { Value: Atom dispatch }
                    || !DistinctBindings(tag, payload, state)
                    || row.Body is not Expr.Tuple { Items: [Expr.Variable name, Expr.Call call] }
                    || name.Name != tag.Name || !MatchesVariables(call.Arguments, payload, state)
                    || !HasOrdinaryClosedTryTarget(call) || !keys.TryAdd(dispatch, (null, call)))
                {
                    return false;
                }
            }

            if (keys.Values.Count(row => row.Required is not null) < 2)
            {
                return false;
            }

            bool projections = keys.Values.Any(row => row.Call is not null);
            var shared = new Dictionary<Atom, int>();
            var targets = new List<(Term Key, int Label)>();
            var blocks = new List<(int Label, Atom Key, Atom? Required, Expr.Call? Call)>();
            foreach (var (key, row) in keys.Reverse())
            {
                if (row.Required is not null && shared.TryGetValue(row.Required, out int existing))
                {
                    targets.Add((key, existing));
                    continue;
                }

                int entry = Label();
                if (row.Required is not null)
                {
                    shared.Add(row.Required, entry);
                }

                targets.Add((key, entry));
                blocks.Add((entry, key, row.Required, row.Call));
            }

            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                failure
            );
            owner.EmitTuplePart(0, 0, 2);
            if (projections)
            {
                owner.EmitTuplePart(0, 1, 3);
            }

            targets.Reverse();
            owner.EmitMembershipSelect(2, failure, targets);
            foreach (var (entry, key, required, call) in blocks)
            {
                Mark(entry);
                if (call is not null)
                {
                    EmitTaggedPayloadCall(key, call);
                    continue;
                }

                if (!projections)
                {
                    owner.EmitTuplePart(0, 1, 2);
                }

                owner.EmitAtomTest(projections ? 3 : 2, required!.Name, failure);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool TryEmitOptionalTaggedRows(IEnumerable<Clause> clauses, Atom omitted, int failure)
        {
            var rows = new SortedDictionary<Atom, (Expr.Call? Target, Expr.Case? Select, SortedSet<Atom>? Atoms)>(AtomDispatchOrder);
            foreach (var row in clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload] },
                            Erlang.Pattern.Variable state
                        ],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var operation },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable result] }
                            ]
                        }
                    }
                    || !tag.Equals(wrapper) || bound.Name != result.Name || !DistinctBindings(payload, bound)
                    || state.Name == bound.Name || state.Name == payload.Name || rows.ContainsKey(tag))
                {
                    return false;
                }

                if (operation is Expr.Call call && !IsWildcard(state) && MatchesVariables(call.Arguments, payload, state)
                    && HasOrdinaryClosedTryTarget(call))
                {
                    rows.Add(tag, (call, null, null));
                }
                else if (operation is Expr.Case decision && ReadOptionalAtomMap(decision, payload.Name) is { } atoms)
                {
                    rows.Add(tag, (null, decision, atoms));
                }
                else
                {
                    return false;
                }
            }

            if (rows.Count < 2 || rows.Values.All(row => row.Select is null))
            {
                return false;
            }

            int nonTuple = Label();
            EmitProjectionTest(IsTuple, 0, nonTuple);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            var schedule = rows.Reverse().Select(row =>
                (row.Key, row.Value, Target: Label(), Results: row.Value.Atoms?.Reverse()
                    .Select(atom => (Atom: atom, Target: Label())).ToArray())).ToArray();
            var failures = new List<(int Label, Expr.Case Decision)>();
            owner.EmitMembershipSelect(2, failure, schedule.Reverse().Select(row => ((Term)row.Key, row.Target)));
            foreach (var (key, plan, destination, results) in schedule)
            {
                Mark(destination);
                if (plan.Target is { } call)
                {
                    EmitTaggedPayloadCall(key, call);
                }
                else
                {
                    int rejected = Label();
                    failures.Add((rejected, plan.Select!));
                    owner.EmitMembershipSelect(3, rejected, results!.Reverse().Select(item => ((Term)item.Atom, item.Target)));
                    foreach (var item in results!)
                    {
                        Mark(item.Target);
                        owner.EmitLiteralReturn(Term.Tuple(key, item.Atom));
                    }
                }
            }

            EmitTransformOmission(omitted, nonTuple, failure);
            foreach (var (rejected, decision) in failures)
            {
                Mark(rejected);
                owner.EmitLine(CaseSourceLocation(decision) ?? location);
                owner.Op(CaseEnd, XRegisterTag, 3);
            }

            return true;
        }
    }
}
