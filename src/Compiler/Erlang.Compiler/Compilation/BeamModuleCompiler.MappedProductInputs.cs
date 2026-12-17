using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Require every incoming edge to originate in [] or a successful
        // nil-terminated mapper. A tuple-filter row additionally needs the
        // element width. Neither an escaping function nor a native body is a
        // source of facts. Following parameters is safe outside nested scopes.
        private bool HasMappedProductInput(FunctionDefinition target, bool pairs)
        {
            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            var pending = new Stack<(FunctionDefinition Function, int Argument)>();
            var visited = new HashSet<(string Name, int Arity, int Argument)>();
            bool seeded = false;
            pending.Push((target, 0));
            while (pending.TryPop(out var path))
            {
                var function = path.Function;
                int index = path.Argument;
                if (!visited.Add((function.Name, function.Arity, index)))
                {
                    continue;
                }

                var signature = (function.Name, function.Arity);
                if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                    || sites.Indirect.Contains(signature) || !sites.Direct.TryGetValue(signature, out var edges))
                {
                    return false;
                }

                foreach (var edge in edges)
                {
                    if (edge.InNestedScope)
                    {
                        return false;
                    }

                    var argument = edge.Call.Arguments[index];
                    if (argument is Expr.Variable variable)
                    {
                        if (signature == (target.Name, target.Arity) && index == 0
                            && (edge.Caller.Name, edge.Caller.Arity) == signature
                            && edge.Clause.Patterns is [Erlang.Pattern.List { Tail: Erlang.Pattern.Variable tail }, ..]
                            && tail.Name == variable.Name)
                        {
                            continue;
                        }

                        int source = FindAtomParameter(edge.Clause.Patterns, variable.Name);
                        if (source >= 0)
                        {
                            pending.Push((edge.Caller, source));
                            continue;
                        }
                        if (!HasDefinition(edge, variable.Name))
                        {
                            return false;
                        }
                    }
                    else if (!HasList(argument))
                    {
                        return false;
                    }

                    seeded = true;
                }
            }

            return seeded;

            bool HasList(Expr expression) =>
                IsNilExpression(expression) || expression is Expr.Call { Module: null, DynamicRemote: false } call
                && !owner.IsDeclaredNative((call.Function, call.Arguments.Count))
                && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var producer)
                && producer.HasNilTerminatedMapperResult && producer.IsRecursiveListMapper
                && (!pairs || producer.RecursiveGenerator is
                { Items: [Expr.Tuple { Items.Count: 2 }], Qualifiers: [ComprehensionQualifier.Generator, ..] });

            bool HasDefinition(AtomCallSites.Site edge, string name)
            {
                if (edge.Clause.Body is not Expr.Sequence sequence)
                {
                    return false;
                }

                foreach (var item in sequence.Items)
                {
                    if (LocalFunctionEntries.Walk(item).Any(expression => ReferenceEquals(expression, edge.Call)))
                    {
                        break;
                    }
                    if (item is not Expr.Match match)
                    {
                        continue;
                    }
                    if (match.Pattern is Erlang.Pattern.Variable simple && simple.Name == name)
                    {
                        return HasList(match.Value);
                    }
                    if (match.Pattern is Erlang.Pattern.Tuple tuple && match.Value is Expr.Call produce)
                    {
                        int field = FindAtomParameter(tuple.Items, name);
                        if (field >= 0)
                        {
                            return HasFixedCallResult(produce, result =>
                                result is Expr.Tuple output && output.Items.Count == tuple.Items.Count && HasList(output.Items[field]));
                        }
                    }
                }

                return false;
            }
        }

        private bool TryEmitDelayedMapperProducts(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || !function.IsRecursiveListMapper || !function.HasNilTerminatedMapperResult
                || function.IsStrictRecursiveListMapper || function.Arity is not (1 or 2)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable tail }, ..],
                    Body: Expr.List { Items: [var product], Tail: Expr.Call recur }
                } row, ..]
                || !IsThreadEdge(recur, function)
                || !IndependentVariables(row.Patterns.Skip(1)))
            {
                return false;
            }

            // A proven list has one identity exit instead of a nil arm
            // and a bad_generator arm. Its element type still needs an
            // independent proof before dropping the tuple failure edge.
            bool proper = function.Clauses[^1] is
            {
                Guard: null,
                Patterns: [Erlang.Pattern.Variable baseInput, ..],
                Body: Expr.Variable baseResult
            } finish && !IsWildcard(baseInput) && baseInput.Name == baseResult.Name
                && finish.Patterns.Skip(1).All(IsEffectWildcard);
            if (!proper && (function.Clauses is not [..,
                { Guard: null, Patterns: [var nil, ..], Body: var done } terminal,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable invalid, ..], Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable rejected]
                        }]
                    }
                } failure]
                || !IsEmptyListPattern(nil) || !IsNilExpression(done)
                || !terminal.Patterns.Skip(1).All(IsEffectWildcard) || !failure.Patterns.Skip(1).All(IsEffectWildcard)
                || IsWildcard(invalid) || invalid.Name != rejected.Name))
            {
                return false;
            }

            int exits = proper ? 1 : 2;
            var calls = new List<Expr.Call>();

            bool ReadLeaves(Expr item)
            {
                switch (item)
                {
                    case Expr.Call call:
                        calls.Add(call);

                        return true;
                    case Expr.Tuple tuple:
                        return tuple.Items.All(ReadLeaves);
                    case Expr.List list:
                        return list.Items.All(ReadLeaves) && (list.Tail is null || ReadLeaves(list.Tail));
                    default:
                        return item is Expr.Variable || TryFoldSourceConstant(item, out _);
                }
            }

            if (!ReadLeaves(product) || calls.Count is not (1 or 2))
            {
                return false;
            }

            bool pair = head is Erlang.Pattern.Tuple;
            bool capture = function.Arity > 1;
            var context = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var slots = new Dictionary<Expr.Call, ProductValue>(ReferenceEqualityComparer.Instance);
            var bindings = new Dictionary<string, ProductValue>(StringComparer.Ordinal);
            var first = calls[0];
            Expr.Call? second = null;
            Term? parameter = null;
            bool keepHead = !pair && calls.Count == 1;
            if (pair)
            {
                if (capture || calls.Count != 1 || function.Clauses.Count != 2 + exits
                    || head is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }
                    || !DistinctBindings(left, right, tail) || !MatchesVariables(first.Arguments, left, right)
                    || function.Clauses[1] is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable rest }],
                        Body: Expr.Call retry
                    }
                    || !IsEffectWildcard(ignored) || IsWildcard(rest) || !IsThreadEdge(retry, function)
                    || !MatchesVariables(retry.Arguments, rest))
                {
                    return false;
                }
                bindings.Add(right.Name, new ProductValue { Y = 0 });
            }
            else if (keepHead)
            {
                if (capture || function.Clauses.Count != 1 + exits || head is not Erlang.Pattern.Variable retained
                    || !DistinctBindings(retained, tail) || first.Arguments is not [Expr.Variable source, Expr.Literal option]
                    || source.Name != retained.Name)
                {
                    return false;
                }

                // The original head stays live across both calls. Exchange
                // the tail for the result, then construct the product once.
                parameter = option.Value;
                bindings.Add(retained.Name, new ProductValue { Y = 1 });
            }
            else
            {
                if (function.Clauses.Count != 1 + exits || calls.Count != 2 || head is not Erlang.Pattern.Variable item
                    || !DistinctBindings([item, tail, .. context]) || !MatchesVariables(first.Arguments, [item, .. context])
                    || !MatchesVariables(calls[1].Arguments, item))
                {
                    return false;
                }
                var transform = calls[1];
                if (!BindActionCall(ref transform))
                {
                    return false;
                }
                second = transform;
                slots.Add(calls[1], new ProductValue { Y = capture ? 1 : 0 });
            }

            slots.Add(calls[0], new ProductValue { Y = capture || keepHead ? 0 : 1 });
            if (!MatchesVariables(recur.Arguments, [tail, .. context])
                || !BindActionCall(ref first) && !(keepHead && first is { Function: AutoImportNames.AtomToBinary, DynamicRemote: false }
                    && owner.ResolvesErlangBif(first))
                || PlanDelayedProducts(
                    product,
                    bindings,
                    slots,
                    true
                ) is not { } emit)
            {
                return false;
            }

            bool closed = HasMappedProductInput(function, pair);
            if (pair && !closed)
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(function.Arity, function.Arity + 1);
            if (capture)
            {
                SaveOutgoingX(1, 2);
            }

            if (pair)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                owner.EmitTuplePart(0, 0, 1);
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.MoveToX0(XRegisterTag, 1);
                ReloadOutgoingY(0, 1);
            }
            else
            {
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                if (parameter is not null)
                {
                    owner.EmitConstant(parameter, 1);
                }

                ReloadOutgoingY(1, 0);
            }

            // On return, X0 and the consumed slot exchange roles. The
            // recursive call must follow all potentially failing leaf calls.
            var at = EmitBranchCall(first, location);
            owner.Op(Swap, YRegisterTag, keepHead ? 0 : 1);
            owner.Operand(XRegisterTag, 0);
            if (second is not null)
            {
                at = EmitBranchCall(second, at);
                if (capture)
                {
                    ReloadOutgoingY(0, 2);
                    ReloadOutgoingY(2, 1);
                    SaveOutgoingX(0, 2);
                    EmitRangeTrim(1, 2);
                    owner.MoveToX0(XRegisterTag, 2);
                }
                else
                {
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                }
            }

            if (at != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitFieldCall(function.Arity, owner.LocalCallTarget(function.Name, function.Arity, entries[(function.Name, function.Arity)]));
            emit();
            owner.EmitFrameReturn(2);

            if (proper || closed)
            {
                Mark(empty);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitMappingEnd(empty, Label(), at == location ? null : location);
            }

            return true;
        }
    }
}
