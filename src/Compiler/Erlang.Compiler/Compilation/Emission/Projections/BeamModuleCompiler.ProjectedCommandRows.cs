using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedCommand(
            Expr.Call Call,
            Term Parameter,
            Atom Expected,
            ValueLayer[] Layers,
            Expr.Match Match
        );

        private bool TryEmitProjectedCommandRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity != 1 || function.Clauses.Count < 4 || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable selector, Erlang.Pattern.Variable ignored] }],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal unknown, Expr.Variable supplied] }] } failed
                } || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal wrong, Expr.Variable raw] }] } invalid
                }
                || !IndependentVariables([ignored], selector) || IsWildcard(selector) || IsWildcard(input)
                || selector.Name != supplied.Name || input.Name != raw.Name
                || !HasOrdinaryClosedTryTarget(failed) || !HasOrdinaryClosedTryTarget(invalid))
            {
                return false;
            }

            var direct = new SortedDictionary<Atom, Expr.Call>(AtomDispatchOrder);
            var complex = new SortedDictionary<Atom, CheckedCommand>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable argument
                        ]
                        }]
                    }
                    || IsWildcard(argument) || direct.ContainsKey(key) || complex.ContainsKey(key))
                {
                    return false;
                }

                if (row.Body is Expr.Call tail && MatchesVariables(tail.Arguments, argument) && BindActionCall(ref tail))
                {
                    direct.Add(key, tail);
                    continue;
                }

                if (row.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable parameter, Value: var initial },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom expected }, Erlang.Pattern.Variable value
                            ]
                            },
                            Value: Expr.Call invoke
                        } match,
                        var result
                    ]
                    }
                    || !DistinctBindings(argument, parameter, value) || !MatchesVariables(invoke.Arguments, argument, parameter)
                    || !TryFoldSourceConstant(initial, out var constant) || !BindActionCall(ref invoke)
                    || result is Expr.Sequence || ReadValueLayers(result, value) is not { } layers)
                {
                    return false;
                }

                complex.Add(key, new CheckedCommand(
                    invoke,
                    constant,
                    expected,
                    layers,
                    match
                ));
            }

            if (direct.Count == 0 || complex.Count == 0)
            {
                return false;
            }

            int badKey = Label();
            int badRow = Label();
            var keys = direct.Keys.Concat(complex.Keys).OrderBy(atom => atom, AtomDispatchOrder).ToArray();
            var targets = new Dictionary<Atom, int>();
            var bodies = new List<Action>();
            var failures = new List<Action>();
            // Equivalent tail calls share a single block. Use the source
            // location of the first key in the ordered dispatch table.
            foreach (var group in keys.GroupBy(key => direct.TryGetValue(key, out var call)
                ? (call.Module, call.Function, (Atom?)null)
                : (null, string.Empty, (Atom?)key)).Reverse())
            {
                int label = Label();
                foreach (var key in group)
                {
                    targets.Add(key, label);
                }

                var first = group.First();
                if (direct.TryGetValue(first, out var action))
                {
                    bodies.Add(() =>
                    {
                        Mark(label);
                        EmitPreparedTail(action, location);
                    });
                    continue;
                }

                var command = complex[first];
                bodies.Add(() =>
                {
                    Mark(label);
                    int reject = Label();
                    EmitFrameAllocation(1, 0);
                    owner.EmitConstant(command.Parameter, 1);
                    var at = EmitBranchCall(command.Call, location);
                    EmitDetailRecordTest(
                        0,
                        2,
                        command.Expected,
                        reject
                    );
                    EmitOwnedRecordHeap(command.Layers.Sum(layer => layer.Words), 1);
                    owner.EmitTuplePart(0, 1, 0);
                    EmitValueLayers(command.Layers, 0, 0);
                    owner.EmitFrameReturn(0);
                    failures.Add(() =>
                    {
                        Mark(reject);
                        if (command.Match.SourceLine > 0 && command.Match.SourceLine != at.Line)
                        {
                            owner.EmitLine(new BeamSourceLocation(command.Match.PreprocessorFile ?? location.File, command.Match.SourceLine));
                        }

                        owner.Op(BadMatch, XRegisterTag, 0);
                    });
                });
            }

            owner.EmitTupleCheck(0, 2, badRow);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitLiteralBranches(1, badKey, keys.Select(key => ((Term)key, targets[key])).ToArray());
            foreach (var emit in bodies)
            {
                emit();
            }

            Mark(badKey);
            EmitOwnedRecordHeap(3, 2);
            EmitMatchedPair(unknown.Value, 1);
            EmitPreparedTail(failed, location);
            Mark(badRow);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(wrong.Value, 0);
            EmitPreparedTail(invalid, location);
            foreach (var emit in failures)
            {
                emit();
            }

            return true;
        }
    }
}
