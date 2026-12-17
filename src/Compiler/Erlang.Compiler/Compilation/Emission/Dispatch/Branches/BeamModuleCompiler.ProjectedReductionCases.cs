using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Keep the producer's result intact until the exact tag is
        // selected. All rows in a width group use the same projections.
        private bool TryEmitProjectedReductionCases(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not
                [
                { Guard: null, Body: Expr.Case { Value: Expr.Call read, Clauses.Count: >= 3 } decision } row
                ]
                || !HasUnconditionalParameters(row) || row.Patterns.Any(IsWildcard)
                || !TryResolveOrdinaryCallTarget(read, out var module))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!MatchesVariables(read.Arguments, parameters[..^1]))
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, (Expr.Call Call, Expr.Call? Next)?>>();
            foreach (var arm in decision.Clauses)
            {
                if (arm is not { Guard: null, Patterns: [var pattern] }
                    || ReadEventRecord(pattern) is not { } head
                    || head.Alias is { } bound && parameters.Any(parameter => parameter.Name == bound.Name)
                    || head.Fields.Keys.Any(key => parameters.Any(parameter => key == parameter.Name)))
                {
                    return false;
                }

                if (!groups.TryGetValue(head.Count, out var tags))
                {
                    tags = new(MapKeyOrder);
                    groups.Add(head.Count, tags);
                }

                if (head.Alias is { } alias && arm.Body is Expr.Variable result && result.Name == alias.Name
                    && parameters.All(parameter => parameter.Name != alias.Name))
                {
                    if (!tags.TryAdd(head.Tag, null))
                    {
                        return false;
                    }
                    continue;
                }

                if (head.Count != 2 || head.Fields.Count != 1 || arm.Body is not Expr.Call call)
                {
                    return false;
                }

                Expr.Call? next = null;
                if (call.Arguments.Count == parameters.Length && call.Arguments[^1] is Expr.Call nested
                    && MatchesVariables(call.Arguments.SkipLast(1).ToArray(), parameters[..^1])
                    && TryResolveOrdinaryCallTarget(call, out var target))
                {
                    next = call with
                    {
                        Module = target
                    };
                    call = nested;
                }

                if (call.Arguments is not [Expr.Variable accumulator, Expr.Variable value]
                    || accumulator.Name != parameters[^1].Name || !head.Fields.ContainsKey(value.Name)
                    || !TryResolveOrdinaryCallTarget(call, out var callee)
                    || !tags.TryAdd(head.Tag, (call with
                    {
                        Module = callee
                    }, next)))
                {
                    return false;
                }
            }

            if (groups.Count < 2 || !groups.TryGetValue(2, out var pairs)
                || pairs.Count < 2 || pairs.Values.Any(item => item is null))
            {
                return false;
            }

            int frame = parameters.Length;
            EmitFrameAllocation(frame, frame);
            for (int i = 0; i < frame; i++)
            {
                SaveOutgoingX(frame - i - 1, i);
            }
            var at = EmitBranchCall(read with
            {
                Module = module
            }, location);
            int invalid = Label();
            var labels = groups.Keys.Reverse().ToDictionary(width => width, _ => Label());
            owner.EmitTupleArityDispatch(invalid, groups.Keys.Select(width => (width, labels[width])).ToArray());
            foreach (var (width, tags) in groups.Reverse())
            {
                Mark(labels[width]);
                owner.EmitTuplePart(0, 0, 1);
                if (width != 2)
                {
                    if (tags.Count == 1)
                    {
                        owner.EmitAtomTest(1, tags.First().Key.Name, invalid);
                    }
                    else
                    {
                        int accepted = Label();
                        EmitAtomMatrixSelection(1, invalid, tags.Keys.Select(key => (key, accepted)));
                        Mark(accepted);
                    }

                    owner.EmitFrameReturn(frame);
                    continue;
                }

                owner.EmitTuplePart(0, 1, 2);
                var entriesByTag = tags.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
                EmitAtomMatrixSelection(1, invalid, tags.Keys.Select(tag => (tag, entriesByTag[tag])));
                foreach (var (tag, step) in tags.Reverse())
                {
                    var (reduce, next) = step!.Value;
                    Mark(entriesByTag[tag]);
                    owner.EmitOrderedTailMoves([(1, 2)], [], [(0, 0)]);
                    if (next is null)
                    {
                        EmitPreparedFrameTail(new EntryCall(
                            reduce,
                            reduce.Module,
                            [],
                            []
                        ), at, frame);
                        continue;
                    }

                    EmitRangeTrim(1, frame - 1);
                    var previous = EmitBranchCall(reduce, at);
                    var restored = Enumerable.Range(0, frame - 1).Select(i => (i, frame - 2 - i)).ToList();
                    owner.EmitOrderedTailMoves([(frame - 1, 0)], [], restored);
                    EmitPreparedFrameTail(new EntryCall(
                        next,
                        next.Module,
                        [],
                        []
                    ), previous, frame - 1);
                }
            }

            EmitBinaryCaseFailure(decision, invalid, 0);

            return true;
        }
    }
}
