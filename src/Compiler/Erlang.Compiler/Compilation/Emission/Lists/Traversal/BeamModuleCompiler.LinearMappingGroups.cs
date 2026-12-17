using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private readonly Dictionary<(string Name, int Arity, int Core), string> linearClosureNames = [];

    // For a straight-line owner the match-fail counter is advanced while
    // translating the lambda bodies. A letrec and an anonymous lifted fun
    // subsequently draw from the same counter, independently of make_fun order.
    private string? ReadLinearClosureIdentity(FunctionDefinition owner, Expr.Fun closure, int coreOrdinal)
    {
        if (linearClosureNames.TryGetValue((owner.Name, owner.Arity, coreOrdinal), out string? assigned))
            return assigned;

        if (coreOrdinal != 0 || closure.SelfName is not null || closure.Clauses.Count < 2
            || owner.Clauses is not [var parent] || !HasTupleParameter(closure)
            || parent.Guard is { } guard && LocalFunctionEntries.Walk(guard).Any(e => e is not (Expr.Binary or Expr.Variable or Expr.Call or Expr.Literal))
            || LocalFunctionEntries.Walk(parent.Body).Count(node => node is Expr.Fun or Expr.ListComprehension
                or Expr.MapComprehension or Expr.BinaryComprehension or Expr.Receive) != 1)
            return null;

        IReadOnlyList<Expr> terms = parent.Body is Expr.Sequence sequence ? sequence.Items : [parent.Body];
        bool direct = terms.Count == 1 && terms[0] is Expr.Call { DynamicRemote: false } call
            && call.Arguments.Any(a => ReferenceEquals(a, closure));
        bool bound = terms.Count >= 2 && terms[0] is Expr.Match { Pattern: Pattern.Variable parameter, Value: Expr.Fun value }
            && ReferenceEquals(value, closure) && parameter.Name != VariableScopeNames.Wildcard
            && LocalFunctionEntries.Walk(terms[1]).OfType<Expr.Call>()
                .Any(consumer => consumer.Arguments.Any(a => a is Expr.Variable v && v.Name == parameter.Name));
        if (!direct && !bound)
            return null;

        return LinearClosureName(owner, HasUnconditionalExit(closure) ? 0 : 1);

        static bool HasTupleParameter(Expr.Fun fun) =>
            fun.Clauses.Any(row => row.Patterns.Any(p => p is Pattern.Tuple or AliasPattern));
    }

    private static bool HasUnconditionalExit(Expr.Fun closure) =>
        closure.Clauses.Any(c => c.Guard is null && HasUnconditionalParameters(c));

    private static string LinearClosureName(FunctionDefinition owner, int ordinal) =>
        FormattableString.Invariant($"-{owner.Name}/{owner.Arity}-anonymous-{ordinal}-");

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractLinearMappingGroup(
            FunctionDefinition function,
            BeamSourceLocation location,
            HashSet<(string Name, int Arity)> declared,
            IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
        )
    {
        if (!automaticCoreInlining || ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || OnLoadFunction is not null
            || function.IsInlineFailure || IsDeclaredNative((function.Name, function.Arity))
            || function.Clauses.Any(c => c.Guard is not null))
            return null;

        var all = LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk)
            .Where(node => node is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension)
            .ToArray();
        var core = OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Core).ToArray();
        var callbacks = core.OfType<Expr.Fun>().ToArray();
        var generators = core.OfType<Expr.ListComprehension>().ToArray();
        if (callbacks.Length < 2 || generators.Length == 0 || callbacks.Length + generators.Length != all.Length
            || callbacks.Any(c => c.SelfName is not null) || !Enumerable.SequenceEqual<Expr>(all, core, ReferenceEqualityComparer.Instance)
            || !callbacks.Any(c => !HasUnconditionalExit(c)))
            return null;

        // Do not guess how case dispatch or nested letrecs reorder definitions.
        // Restrict to direct call arguments and top-level generator bindings.
        var owners = new Dictionary<Expr.ListComprehension, Clause>(ReferenceEqualityComparer.Instance);
        foreach (var row in function.Clauses)
        {
            IReadOnlyList<Expr> body = row.Body is Expr.Sequence sequence ? sequence.Items : [row.Body];
            foreach (var item in body)
            {
                Expr value = item is Expr.Match match ? match.Value : item;
                if (value is Expr.ListComprehension query)
                {
                    if (!owners.TryAdd(query, row))
                        return null;
                }
                else if (LocalFunctionEntries.Walk(value).Any(e => e is Expr.Fun or Expr.ListComprehension)
                    && (value is not Expr.Call { DynamicRemote: false } invoke
                        || invoke.Arguments.Count(a => a is Expr.Fun) != 1))
                    return null;
            }
        }

        if (owners.Count != generators.Length)
            return null;

        var ordinals = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < core.Length; i++)
        {
            if (!ordinals.TryAdd(core[i], i))
                return null;
        }

        int failureCount = callbacks.Count(c => !HasUnconditionalExit(c));
        var replacements = new Dictionary<Expr, Expr>(ReferenceEqualityComparer.Instance);
        var helpers = new Dictionary<Expr, (FunctionDefinition Function, BeamSourceLocation Location)>(ReferenceEqualityComparer.Instance);
        int ssa = failureCount;
        foreach (var query in generators)
        {
            if (query is not
                {
                    Items: [var element],
                    Qualifiers: [ComprehensionQualifier.Generator { Source: Expr.Variable input, GeneratorLine: > 0 } generator]
                })
                return null;

            var captures = new List<Pattern.Variable>();
            if (generator.Pattern is Pattern.Variable variable && variable.Name != VariableScopeNames.Wildcard
                && element is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable parameter, ..] } map
                && parameter.Name == variable.Name && map.Arguments.Count <= 2 && !generator.Strict)
            {
                if (map.Arguments.Count == 2)
                {
                    if (map.Arguments[1] is not Expr.Variable capture || capture.Name == variable.Name
                        || capture.Name == VariableScopeNames.Wildcard)
                        return null;

                    captures.Add(new(capture.Name));
                }
            }
            else if (!generator.Strict || generator.Pattern is not Pattern.Tuple tuple || element is not Expr.Variable field
                || tuple.Items.OfType<Pattern.Variable>().Count(v => v.Name == field.Name && v.Name != VariableScopeNames.Wildcard) != 1
                || !IsRecursiveListPattern(tuple))
                return null;

            string name = MappingName(
                function.Name,
                function.Arity,
                ordinals[query],
                ssa++
            );
            int arity = 1 + captures.Count;
            if (declared.Contains((name, arity)))
                return null;

            var at = new BeamSourceLocation(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
            var parent = owners[query];
            bool proper = ProperPrefixSource(parent, input.Name, query);
            var helper = BuildRecursiveMapping(
                name,
                generator.Pattern,
                element,
                captures,
                properInput: proper,
                strictGeneratorLocation: generator.Strict ? at : null
            ) with
            {
                IsRecursiveListMapper = true,
                IsStrictRecursiveListMapper = generator.Strict,
                HasProperListResult = !proper,
                RecursiveGenerator = query
            };
            helpers.Add(query, (helper, at));
            replacements.Add(
                query,
                new Expr.Call(null, name, [input, .. captures.Select(v => new Expr.Variable(v.Name))])
                {
                    SourceLine = at.Line,
                    PreprocessorFile = at.File
                }
            );
        }

        int failure = 0;
        foreach (var closure in callbacks)
        {
            int ordinal = ordinals[closure];
            string name = LinearClosureName(function, ssa++);
            linearClosureNames[(function.Name, function.Arity, ordinal)] = name;
            coreDefinitionOrdinals[name] = ordinal;
            if (!HasUnconditionalExit(closure))
                recursiveClosureFailureOrdinals[(function.Name, function.Arity, ordinal)] = failure++;

            replacements.Add(closure, closure with { CoreOrdinal = ordinal });
        }

        foreach (var (helper, _) in helpers.Values)
            declared.Add((helper.Name, helper.Arity));

        var key = (function.Name, function.Arity);
        recursiveDefinitionOrder.Add(
            key,
            core.Select(node =>
            helpers.TryGetValue(node, out var mapping) ? (mapping.Function.Name, (int?)mapping.Function.Arity)
                : (linearClosureNames[(function.Name, function.Arity, ordinals[node])], (int?)null)).ToArray()
        );
        hasMixedRecursiveDefinitions = true;
        var rewritten = function with
        {
            Clauses = function.Clauses.Select(row => row with
            {
                Body = BeamTargetedInlining.Rewrite(row.Body, e => e, rewriteScope: e => replacements.GetValueOrDefault(e))
            }).ToArray()
        };

        return (rewritten, generators.Select(query => helpers[query]).ToArray());

        bool ProperPrefixSource(Clause row, string name, Expr.ListComprehension query)
        {
            if (row.Body is not Expr.Sequence sequence)
                return false;

            foreach (var item in sequence.Items)
            {
                if (ReferenceEquals(item, query) || item is Expr.Match candidate && ReferenceEquals(candidate.Value, query))
                    break;

                if (item is Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.ListComprehension earlier }
                    && bound.Name == name && helpers.ContainsKey(earlier))
                    return true;

                if (item is Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable first, _] },
                        Value: Expr.Call { DynamicRemote: false, Function: ListModuleNames.MapFoldLeft, Arguments.Count: 3 } fold
                    } && first.Name == name && (fold.Module == ListModuleNames.Module
                        || fold.Module is null && !localFunctions.ContainsKey((fold.Function, 3))
                        && ResolveExternalModule(fold.Function, 3) == ListModuleNames.Module))
                    return true;
            }

            return false;
        }
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitLinearCallback(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !(owner.layoutProbeSource ?? owner).UsesAutomaticCoreInlining || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable parameter],
                    Body: Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses.Count: > 1 } callback, ..] } call
                }] && !IsWildcard(parameter) && HasClosureInputs(callback, [parameter]) && TryResolveOrdinaryCallTarget(call, out _)
                && callback.Clauses.Any(arm => arm.Patterns.Any(p => p is Erlang.Pattern.Tuple or AliasPattern)))
            {
                // No live value crosses a call. Reserve x1 for the input
                // when making a unary callback or for a pending accumulator.
                if (call.Arguments is [_, Expr.Variable list] && list.Name == parameter.Name)
                {
                    owner.EmitClosureAllocation(0, 1, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    EmitGeneralClosure(callback, heapChecked: true);
                    EmitPreparedTail(call, location);

                    return true;
                }

                if (call.Arguments is [_, var seed, Expr.Variable input] && input.Name == parameter.Name
                    && TryFoldSourceConstant(seed, out var value))
                {
                    owner.EmitClosureAllocation(0, 1, 1);
                    EmitGeneralClosure(callback, heapChecked: true, destination: 1);
                    EmitAccumulatorInputs(value);
                    EmitPreparedTail(call, location);

                    return true;
                }
            }

            if (ReadCallbackPipeline(function) is not { } flow)
                return false;

            var saved = variables;
            try
            {
                variables = new Dictionary<string, int>();
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
                owner.EmitClosureHeap(0, 2, 1);
                SaveOutgoingX(1, 0);
                EmitGeneralClosure(flow.Map, heapChecked: true, destination: 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var at = EmitBranchCall(flow.MapCall, location);
                owner.EmitClosureAllocation(1, 1, 1);
                variables[flow.Capture.Name] = 0;
                EmitGeneralClosure(flow.Fold, heapChecked: true, destination: 1);
                EmitAccumulatorInputs(flow.Initial);
                EmitFrameInitialization(0, 1);
                at = EmitBranchCall(flow.FoldCall, at);

                // mapfoldl returns {Mapped, Acc}. The first mapping needs
                // Acc twice. Keep its second use in x1, away from saved Mapped.
                SaveRequestField(0, 0, 0);
                owner.EmitTuplePart(0, 1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                at = EmitBranchCall(flow.First, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 0);
                at = EmitBranchCall(flow.Second, at);
                EmitProtectedProjectionTail(flow.Project, 0, at);

                return true;
            }
            finally
            {
                variables = saved;
            }

            void EmitAccumulatorInputs(Term initial)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitConstant(initial, 1);
            }
        }

        private sealed record CallbackPipeline(
            Erlang.Pattern.Variable Capture,
            Expr.Call MapCall,
            Expr.Fun Map,
            Expr.Call FoldCall,
            Expr.Fun Fold,
            Term Initial,
            Expr.Call First,
            Expr.Call Second,
            Expr.Call Project
        );

        private CallbackPipeline? ReadCallbackPipeline(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable parameter],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable mapped,
                            Value: Expr.Call { Arguments: [Expr.Fun { SelfName: null } a, Expr.Variable source] } map
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable rows, Erlang.Pattern.Variable acc] },
                            Value: Expr.Call
                            {
                                Function: ListModuleNames.MapFoldLeft,
                                Arguments: [Expr.Fun { SelfName: null } b, var initial, Expr.Variable list]
                            } fold
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable firstResult, Value: Expr.Call first },
                        Expr.Match { Pattern: Erlang.Pattern.Variable secondResult, Value: Expr.Call second },
                        Expr.Call project]
                    }
                }]
                || !DistinctBindings(
                    input,
                    parameter,
                    mapped,
                    rows,
                    acc,
                    firstResult,
                    secondResult
                )
                || source.Name != input.Name || list.Name != mapped.Name
                || !HasClosureInputs(a, [input, parameter]) || !HasClosureInputs(b, [input, parameter, mapped], parameter)
                || !TryResolveOrdinaryCallTarget(map, out _) || !TryResolveOrdinaryCallTarget(fold, out var module)
                || module != ListModuleNames.Module || !TryFoldSourceConstant(initial, out var seed)
                || !MatchesVariables(first.Arguments, acc, acc) || !MatchesVariables(second.Arguments, rows, firstResult)
                || !MatchesVariables(project.Arguments, secondResult)
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryResolveOrdinaryCallTarget(project, out var target) || target is not null)
                return null;

            return new(
                parameter,
                map,
                a,
                fold,
                b,
                seed,
                first,
                second,
                project
            );
        }
    }
}
