using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private readonly Dictionary<(string Name, int Arity), (string Name, int? Arity)[]> recursiveDefinitionOrder = [];
    private bool hasMixedRecursiveDefinitions;

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractNestedIdentityMappings(FunctionDefinition function, BeamSourceLocation fallback, HashSet<(string Name, int Arity)> declared)
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || function.IsInlineFailure
            || function.Clauses is not [{ Body: Expr.ListComprehension { Items: [Expr.ListComprehension] } root } clause]
            || !HasUnconditionalParameters(clause))
        {
            return null;
        }

        // Core allocates the generator names outside-in. Emit the nested
        // expression as a separate mapper before registering its caller.
        var helpers = new List<(FunctionDefinition Function, BeamSourceLocation Location)>();
        var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        if (Lower(root, null, 0) is not { } call)
        {
            return null;
        }

        foreach (var (helper, _) in helpers)
        {
            declared.Add((helper.Name, helper.Arity));
        }
        recursiveDefinitionOrder.Add((function.Name, function.Arity), helpers.Select(p => (p.Function.Name, (int?)p.Function.Arity)).ToArray());

        return (function with { Clauses = [clause with { Body = call }] }, helpers);

        Expr.Call? Lower(Expr.ListComprehension query, string? parent, int depth)
        {
            if (query is not
                {
                    Items: [var body],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false, Pattern: Pattern.Variable item, Source: Expr.Variable input
                    } generator]
                } || item.Name == VariableScopeNames.Wildcard || input.Name == VariableScopeNames.Wildcard
                || (parent is null ? !parameters.Contains(input.Name) : parent != input.Name))
            {
                return null;
            }
            string name = MappingName(
                function.Name,
                function.Arity,
                depth,
                depth
            );
            if (declared.Contains((name, 1)))
            {
                return null;
            }
            int line = generator.GeneratorLine != 0 ? generator.GeneratorLine
                : query.PreprocessorLine != 0 ? query.PreprocessorLine : query.Source?.Line ?? fallback.Line;
            var at = new BeamSourceLocation(generator.GeneratorFile ?? query.PreprocessorFile ?? fallback.File, line);
            // These mapper epilogues reuse the generator location on failure.
            // Leave a distinct source location to the general lowering.
            if (generator.InputLine != 0 && (generator.InputLine != line || (generator.InputFile ?? at.File) != at.File))
            {
                return null;
            }
            FunctionDefinition helper;
            if (body is Expr.Variable result && result.Name == item.Name)
            {
                // Even a guarded is_list/1 accepts an improper cons. Retain
                // the generated error arm at every level of the traversal.
                helper = BuildRecursiveMapping(
                    name,
                    item,
                    body,
                    []
                ) with
                {
                    IsRecursiveListMapper = true,
                    HasProperListResult = true,
                    RecursiveGenerator = query
                };
            }
            else if (body is Expr.ListComprehension nested && Lower(nested, item.Name, depth + 1) is { } project)
            {
                var mapping = query with { Items = [project] };
                helper = new(name, 1, [new([new Pattern.Variable(input.Name)], null, mapping)])
                {
                    IsClosedListMapper = true,
                    HasNilTerminatedMapperResult = true
                };
            }
            else
            {
                return null;
            }
            helpers.Add((helper, at));

            return new Expr.Call(null, name, [input]) { SourceLine = line, PreprocessorFile = at.File };
        }
    }

    // v3_core creates the letrec before translating the result expression.
    // Number from the outside in, then register the completed children first.
    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractNestedListCalls(
            FunctionDefinition function,
            BeamSourceLocation fallback,
            HashSet<(string Name, int Arity)> declared,
            IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
        )
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || automaticCoreInlining || UsesSourceInlining
            || function.IsInlineFailure || function.Clauses is not [var clause]
            || IsDeclaredNative((function.Name, function.Arity)))
        {
            return null;
        }

        var definitions = LocalFunctionEntries.Walk(clause.Body).Where(expression =>
            expression is Expr.Fun or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension).ToArray();
        if (definitions is not [Expr.ListComprehension root, Expr.ListComprehension, ..])
        {
            return null;
        }

        var helpers = new List<(FunctionDefinition Function, BeamSourceLocation Location)>();
        if (Lower(root, null, 0) is not { } replacement || helpers.Count != definitions.Length)
        {
            return null;
        }

        int replaced = 0;
        var body = BeamTargetedInlining.Rewrite(
            clause.Body,
            expression => expression,
            rewriteScope: expression =>
            {
                if (!ReferenceEquals(expression, root))
                {
                    return null;
                }

                replaced++;

                return replacement;
            }
        );
        if (replaced != 1)
        {
            return null;
        }

        foreach (var (helper, _) in helpers)
        {
            declared.Add((helper.Name, helper.Arity));
        }
        recursiveDefinitionOrder.Add((function.Name, function.Arity), helpers.Select(p => (p.Function.Name, (int?)p.Function.Arity)).ToArray());

        return (function with { Clauses = [clause with { Body = body }] }, helpers);

        Expr.Call? Lower(Expr.ListComprehension query, string? parent, int depth)
        {
            if (query is not
                {
                    Items: [var value],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false, Pattern: Pattern.Variable item, Source: var source
                    } generator]
                }
                || item.Name == VariableScopeNames.Wildcard
                || parent is not null && (source is not Expr.Variable input || input.Name != parent)
                || parent is null && source is not (Expr.Variable or Expr.Call { DynamicRemote: false }))
            {
                return null;
            }

            string name = MappingName(
                function.Name,
                function.Arity,
                depth,
                depth
            );
            if (declared.Contains((name, 1)) || Map(value) is not { } mapped)
            {
                return null;
            }

            int line = generator.GeneratorLine != 0 ? generator.GeneratorLine
                : query.PreprocessorLine != 0 ? query.PreprocessorLine : query.Source?.Line ?? fallback.Line;
            var at = new BeamSourceLocation(generator.GeneratorFile ?? query.PreprocessorFile ?? fallback.File, line);
            var helper = BuildRecursiveMapping(
                name,
                item,
                mapped,
                [],
                invalidSourceLocation: generator.InputLine == 0 ? null
                    : new BeamSourceLocation(generator.InputFile ?? at.File, generator.InputLine)
            ) with
            {
                IsRecursiveListMapper = true,
                HasProperListResult = true,
                RecursiveGenerator = query with { Items = [mapped] }
            };
            helpers.Add((helper, at));

            return new Expr.Call(null, name, [source]) { SourceLine = line, PreprocessorFile = at.File };

            // The mapping depends only on the current cell. Leave captures,
            // dynamic calls and other lexical environments to the general planner.
            Expr? Map(Expr expression) => expression switch
            {
                Expr.Variable variable when variable.Name == item.Name => variable,
                Expr.ListComprehension nested => Lower(nested, item.Name, depth + 1),
                Expr.Call { Module: null, DynamicRemote: false, Arguments: [var argument] } call
                    when localFunctions.ContainsKey((call.Function, 1)) && Map(argument) is { } operand =>
                    call with { Arguments = [operand] },
                _ => null
            };
        }
    }

    private sealed record SingletonTraversal(
        FunctionDefinition Owner,
        string Outer,
        string Inner,
        Expr.Call Produce,
        Atom Member,
        Expr.Call Read,
        Expr.Fun Predicate,
        string Capture,
        Expr.Call Consume
    );

    private readonly Dictionary<(string, int), SingletonTraversal> singletonTraversals = [];

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractSingletonTraversals(FunctionDefinition function, BeamSourceLocation fallback, HashSet<(string Name, int Arity)> declared)
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || automaticCoreInlining || function.IsInlineFailure
            || IsDeclaredNative((function.Name, function.Arity)) || function.Clauses.Count == 0
            || function.Clauses.Any(c => c.Guard is not null)
            || !HasUnconditionalParameters(function.Clauses[^1]))
        {
            return null;
        }

        var last = function.Clauses[^1];
        var definitions = LocalFunctionEntries.Walk(last.Body)
            .Where(node => node is Expr.ListComprehension or Expr.Fun or Expr.MapComprehension or Expr.BinaryComprehension).ToArray();
        if (definitions is not [Expr.ListComprehension
            {
                Items: [Expr.Tuple { Items: [Expr.Variable value, Expr.Variable selected] } output],
                Qualifiers: [
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Tuple { Items: [Pattern.Variable module, Pattern.Variable environment] } outerPair,
                    Source: Expr.Variable source
                } outer,
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.List { Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Tail: Pattern.Variable rest } split,
                    Source: Expr.List
                    {
                        Tail: null, Items: [Expr.Call
                        {
                            DynamicRemote: true,
                            Arguments: [Expr.Variable receiver, Expr.Literal { Value: Atom member }, Expr.List { Items.Count: 0, Tail: null }]
                        } produce]
                    }
                },
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable items] } innerPair,
                    Source: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable parameter, Expr.Variable arg] } read
                } inner,
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Variable predicateName,
                    Source: Expr.List { Tail: null, Items: [Expr.Fun { SelfName: null, Clauses: [{ Patterns: [Pattern.Variable], Guard: null }] } predicate] }
                },
                    ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: AliasPattern alias,
                    Source: Expr.List
                    {
                        Tail: null, Items: [Expr.Call
                        {
                            Module: not null, DynamicRemote: false,
                            Arguments: [Expr.Variable callback, Expr.Variable collection]
                        } consume]
                    }
                }]
            } query, Expr.Fun lambda]
            || !ReferenceEquals(lambda, predicate) || receiver.Name != module.Name || arg.Name != rest.Name
            || value.Name != key.Name || collection.Name != items.Name || callback.Name != predicateName.Name
            || !GeneralEmitter.ReadSingletonAlias(alias, selected.Name)
            || ClosureCaptures.ReadListComprehensionBindings(last, query) is not { } visible
            || !visible.Contains(source.Name) || !visible.Contains(parameter.Name))
        {
            return null;
        }

        string[] bindings = [module.Name, environment.Name, rest.Name, key.Name, items.Name, predicateName.Name, selected.Name];
        if (bindings.Distinct(StringComparer.Ordinal).Count() != bindings.Length
            || bindings.Any(name => name == VariableScopeNames.Wildcard || visible.Contains(name)))
        {
            return null;
        }
        var scope = visible.Concat(bindings.Take(5)).ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
        var captures = ClosureCaptures.Capture(predicate, scope);
        if (captures.Count != 1 || !captures.ContainsKey(environment.Name))
        {
            return null;
        }

        // Source order numbers the fun before the generator letrecs.
        // Core folds singleton generators into cases after numbering.
        // SSA visits the default continuation before the constructor rows.
        var helpers = new List<(FunctionDefinition Function, BeamSourceLocation Location)>();
        var replacements = new Dictionary<Expr, Expr>(ReferenceEqualityComparer.Instance);
        var order = new List<(string Name, int? Arity)>();
        var failures = new List<(int Core, int Ssa)>();
        int core = 0;
        int ssa = 2;
        var columns = new List<(Pattern Shape, int Start, int Count)>();
        foreach (var clause in function.Clauses.SkipLast(1))
        {
            int start = order.Count;
            var nodes = OrderedLocalDefinitions(clause.Body, ListComprehensionOrder.Core).ToArray();
            if (nodes.Length != LocalFunctionEntries.Walk(clause.Body).Count(node => node is Expr.ListComprehension or Expr.Fun
                or Expr.BinaryComprehension or Expr.MapComprehension))
            {
                return null;
            }
            foreach (var node in nodes)
            {
                if (node is Expr.Fun { SelfName: null } sibling)
                {
                    if (!HasUnconditionalExit(sibling))
                    {
                        failures.Add((core, ssa++));
                    }
                    replacements.Add(node, sibling with { CoreOrdinal = core });
                    order.Add((AnonymousClosureName(function, core++), null));
                    continue;
                }
                if (node is not Expr.ListComprehension
                    {
                        Items: [var mapped],
                        Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Source: Expr.Variable input } generator]
                    } simple || ClosureCaptures.ReadListComprehensionBindings(clause, simple) is not { } bound
                    || !bound.Contains(input.Name))
                {
                    return null;
                }
                Pattern.Variable[] free;
                if (generator.Pattern is Pattern.Variable element && mapped is Expr.Call
                    { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable item, Expr.Variable saved] }
                    && element.Name == item.Name && saved.Name != element.Name && bound.Contains(saved.Name))
                {
                    free = [new Pattern.Variable(saved.Name)];
                }
                else if (generator.Pattern is Pattern.Tuple tuple && tuple.Items.All(p => p is Pattern.Variable)
                    && mapped is Expr.Variable projected && tuple.Items.OfType<Pattern.Variable>().Any(v => v.Name == projected.Name)
                    && IsRecursiveListPattern(tuple))
                {
                    free = [];
                }
                else
                {
                    return null;
                }

                string name = Name(core++, ssa++);
                var location = Site(generator);
                var helper = BuildRecursiveMapping(
                    name,
                    generator.Pattern,
                    mapped,
                    free,
                    invalidSourceLocation: location
                ) with
                { IsRecursiveListMapper = true, RecursiveGenerator = simple, HasProperListResult = true };
                helpers.Add((helper, location));
                order.Add((name, helper.Arity));
                replacements.Add(
                    node,
                    new Expr.Call(null, name, [input, .. free.Select(v => new Expr.Variable(v.Name))])
                    {
                        SourceLine = location.Line,
                        PreprocessorFile = location.File
                    }
                );
            }
            var columnShape = clause.Patterns[0] switch
            {
                AliasPattern { Left: Pattern.Variable, Right: var rightShape } => rightShape,
                AliasPattern { Left: var leftShape, Right: Pattern.Variable } => leftShape,
                var direct => direct
            };
            columns.Add((columnShape, start, order.Count - start));
        }

        // beam_core_to_ssa numbers lambdas in source order. The literal
        // column is lowered before cons rows, so its generated definitions
        // are visited last when draining the reversed definition list.
        if (columns.Count > 1 && columns.All(column => column.Shape is Pattern.List or Pattern.Literal))
        {
            order = columns.OrderByDescending(column => column.Shape is Pattern.Literal)
                .SelectMany(column => order.GetRange(column.Start, column.Count)).ToList();
        }

        string outerName = Name(core + 1, 0);
        string innerName = Name(core + 3, 1);
        var first = Site(outer);
        var second = Site(inner);
        var carried = new Pattern.Variable(parameter.Name);
        var remainder = new Pattern.Variable("@BeamOuterListRemainder");
        var outerLoop = BuildRecursiveMapping(
            outerName,
            outerPair,
            output,
            [carried],
            invalidSourceLocation: first
        );
        var innerLoop = BuildRecursiveMapping(
            innerName,
            innerPair,
            output,
            [carried, remainder, environment],
            invalidSourceLocation: second
        );
        var outerRows = outerLoop.Clauses.ToArray();
        var innerRows = innerLoop.Clauses.ToArray();
        var recursive = (Expr.List)outerRows[0].Body;
        var recur = (Expr.Call)recursive.Tail!;
        var enter = new Expr.Call(null, innerName, [read, parameter, recur.Arguments[0], new Expr.Variable(environment.Name)]);
        var skip = new Pattern.Variable(VariableScopeNames.Wildcard);
        outerRows[0] = outerRows[0] with { Body = new Expr.Case(produce, [new([split], null, enter), new([skip], null, recur)]) };
        var emit = (Expr.List)innerRows[0].Body;
        var test = consume with { Arguments = [predicate with { CoreOrdinal = core }, collection] };
        innerRows[0] = innerRows[0] with { Body = new Expr.Case(test, [new([alias], null, emit), new([skip], null, emit.Tail!)]) };
        innerRows[^2] = innerRows[^2] with
        {
            Patterns = [innerRows[^2].Patterns[0], carried, remainder, skip],
            Body = new Expr.Call(null, outerName, [new Expr.Variable(remainder.Name), parameter])
        };
        helpers.Add((innerLoop with { Clauses = innerRows }, second));
        helpers.Add((outerLoop with { Clauses = outerRows }, first));
        if (helpers.Any(h => declared.Contains((h.Function.Name, h.Function.Arity))))
        {
            return null;
        }

        replacements.Add(query, new Expr.Call(null, outerName, [source, parameter])
        {
            SourceLine = first.Line,
            PreprocessorFile = first.File
        });
        var plan = new SingletonTraversal(
            function,
            outerName,
            innerName,
            produce,
            member,
            read,
            predicate with { CoreOrdinal = core },
            environment.Name,
            consume
        );
        foreach (var (helper, _) in helpers)
        {
            declared.Add((helper.Name, helper.Arity));
        }
        singletonTraversals.Add((outerName, outerLoop.Arity), plan);
        singletonTraversals.Add((innerName, innerLoop.Arity), plan);
        order.Add((AnonymousClosureName(function, core), null));
        order.Add((innerName, innerLoop.Arity));
        order.Add((outerName, outerLoop.Arity));
        recursiveDefinitionOrder.Add((function.Name, function.Arity), order.ToArray());
        hasMixedRecursiveDefinitions = true;
        foreach (var failure in failures)
        {
            recursiveClosureFailureOrdinals.Add((function.Name, function.Arity, failure.Core), failure.Ssa);
        }
        var parent = function with
        {
            Clauses = function.Clauses.Select(row => row with
            {
                Body = BeamTargetedInlining.Rewrite(
                    row.Body,
                    expression => expression,
                    rewriteScope: expression => replacements.GetValueOrDefault(expression)
                )
            }).ToArray()
        };

        return (parent, helpers);

        string Name(int ordinal, int position) => MappingName(
            function.Name,
            function.Arity,
            ordinal,
            position
        );

        BeamSourceLocation Site(ComprehensionQualifier.Generator generator) =>
            new(generator.GeneratorFile ?? fallback.File, generator.GeneratorLine == 0 ? fallback.Line : generator.GeneratorLine);
    }

    private const string PairedListAppendTail = "$list_generator_append_tail";
    private readonly Dictionary<(string Name, int Arity, int CoreOrdinal), int> recursiveClosureFailureOrdinals = [];

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)? ExtractRecursiveListComprehensions(
        FunctionDefinition function,
        BeamSourceLocation location,
        HashSet<(string Name, int Arity)> declared,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
    )
    {
        if (ExtractSingletonTraversals(function, location, declared) is { } traversals)
        {
            return traversals;
        }

        if (GeneralEmitter.ExtractMappedEffects(
            this,
            function,
            location,
            declared,
            localFunctions
        ) is { } mappedEffect)
        {
            return mappedEffect;
        }

        if (ExtractNestedMapRows(function, location, declared) is { } nestedRows)
        {
            return nestedRows;
        }

        if (ExtractMappedField(function, location, declared) is { } mappedField)
        {
            return mappedField;
        }

        if (ExtractNestedIdentityMappings(function, location, declared) is { } nestedIdentities)
        {
            return nestedIdentities;
        }

        if (ExtractNestedListCalls(
            function,
            location,
            declared,
            localFunctions
        ) is { } nestedCalls)
        {
            return nestedCalls;
        }

        if (ExtractCallbackGenerators(function, location, declared) is { } nestedCallbacks)
        {
            return nestedCallbacks;
        }

        if (ExtractImmediateCatchMappings(function, location, declared) is { } immediate)
        {
            return immediate;
        }

        if (ExtractLinearMappingGroup(
            function,
            location,
            declared,
            localFunctions
        ) is { } linearGroup)
        {
            return linearGroup;
        }

        if (ExtractTaggedReverseProjection(function, location, declared) is { } taggedProjection)
        {
            return taggedProjection;
        }

        if (ExtractProtectedProjection(function, location, declared) is { } protectedProjection)
        {
            return protectedProjection;
        }

        if (ExtractLookupProjection(function, location, declared) is { } lookupProjection)
        {
            return lookupProjection;
        }

        if (ExtractKeyedRows(function, location, declared) is { } keyed)
        {
            return keyed;
        }

        if (ExtractDelayedGenerators(
            function,
            location,
            declared,
            localFunctions
        ) is { } delayed)
        {
            return delayed;
        }

        var expressions = function.Clauses.SelectMany(clause => LocalFunctionEntries.Walk(clause.Body)).ToArray();
        var comprehensions = expressions.OfType<Expr.ListComprehension>().ToArray();
        var anonymous = expressions.OfType<Expr.Fun>().ToArray();
        var mapSibling = expressions.OfType<Expr.MapComprehension>().FirstOrDefault();
        var mapOrdinals = mapSibling is null ? null : ReadMapListDefinitionOrdinals(
            function,
            expressions,
            comprehensions,
            mapSibling
        );
        if (comprehensions.Length == 0 || anonymous.Any(fun => fun.SelfName is not null)
            || mapSibling is not null && mapOrdinals is null
            || expressions.Any(expression => expression is Expr.BinaryComprehension)
            || ReadListMappingPlan(function.Clauses) is not null
            || ReadTupleMappingCase(function) is not null
            || ReadDiscardedListCalls(function, localFunctions) is not null
            || ReadPageComprehension(function, localFunctions) is not null
            || ReadCapturedTableList(function, localFunctions) is not null)
        {
            return null;
        }

        var nestedClosureMapping = comprehensions is [var nestedComprehension] && anonymous.Length != 0
            ? ReadDirectClosureListMapping(
                function,
                anonymous,
                nestedComprehension,
                localFunctions
            )
            : null;
        // v3_core assigns the letrec identity inside the fun before
        // the enclosing closure. Keep each generator in its own clause
        // environment when lifting the helper under the enclosing MFA.
        var owners = new Dictionary<Expr.ListComprehension, Expr.Fun>(ReferenceEqualityComparer.Instance);
        if (nestedClosureMapping is { } direct)
        {
            owners.Add(comprehensions[0], direct.Closure);
        }
        else if (anonymous is [var mapper] && comprehensions.Length > 1 && !ModuleOptimizationDisabled
            && SsaTypeInferenceEnabled && !automaticCoreInlining && !UsesSourceInlining
            && function.Clauses is [{ Guard: null, Body: Expr.Sequence sequence } entry]
            && HasUnconditionalParameters(entry)
            && sequence.Items.Any(statement => statement is Expr.Match { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard }, Value: var rhs }
                && ReferenceEquals(rhs, mapper))
            && mapper is
            {
                SelfName: null, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Variable source],
                        Body: Expr.Call
                        {
                            DynamicRemote: false, Arguments: [Expr.ListComprehension
                            {
                                Items: [Expr.Tuple output],
                                Qualifiers: [ComprehensionQualifier.Generator
                                {
                                    Strict: false,
                                    Pattern: Pattern.Tuple fields, Source: Expr.Variable list
                                }]
                            } nested]
                        }
                    }]
            }
            && source.Name == list.Name && source.Name != VariableScopeNames.Wildcard
            && fields.Items.All(field => field is Pattern.Variable) && IsRecursiveListPattern(fields)
            && output.Items.All(item => item is Expr.Variable read && fields.Items.OfType<Pattern.Variable>()
                .Any(field => field.Name == read.Name && read.Name != VariableScopeNames.Wildcard)))
        {
            owners.Add(nested, mapper);
        }

        else if (anonymous.Length != 0 && anonymous.Length == comprehensions.Length && !ModuleOptimizationDisabled
            && SsaTypeInferenceEnabled && !automaticCoreInlining && !UsesSourceInlining
            && anonymous.All(IsTotalAnonymousClosure))
        {
            foreach (var closure in anonymous)
            {
                var generators = OrderedLocalDefinitions(closure.Clauses, ListComprehensionOrder.Core).ToArray();
                if (generators is not [Expr.ListComprehension
                    {
                        Items: [Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input] } map],
                        Qualifiers: [ComprehensionQualifier.Generator
                        {
                            Strict: false,
                            Pattern: Pattern.Tuple tuple,
                            Source: Expr.Variable
                        }]
                    } query] || !IsRecursiveListPattern(tuple)
                    || !tuple.Items.OfType<Pattern.Variable>().Any(field => field.Name == input.Name)
                    || !localFunctions.ContainsKey((map.Function, 1)) || !owners.TryAdd(query, closure))
                {
                    // Sibling callbacks and comprehensions belong to the existing
                    // outer plan. Never abandon it on a failed nested proof.
                    owners.Clear();
                    break;
                }
            }
        }

        Expr[] core = comprehensions;
        var ssa = comprehensions;
        var helperOrdinals = Enumerable.Range(mapOrdinals?.Ssa ?? 0, comprehensions.Length).ToArray();
        var failureOrdinals = new Dictionary<Expr.Fun, int>(ReferenceEqualityComparer.Instance);
        Expr[] definitions = comprehensions;
        bool independent = comprehensions.Length > 1 || anonymous.Length != 0;
        bool allowStrict = !independent || function.Clauses.Count == 1 && anonymous.Length == 0;
        bool separatedTupleDefinitions = anonymous.Length != 0 && HasSeparatedTupleOwnerDefinitions(function.Clauses);
        bool orderedTupleDefinitions = false;
        bool nestedCaseSiblings = anonymous.Length == 0 && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && HasBooleanCaseNestedListSiblings(function, comprehensions);
        bool nestedSiblings = nestedCaseSiblings || anonymous.Length == 0 && SsaTypeInferenceEnabled
            && !ModuleOptimizationDisabled && HasSequentialNestedListGenerators(function, comprehensions);
        var pairedAppend = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && comprehensions.Length == 2
            && anonymous.Length == 0 && function.Clauses is [{ Guard: null } appendClause]
            && HasUnconditionalParameters(appendClause)
            ? ReadPairedListAppend(expressions, appendClause)
            : null;
        var ownedAppend = anonymous is [var sibling] && comprehensions is [var appended]
            && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            ? ReadSiblingClosureAppend(
                function,
                sibling,
                appended,
                localFunctions
            )
            : null;
        if (ownedAppend is not null)
        {
            // The closure is installed before evaluating the final call. The
            // append tail contains no definitions and the generator owns the first letrec.
            core = [anonymous[0], comprehensions[0]];
            ssa = comprehensions;
            definitions = core;
        }
        else if (pairedAppend is { } pair)
        {
            // v3_core evaluates and numbers the right-hand comprehension before
            // lowering the left-hand generator with that list as its tail.
            core = [pair.Right, pair.Left];
            ssa = [pair.Right, pair.Left];
            definitions = core;
        }
        else if (independent)
        {
            // v3_core:expr and beam_core_to_ssa:try_cg can introduce
            // local definitions within a protected region. A region that
            // owns none and has no after clause cannot reorder its siblings.
            bool hasProtectedRegion = false;
            foreach (var candidateExpression in LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk))
            {
                if (candidateExpression is Expr.Receive or Expr.Maybe or Expr.BinaryComprehension or Expr.MapComprehension)
                {
                    return null;
                }

                if (candidateExpression is Expr.Try attempt)
                {
                    if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || attempt.After is not null
                        || LocalFunctionEntries.Walk(attempt).Any(child => child is Expr.Fun or Expr.ListComprehension))
                    {
                        return null;
                    }

                    hasProtectedRegion = true;
                }
            }

            core = WithNestedList(OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Core)).ToArray();
            var tupleCase = anonymous.Length == 0 && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                ? ReadLiteralTupleComprehensionCase(function.Clauses) : null;
            var constructorOrder = tupleCase is null && SsaTypeInferenceEnabled
                && !ModuleOptimizationDisabled
                && !OrderComprehensionClauses(function.Clauses, ListComprehensionOrder.Ssa).Any()
                    ? ReadConstructorColumnComprehensionOrder(function.Clauses) : null;
            var ssaDefinitions = Ordered(ListComprehensionOrder.Ssa).ToArray();
            definitions = Ordered(ListComprehensionOrder.Definition).ToArray();

            // If a single sequence contains every definition, dispatch
            // outside it cannot interleave them. Verify identity as well as
            // cardinality before reusing its Core and SSA traversal.
            if (hasProtectedRegion && owners.Count == 0 && core.Length == comprehensions.Length + anonymous.Length
                && (ssaDefinitions.Length != core.Length || definitions.Length != core.Length))
            {
                foreach (var definitionSequence in expressions.OfType<Expr.Sequence>())
                {
                    if (!OrderedLocalDefinitions(definitionSequence, ListComprehensionOrder.Core)
                        .SequenceEqual(core, ReferenceEqualityComparer.Instance))
                    {
                        continue;
                    }

                    var localSsa = OrderedLocalDefinitions(definitionSequence, ListComprehensionOrder.Ssa).ToArray();
                    var localDefinitions = OrderedLocalDefinitions(definitionSequence, ListComprehensionOrder.Definition).ToArray();
                    if (localSsa.Length == core.Length && localDefinitions.Length == core.Length
                        && core.ToHashSet(ReferenceEqualityComparer.Instance).SetEquals(localSsa)
                        && core.ToHashSet(ReferenceEqualityComparer.Instance).SetEquals(localDefinitions))
                    {
                        ssaDefinitions = localSsa;
                        definitions = localDefinitions;
                        break;
                    }
                }
            }

            // Constructor reordering cannot interleave definitions from source clauses that have none.
            if (comprehensions is [{ Qualifiers: [ComprehensionQualifier.Zip] } zip]
                && ssaDefinitions.Length != core.Length && function.Clauses.Count > 1)
            {
                var owningClause = function.Clauses.First(clause =>
                    LocalFunctionEntries.Walk(clause.Body).Any(expression => ReferenceEquals(expression, zip)));
                if (OrderedLocalDefinitions(owningClause.Body, ListComprehensionOrder.Core).Count() == core.Length)
                {
                    ssaDefinitions = OrderedLocalDefinitions(owningClause.Body, ListComprehensionOrder.Ssa).ToArray();
                    definitions = OrderedLocalDefinitions(owningClause.Body, ListComprehensionOrder.Definition).ToArray();
                }
            }
            if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                && core.Length == comprehensions.Length + anonymous.Length
                && (ssaDefinitions.Length != core.Length || definitions.Length != core.Length)
                && (anonymous.Length == 0 || separatedTupleDefinitions || HasSingleComprehensionClosureClause()
                    || HasSeparatedClauseComprehensionBindings())
                && CanExpandComprehensionHead(function.Clauses))
            {
                IReadOnlySet<string> emptyScope = new HashSet<string>(StringComparer.Ordinal);
                ssaDefinitions = OrderedLocalDefinitions(
                    function.Clauses,
                    ListComprehensionOrder.Ssa,
                    emptyScope,
                    functionHead: true
                ).ToArray();
                definitions = OrderedLocalDefinitions(
                    function.Clauses,
                    ListComprehensionOrder.Definition,
                    emptyScope,
                    functionHead: true
                ).ToArray();
                orderedTupleDefinitions = separatedTupleDefinitions && ssaDefinitions.Length == core.Length
                    && definitions.Length == core.Length;
            }

            ssa = ssaDefinitions.OfType<Expr.ListComprehension>().ToArray();
            int ssaCounter = 0;
            var positions = new List<int>(ssa.Length);
            foreach (Expr definition in ssaDefinitions)
            {
                if (definition is Expr.ListComprehension)
                {
                    positions.Add(ssaCounter);
                    ssaCounter += DefinitionWidth(definition);
                }
                else if (definition is Expr.Fun closure
                    && !closure.Clauses.Any(clause => clause.Guard is null && HasUnconditionalParameters(clause)))
                {
                    // beam_core_to_ssa gives a nonexhaustive fun's match_fail
                    // its name from the same counter as a following letrec.
                    failureOrdinals.Add(closure, ssaCounter++);
                }
            }

            helperOrdinals = positions.ToArray();

            bool HasSingleComprehensionClosureClause() =>
                anonymous.Length == 1 && comprehensions.Length == 1 && function.Clauses.Count > 1
                // Reordering the constructor alternatives cannot interleave definitions from other clauses.
                && function.Clauses.Any(clause => clause.Guard is null
                    && OrderedLocalDefinitions(clause.Body, ListComprehensionOrder.Core).Count() == core.Length);

            bool HasSeparatedClauseComprehensionBindings() => comprehensions.Length == 2
                && comprehensions.All(comprehension => comprehension.Qualifiers is
                    [ComprehensionQualifier.Generator { Strict: false }])
                // Definitions are local to these source clauses. The expanded
                // head still determines how Core-to-SSA visits the clauses.
                && function.Clauses.Count(clause => clause.Body is Expr.Sequence sequence
                    && sequence.Items.Count(item => item is Expr.Match
                    {
                        Pattern: Pattern.Variable,
                        Value: Expr.ListComprehension
                    }) == 1) == comprehensions.Length;

            IEnumerable<Expr> Ordered(ListComprehensionOrder order)
            {
                if (tupleCase is not null)
                {
                    return OrderLiteralTupleComprehensionCase(tupleCase, order);
                }

                if (constructorOrder is { } grouped)
                {
                    var clauses = order == ListComprehensionOrder.Ssa ? grouped.Ssa : grouped.Definition;

                    return clauses.SelectMany(clause => OrderedLocalDefinitions(clause.Body, order));
                }

                return WithNestedList(OrderedLocalDefinitions(function.Clauses, order));
            }

            // A nested closure or comprehension needs a separate scope and SSA traversal.
            if (core.Length != comprehensions.Length + anonymous.Length || ssa.Length != comprehensions.Length
                || definitions.Length != core.Length)
            {
                return null;
            }
        }

        var names = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
        int coreOrdinal = mapOrdinals?.Core ?? 0;
        foreach (var definition in core)
        {
            if (!names.TryAdd(definition, coreOrdinal))
            {
                return null;
            }

            coreOrdinal += DefinitionWidth(definition);
        }

        var helpers = new Dictionary<Expr, (FunctionDefinition Function, BeamSourceLocation Location)[]>(ReferenceEqualityComparer.Instance);
        var replacements = new Dictionary<Expr, Expr>(ReferenceEqualityComparer.Instance);
        var filteredClosures = new Dictionary<Expr.ListComprehension, string>(ReferenceEqualityComparer.Instance);

        var staticMappers = new Dictionary<Expr.ListComprehension, string>(ReferenceEqualityComparer.Instance);
        if (anonymous.Length != 0)
        {
            var folded = FoldImmutableClosureOperands(function.Clauses);
            foreach (var fun in anonymous)
            {
                replacements.Add(fun, folded.GetValueOrDefault(fun, fun) with { CoreOrdinal = names[fun] });
            }
        }

        // Keep the planned Core and SSA ordinals for unlowered siblings.
        // A lone strict generator also has one letrec, with mismatch handled in that helper.
        bool allowPartial = nestedSiblings || independent && anonymous.Length == 0 && comprehensions.All(comprehension =>
            comprehension.Qualifiers is [ComprehensionQualifier.Generator, ..]
            && (comprehension.Qualifiers.Count == 1
                || comprehension.Qualifiers[0] is ComprehensionQualifier.Generator { Strict: false }
                    && comprehension.Qualifiers.Skip(1).All(qualifier => qualifier is ComprehensionQualifier.Filter)));
        bool loweredNested = false;
        for (int index = 0; index < ssa.Length; index++)
        {
            var comprehension = ssa[index];
            bool discarded = expressions.OfType<Expr.Sequence>().Any(sequence => sequence.Items.SkipLast(1)
                .Any(expression => ReferenceEquals(expression, comprehension)
                    || expression is Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: VariableScopeNames.Wildcard }, Value: var assigned
                    } && ReferenceEquals(assigned, comprehension)));
            var keyedRow = ReadKeyedTraversal(comprehension, discarded);
            if (discarded && !IsDiscardedListEffect(comprehension) && keyedRow is null
                && !(nestedSiblings && function.Clauses is [var linear] && IsProjectedTupleEffect(linear, comprehension))
                || !discarded && expressions.OfType<Expr.Match>().Any(match =>
                    match.Pattern is Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    && ReferenceEquals(match.Value, comprehension)))
            {
                if (!allowPartial)
                {
                    return null;
                }

                continue;
            }

            var clause = owners.TryGetValue(comprehension, out var ownerClosure) ? ownerClosure.Clauses[0] : function.Clauses.First(candidate =>
                LocalFunctionEntries.Walk(candidate.Body).Any(expression => ReferenceEquals(expression, comprehension)));
            if (!discarded && comprehension.Qualifiers is [ComprehensionQualifier.Zip]
                && !expressions.OfType<Expr.Binary>().Any(binary =>
                    binary.Operator == ErlangOperators.Append && ReferenceEquals(binary.Left, comprehension))
                && PlanTupleListZip(
                    function,
                    comprehension,
                    location,
                    names[comprehension],
                    helperOrdinals[index]
                ) is { } zip
                && !declared.Contains((zip.Helper.Name, zip.Helper.Arity)))
            {
                tupleListZipHelpers.Add(zip.Helper.Name);
                helpers.Add(comprehension, [(zip.Helper, zip.Location)]);
                replacements.Add(comprehension, zip.Call);
                continue;
            }

            string name = MappingName(
                function.Name,
                function.Arity,
                names[comprehension],
                helperOrdinals[index]
            );
            if (DefinitionWidth(comprehension) == 2)
            {
                if ((nestedCaseSiblings || comprehension.Qualifiers[0] is ComprehensionQualifier.Generator { Pattern: Pattern.Tuple })
                    && PlanRecursiveListGenerators(
                        function,
                        comprehension,
                        clause,
                        location,
                        name,
                        MappingName(
                            function.Name,
                            function.Arity,
                            names[comprehension] + 1,
                            helperOrdinals[index] + 1
                        ),
                        declared,
                        localFunctions,
                        allowTaggedTupleOuter: true
                    ) is { } nested)
                {
                    helpers.Add(comprehension, [nested.Inner, nested.Outer]);
                    replacements.Add(comprehension, nested.Call);
                    loweredNested = true;
                }

                continue;
            }

            var append = !independent ? ReadBoundComprehensionAppend(clause, comprehension) : null;
            Expr.Call? computedTail = null;
            Expr? appendTail = append?.Right;
            if (append is null && !independent && !discarded && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                && ReadLiteralListComprehensionAppend(clause, comprehension) is { } literalAppend)
            {
                append = literalAppend.Append;
                appendTail = literalAppend.Tail;
            }

            if (append is null && (!independent || ownedAppend is not null) && !discarded
                && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                && (ownedAppend ?? ReadComputedComprehensionAppend(clause, comprehension, localFunctions)) is { } computed
                && computed.Right is Expr.Call tail)
            {
                append = computed;
                appendTail = new Expr.Variable(PairedListAppendTail);
                computedTail = tail;
            }

            if (pairedAppend is { } fused && ReferenceEquals(comprehension, fused.Left))
            {
                if (replacements.GetValueOrDefault(fused.Right) is not Expr.Call rightHelper)
                {
                    return null;
                }

                append = fused.Append;
                appendTail = new Expr.Variable(PairedListAppendTail);
                computedTail = rightHelper;
            }

            var keyedPlan = keyedRow is null ? null : PlanKeyedTraversal(
                comprehension,
                location,
                name,
                discarded,
                appendTail,
                localFunctions
            );
            var plan = keyedPlan ?? PlanRecursiveListComprehension(
                comprehension,
                clause,
                location,
                name,
                localFunctions,
                independent,
                discarded,
                allowStrict,
                appendTail,
                lexicalParent: function,
                allowGuardedAliasSibling: orderedTupleDefinitions,
                allowOrderedFilters: anonymous.Length == 0 && mapSibling is null
                    && (!nestedSiblings || !nestedCaseSiblings && comprehension.Qualifiers is [
                        ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Tuple, Source: Expr.Variable },
                        ComprehensionQualifier.Filter, ..])
            );
            if (plan is not { } mapping || declared.Contains((name, mapping.Helper.Arity)))
            {
                if (!allowPartial)
                {
                    return null;
                }

                continue;
            }

            if (keyedPlan is not null && keyedRow is not null)
            {
                keyedTraversals[(name, mapping.Helper.Arity)] = keyedRow;
            }

            helpers.Add(comprehension, [(mapping.Helper, mapping.Location)]);
            var replacement = mapping.Call;
            if (computedTail is not null)
            {
                replacement = replacement with
                {
                    Arguments = replacement.Arguments.Select(argument =>
                        argument is Expr.Variable { Name: PairedListAppendTail } ? computedTail : argument).ToArray()
                };
            }

            if (owners.Count != 0 && anonymous.Length == 1 && !discarded && append is null
                && mapping.Helper.Arity == 2 && comprehension is
                {
                    Items: [Expr.Tuple { Items: [Expr.Variable key, Expr.Apply { Function: Expr.Variable fn, Arguments: [Expr.Variable arg] }] }],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false,
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable left, Pattern.Variable right] }
                    }, ..]
                }
                && key.Name == left.Name && arg.Name == right.Name && fn.Name != left.Name && fn.Name != right.Name
                && ReadClosedListClosure(clause, comprehension, fn.Name) is { } bound && owners.Values.Any(value => ReferenceEquals(bound, value))
                && names.TryGetValue(bound, out int boundOrdinal))
                filteredClosures.Add(comprehension, AnonymousClosureName(function, boundOrdinal));

            if (ownerClosure is not null)
            {
                var rewrittenCallback = (Expr.Fun)replacements[ownerClosure];
                var rewrittenBody = BeamTargetedInlining.Rewrite(
                    clause.Body,
                    expression => expression,
                    rewriteScope: expression => ReferenceEquals(expression, comprehension) ? replacement : null
                );
                replacements[ownerClosure] = rewrittenCallback with { Clauses = [clause with { Body = rewrittenBody }] };
            }
            else
            {
                replacements.Add((Expr?)append ?? comprehension, replacement);
            }
            if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !discarded && append is null
                && mapping.Helper.Arity == 2 && comprehension is
                {
                    Items: [Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Variable argument] } mapped],
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Variable item }]
                }
                && argument.Name == item.Name && callback.Name != item.Name
                && (mapped.SourceLine == 0 || mapped.SourceLine == mapping.Location.Line)
                && ReadClosedListClosure(clause, comprehension, callback.Name) is { } closure
                && names.TryGetValue(closure, out int ordinal))
            {
                staticMappers.Add(comprehension, AnonymousClosureName(function, ordinal));
            }
        }

        if (helpers.Count == 0 || nestedSiblings && !loweredNested
            || (nestedCaseSiblings || pairedAppend is not null) && helpers.Count != 2)
        {
            return null;
        }

        if (mapSibling is not null && mapOrdinals is { } mapOrdinal && function.Clauses is [var mapClause]
            && PlanMapComprehensionListHelper(
                function,
                mapClause,
                mapSibling,
                location,
                mapOrdinal,
                localFunctions
            ) is { } mapHelper && !declared.Contains((mapHelper.Helper.Name, mapHelper.Helper.Arity)))
        {
            helpers.Add(mapSibling, [(mapHelper.Helper, mapHelper.Location)]);
            replacements.Add(mapSibling, mapHelper.Call);
            definitions = OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Definition).ToArray();
        }

        foreach (var (query, boundName) in filteredClosures)
        {
            var lifted = helpers[query][0].Function;
            filteredTupleClosureTargets.Add((lifted.Name, lifted.Arity), DeferListClosureTarget(boundName));
        }

        foreach (var (comprehension, closure) in staticMappers)
        {
            var group = helpers[comprehension];
            var (helper, helperLocation) = group[0];
            group[0] = (helper with { StaticListClosureTarget = DeferListClosureTarget(closure) }, helperLocation);
        }

        var emittedDefinitions = definitions.Where(definition =>
            definition is not (Expr.ListComprehension or Expr.MapComprehension) || helpers.ContainsKey(definition)).ToArray();
        var ordered = emittedDefinitions.Where(helpers.ContainsKey).SelectMany(definition => helpers[definition]).ToArray();
        recursiveDefinitionOrder.Add(
            (function.Name, function.Arity),
            emittedDefinitions.SelectMany(DefinitionOrder).ToArray()
        );
        hasMixedRecursiveDefinitions |= anonymous.Length != 0;
        foreach (var (closure, ordinal) in failureOrdinals)
        {
            recursiveClosureFailureOrdinals.Add((function.Name, function.Arity, names[closure]), ordinal);
        }
        foreach (var helper in ordered)
        {
            declared.Add((helper.Function.Name, helper.Function.Arity));
        }

        var parent = function with
        {
            Clauses = function.Clauses.Select(clause => clause with
            {
                Body = BeamTargetedInlining.Rewrite(
                    clause.Body,
                    expression => expression,
                    rewriteScope: expression => replacements.GetValueOrDefault(expression)
                )
            }).ToArray()
        };

        return (parent, ordered);

        IEnumerable<Expr> WithNestedList(IEnumerable<Expr> definitionsToOrder)
        {
            foreach (Expr definition in definitionsToOrder)
            {
                // Core traverses the callable body before assigning the fun
                // identity. The lifted helper remains under the enclosing MFA.
                foreach (var (nested, closure) in owners)
                {
                    if (ReferenceEquals(definition, closure))
                    {
                        yield return nested;
                    }
                }

                yield return definition;
            }
        }

        IEnumerable<(string Name, int? Arity)> DefinitionOrder(Expr definition) =>
            helpers.TryGetValue(definition, out var group)
                ? group.Select(helper => (helper.Function.Name, (int?)helper.Function.Arity))
                : [(AnonymousClosureName(function, names[definition]), null)];

        int DefinitionWidth(Expr definition) => nestedSiblings && definition is Expr.ListComprehension
        {
            Qualifiers: [ComprehensionQualifier.Generator, ComprehensionQualifier.Generator]
        } ? 2 : 1;
    }

    private (Expr.Fun Closure, Clause Clause)? ReadDirectClosureListMapping(
        FunctionDefinition function,
        IReadOnlyList<Expr.Fun> closures,
        Expr.ListComprehension comprehension,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
    )
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || UsesSourceInlining || automaticCoreInlining
            || function.Clauses is not
            [
            {
                Guard: null,
                Body: Expr.Call { Module: null, DynamicRemote: false } parentCall
            } entry]
            || !HasUnconditionalParameters(entry)
            || !localFunctions.ContainsKey((parentCall.Function, parentCall.Arguments.Count))
            || parentCall.Arguments.Any(argument => argument is not (Expr.Variable or Expr.Literal or Expr.Fun))
            || closures.Any(candidate => !IsTotalAnonymousClosure(candidate)
                || !parentCall.Arguments.Any(argument => ReferenceEquals(argument, candidate)))
            || comprehension is not
            {
                Items: [Expr.Call { Module: null, DynamicRemote: false } mapped],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false,
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } item,
                    Source: Expr.Variable source
                }]
            }
            || !localFunctions.ContainsKey((mapped.Function, mapped.Arguments.Count)))
        {
            return null;
        }

        var closure = closures.SingleOrDefault(candidate => ReferenceEquals(candidate.Clauses[0].Body, comprehension));
        if (closure is null)
        {
            return null;
        }

        Clause clause = closure.Clauses[0];
        var visible = new HashSet<string>(
            entry.Patterns.Concat(clause.Patterns).OfType<Pattern.Variable>().Select(parameter => parameter.Name),
            StringComparer.Ordinal
        );
        var operands = LocalFunctionEntries.Walk(mapped).ToArray();
        var free = operands.OfType<Expr.Variable>().Select(variable => variable.Name)
            .Where(name => name != item.Name).ToHashSet(StringComparer.Ordinal);
        if (!visible.Contains(source.Name) || free.Count > 1 || !free.IsSubsetOf(visible)
            || operands.Any(operand => operand is not (Expr.Call { Module: null, DynamicRemote: false }
                or Expr.Variable or Expr.Literal)))
        {
            return null;
        }

        return (closure, clause);
    }

    private readonly Dictionary<(string Name, int Arity), int> filteredTupleClosureTargets = [];

    private static bool HasSequentialNestedListGenerators(
        FunctionDefinition function,
        IReadOnlyList<Expr.ListComprehension> comprehensions
    )
    {
        if (comprehensions.Count < 2 || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } clause]
            || !HasUnconditionalParameters(clause))
        {
            return false;
        }

        var bindings = sequence.Items.Select((statement, index) => statement switch
        {
            Expr.Match { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard }, Value: var rhs } =>
                rhs is Expr.Call { DynamicRemote: false, Arguments: [var sole] } ? sole : rhs,
            Expr.ListComprehension discarded when index < sequence.Items.Count - 1 && IsProjectedTupleEffect(clause, discarded) => discarded,
            _ => null
        }).OfType<Expr.ListComprehension>().ToArray();
        if (bindings.Length != comprehensions.Count || !bindings.SequenceEqual(comprehensions, ReferenceEqualityComparer.Instance))
        {
            return false;
        }

        return bindings.Any(comprehension => comprehension.Qualifiers is
            [ComprehensionQualifier.Generator, ComprehensionQualifier.Generator])
            && bindings.All(comprehension => comprehension.Qualifiers is
                [ComprehensionQualifier.Generator { Strict: false, Source: Expr.Variable or Expr.Call { DynamicRemote: false } }, ..]
                && (comprehension.Qualifiers.Skip(1).All(qualifier => qualifier is ComprehensionQualifier.Filter)
                    || comprehension.Qualifiers is
                        [ComprehensionQualifier.Generator,
                         ComprehensionQualifier.Generator { Strict: false, Source: Expr.Variable or Expr.Call { DynamicRemote: false } }]));
    }

    private static (Expr.Binary Append, Expr.ListComprehension Left, Expr.ListComprehension Right)? ReadPairedListAppend(
        IReadOnlyList<Expr> expressions,
        Clause clause
    )
    {
        if (expressions.Any(expression => expression is Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe
            or Expr.Case or Expr.If or Expr.BinaryComprehension or Expr.MapComprehension))
        {
            return null;
        }

        var parameters = clause.Patterns.OfType<Pattern.Variable>()
            .Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);
        foreach (Expr.Binary append in expressions.OfType<Expr.Binary>())
        {
            if (append is
                {
                    Operator: ErlangOperators.Append,
                    Left: Expr.ListComprehension left,
                    Right: Expr.ListComprehension right
                } && IsInputList(left) && IsInputList(right))
            {
                return (append, left, right);
            }
        }

        return null;

        bool IsInputList(Expr.ListComprehension comprehension) => comprehension.Qualifiers is
            [
                ComprehensionQualifier.Generator
            {
                Strict: false, Pattern: Pattern.Variable, Source: Expr.Variable source
            }
            ] && parameters.Contains(source.Name);
    }

    private static Expr.Binary? ReadBoundComprehensionAppend(Clause clause, Expr.ListComprehension comprehension)
    {
        var expressions = LocalFunctionEntries.Walk(clause.Body).ToArray();
        if (expressions.Any(expression => expression is Expr.Fun or Expr.Case or Expr.If
            or Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe))
        {
            return null;
        }

        // v3_core evaluates the append tail before the generator. An incoming variable is already a value.
        return expressions.OfType<Expr.Binary>().FirstOrDefault(expression =>
            expression.Operator == ErlangOperators.Append && ReferenceEquals(expression.Left, comprehension)
            && expression.Right is Expr.Variable tail
            && clause.Patterns.OfType<Pattern.Variable>().Any(parameter => parameter.Name == tail.Name)
            && comprehension.Qualifiers is [ComprehensionQualifier.Generator generator, ..]
            && !Semantics.Variables(generator.Pattern).Contains(tail.Name, StringComparer.Ordinal));
    }

    private Expr.Binary? ReadSiblingClosureAppend(
        FunctionDefinition function,
        Expr.Fun sibling,
        Expr.ListComprehension comprehension,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
    )
    {
        if (function.Clauses is not
            [
            {
                Guard: null,
                Body: Expr.Sequence
                {
                    Items: { Count: >= 2 } items
                }
            } clause
            ]
            || !HasUnconditionalParameters(clause)
            || !sibling.Clauses.Any(branch => branch.Guard is null && HasUnconditionalParameters(branch))
            || LocalFunctionEntries.Walk(clause.Body).Any(expression =>
                expression is Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe)
            || ReadComputedComprehensionAppend(clause, comprehension, localFunctions) is not { } append
            || items[^1] is not Expr.Call { DynamicRemote: false } consumer
            || !consumer.Arguments.Any(argument => ReferenceEquals(argument, append))
            || consumer.Arguments.Any(argument => argument is not (Expr.Variable or Expr.Literal)
                && !ReferenceEquals(argument, append)))
        {
            return null;
        }

        // The same single earlier definition must be visible in all orderings.
        foreach (ListComprehensionOrder order in Enum.GetValues<ListComprehensionOrder>())
        {
            var prior = items.Take(items.Count - 1).SelectMany(step => OrderedLocalDefinitions(step, order)).ToArray();
            if (prior is not [var definition] || !ReferenceEquals(definition, sibling))
            {
                return null;
            }
        }

        return append;
    }

    private static Expr.Binary? ReadComputedComprehensionAppend(
        Clause clause,
        Expr.ListComprehension comprehension,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
    )
    {
        if (comprehension is not
            {
                Items: [var mapped],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false,
                    Pattern: Pattern.Variable item,
                    Source: Expr.Variable source
                }]
            }
            || ClosureCaptures.ReadListComprehensionBindings(clause, comprehension) is not { } visible
            || !visible.Contains(source.Name)
            || LocalFunctionEntries.Walk(mapped).OfType<Expr.Variable>()
                .Any(variable => variable.Name != item.Name && !visible.Contains(variable.Name)))
        {
            return null;
        }

        // v3_core passes the evaluated right operand as the generator's nil
        // result. The source is already a value, so the only effect in the new
        // call arguments is the append tail, still in its original branch.
        return LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Binary>().FirstOrDefault(expression =>
            expression.Operator == ErlangOperators.Append && ReferenceEquals(expression.Left, comprehension)
            && expression.Right is Expr.Call { Module: null, DynamicRemote: false } tail
            && localFunctions.ContainsKey((tail.Function, tail.Arguments.Count))
            && tail.Arguments.All(argument => argument is Expr.Literal
                || argument is Expr.Variable variable && visible.Contains(variable.Name)));
    }

    private static string AnonymousClosureName(FunctionDefinition owner, int ordinal) =>
        FormattableString.Invariant($"-{owner.Name}/{owner.Arity}-fun-{ordinal}-");

    private void RecordRecursiveClosureBoundaries(
        IReadOnlyList<FunctionDefinition> functions,
        int[] firstClosure,
        IReadOnlyDictionary<(string Name, int Arity), int> entries,
        Dictionary<int, List<int>> boundaries
    )
    {
        for (int index = 0; index < firstClosure.Length - 1; index++)
        {
            var parent = functions[index];
            if (!recursiveDefinitionOrder.TryGetValue((parent.Name, parent.Arity), out var order))
            {
                continue;
            }

            int boundary = firstClosure[index];
            int end = firstClosure[index + 1];
            // Keep physical lambda indices tied to make_fun. Boundaries
            // refer to the scheduled definition positions, not these indices.
            var scheduled = new Dictionary<string, int>(StringComparer.Ordinal);
            if (order.Any(item => item.Arity is int count && singletonTraversals.ContainsKey((item.Name, count))))
            {
                var names = order.Where(item => item.Arity is null).Select(item => item.Name).ToArray();
                var positions = Enumerable.Range(boundary, end - boundary)
                    .Where(slot => names.Contains(closures[slot].Name, StringComparer.Ordinal)).ToArray();
                var emittedNames = names.Where(name => positions.Any(slot => closures[slot].Name == name)).ToArray();
                if (positions.Length == emittedNames.Length)
                {
                    for (int rank = 0; rank < positions.Length; rank++)
                    {
                        scheduled[emittedNames[rank]] = positions[rank];
                        coreDefinitionOrdinals[emittedNames[rank]] = rank;
                    }
                }
            }

            foreach (var definition in order)
            {
                if (definition.Arity is not { } arity)
                {
                    int emitted = scheduled.TryGetValue(definition.Name, out int position)
                        ? position : closures.FindIndex(boundary, end - boundary, closure => closure.Name == definition.Name);
                    if (emitted >= 0)
                    {
                        boundary = emitted + 1;
                    }

                    continue;
                }

                if (!boundaries.TryGetValue(boundary, out var group))
                {
                    group = [];
                    boundaries.Add(boundary, group);
                }

                group.Add(-entries[(definition.Name, arity)]);
            }
        }
    }

    private static bool HasSeparatedTupleOwnerDefinitions(IReadOnlyList<Clause> clauses)
    {
        bool hasLists = false;
        foreach (Clause clause in clauses)
        {
            if (clause.Patterns is not
                [
                    Pattern.Tuple { Items: [Pattern.Literal { Value: Atom } or Pattern.Variable, _] },
                    ..
                ] || clause.Patterns.Skip(1).Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            Expr[] definitions = LocalFunctionEntries.Walk(clause.Body)
                .Where(expression => expression is Expr.Fun or Expr.ListComprehension).ToArray();
            if (definitions is [] or [Expr.Fun { SelfName: null }])
            {
                continue;
            }

            if (definitions.Any(definition => definition is not Expr.ListComprehension
                {
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false }, ..] qualifiers
                } || qualifiers.Skip(1).Any(qualifier => qualifier is not ComprehensionQualifier.Filter)))
            {
                return false;
            }

            hasLists = true;
        }

        return hasLists;
    }

    private static bool IsOwnedTupleAliasFilter(Pattern pattern, Expr value, Expr? filter)
    {
        if (filter is null || pattern is not AliasPattern alias || value is not Expr.Variable returned)
        {
            return false;
        }

        return IsAlias(alias.Left, alias.Right) || IsAlias(alias.Right, alias.Left);

        bool IsAlias(Pattern binding, Pattern shape) => binding is Pattern.Variable whole
            && whole.Name == returned.Name && whole.Name != VariableScopeNames.Wildcard
            && shape is Pattern.Tuple tuple
            && tuple.Items.All(field => field is Pattern.Variable or Pattern.Literal { Value: Atom });
    }

    // Source functions still contain the original comprehension expressions
    // here. Keep this fixed point separate from the later lifted helpers.
    private ProperListEntryFacts? generatorSourceFacts;

    private bool HasProvenGeneratorInput(
        FunctionDefinition? parent,
        Clause clause,
        Expr.ListComprehension comprehension,
        string name,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
    )
    {
        if (parent is null || name == VariableScopeNames.Wildcard || OnLoadFunction is not null
            || sourceModule?.DeclaredNifs is { Count: > 0 } || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || !parent.Clauses.Any(row => ReferenceEquals(row, clause)))
        {
            return false;
        }

        ProperListEntryFacts Facts() => generatorSourceFacts ??= new ProperListEntryFacts(
            this,
            localFunctions,
            exportedFunctions,
            includeListResults: true
        );

        var signature = (parent.Name, parent.Arity);
        if (!exportedFunctions.Contains(signature))
        {
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable formal && formal.Name == name
                    && Facts().Proves(signature, index, nonempty: false))
                {
                    return true;
                }
            }
        }

        // A sequence can bind several aliases to the same value. Each
        // successful match forwards its entire right operand, not a field.
        bool CompletedBinding(Expr expression, string variable)
        {
            bool binds = false;
            while (expression is Expr.Match match)
            {
                binds |= match.Pattern is Pattern.Variable bound && bound.Name == variable;
                expression = match.Value;
            }

            return binds && (IsProperListValue(expression, []) || expression is Expr.Call { Module: null, DynamicRemote: false } producer
                && Facts().ProvesProperListResult((producer.Function, producer.Arguments.Count)));
        }

        return HasDominatingListBinding(
            clause,
            comprehension,
            name,
            IsProperListValue,
            completedLength: CompletedBinding
        );
    }

    private (Expr.Call Call, FunctionDefinition Helper, BeamSourceLocation Location)? PlanRecursiveListComprehension(
        Expr.ListComprehension comprehension,
        Clause parentClause,
        BeamSourceLocation location,
        string helperName,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions,
        bool independent,
        bool discarded,
        bool allowStrict,
        Expr? appendTail,
        FunctionDefinition? lexicalParent = null,
        bool allowGuardedAliasSibling = false,
        bool allowOrderedFilters = false
    )
    {
        bool guardedElement = !independent && !discarded && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && IsClosedGuardedComprehension(parentClause, comprehension);
        bool simpleElement = !independent && !discarded && SsaTypeInferenceEnabled
            && comprehension is
            {
                Items: [var body],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Variable variable, Source: Expr.Variable
                }]
            }
            && (ReadConditionalListElement(body, variable.Name) is not null
                || ReadFlatTupleListElement(body, variable.Name) is not null
                || !ModuleOptimizationDisabled && body is Expr.RecordAccess { Value: Expr.Variable record }
                    && record.Name == variable.Name && variable.Name != VariableScopeNames.Wildcard);

        // These value expressions share the normal recursive lowering and the flat operand proof below.
        bool flatElement = !independent && !discarded
            && comprehension is
            {
                Items: [Expr.Variable or Expr.Literal or Expr.Tuple or Expr.List or Expr.Unary
                    or Expr.Binary or Expr.RecordConstruction { Wildcard: null }
                    or Expr.RecordUpdate { Value: Expr.Variable }],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Variable, Source: Expr.Variable
                }]
            }
            && !LocalFunctionEntries.Walk(parentClause.Body).Any(expression =>
                expression is Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe
                || appendTail is null && expression is Expr.Binary { Operator: ErlangOperators.Append, Left: var left }
                    && ReferenceEquals(left, comprehension));

        // The dynamic producer remains the first argument of the parent call.
        // Its receiver, member and arguments are evaluated before the helper binds a row.
        bool dynamicRemoteSource = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && !discarded && appendTail is null
            && comprehension.Qualifiers is
            [
                ComprehensionQualifier.Generator
            {
                Strict: false,
                Source: Expr.Call
                {
                    DynamicRemote: true,
                    Arguments: [Expr.Variable, Expr.Literal { Value: Atom }, Expr.List { Tail: null } arguments]
                }
            }
            ]
            && arguments.Items.All(argument => argument is Expr.Variable or Expr.Literal)
            && !LocalFunctionEntries.Walk(parentClause.Body).Any(expression =>
                expression is Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe
                || expression is Expr.Binary { Operator: ErlangOperators.Append, Left: var left }
                    && ReferenceEquals(left, comprehension));

        bool tupleGenerator = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && comprehension.Qualifiers is
            [
                ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Tuple tuple, Source: var tupleSource }
            ]
            && (tupleSource is Expr.Variable || dynamicRemoteSource
                || tupleSource is Expr.Call { DynamicRemote: false }
                    && comprehension.Items is [Expr.Block { Body: Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Tuple }, ..] } }])
            && IsRecursiveListPattern(tuple);
        bool tupleElement = !discarded && !guardedElement && tupleGenerator;
        bool lexicalOutput = !discarded || IsDiscardedLexicalListEffect(comprehension);
        bool sequentialElement = lexicalOutput && comprehension.Items is [Expr.Block or Expr.Sequence or Expr.Match]
            && comprehension.Qualifiers is [ComprehensionQualifier.Generator sequential, ..]
            && (!sequential.Strict && (sequential.Pattern is Pattern.Variable || tupleGenerator)
                || sequential.Strict && sequential.Pattern is AliasPattern sequentialAlias
                    && IsRecursiveTupleGeneratorAlias(sequentialAlias));

        bool caseElement = !discarded && !guardedElement && comprehension.Items is [var element]
            && (tupleElement || comprehension.Qualifiers is
                [ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Variable }, ..])
            && LocalFunctionEntries.Walk(element).Any(expression => expression is Expr.Case);
        // An if has the same lexical branch scopes as a case in Core.
        // Keep its guards and branch bodies together in the generated helper.
        bool ifElement = lexicalOutput && !guardedElement && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && (tupleElement || comprehension.Qualifiers is
                [ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Variable, Source: Expr.Variable }])
            && comprehension.Items is [var branchValue]
            && LocalFunctionEntries.Walk(branchValue).Any(expression => expression is Expr.If);
        bool lexicalElement = sequentialElement || caseElement || ifElement;

        // The checked field read stays in the parent and is evaluated once.
        bool recordFieldSource = SsaTypeInferenceEnabled && !discarded && comprehension.Qualifiers is
        [
            ComprehensionQualifier.Generator
        {
            Strict: false, Pattern: Pattern.Variable, Source: Expr.RecordAccess { Value: Expr.Variable }
        }, ..
        ];

        // An unfiltered relaxed alias needs only the accepting branch's fresh
        // bindings. Other comprehensions do not share or alter those bindings.
        bool independentTupleAlias = independent && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && comprehension.Qualifiers is
            [
                ComprehensionQualifier.Generator { Strict: false, Pattern: AliasPattern siblingAlias }
            ] && CanLiftNestedListAlias(siblingAlias);
        bool hasSimpleFilter = TryReadRecursiveListFilter(comprehension.Qualifiers, out Expr? filter);
        ComprehensionQualifier.Filter[]? orderedFilters = null;
        if (!hasSimpleFilter && allowOrderedFilters && !discarded && !lexicalElement
            && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && appendTail is null
            && comprehension.Qualifiers is
            [
                ComprehensionQualifier.Generator
            {
                Strict: false, Pattern: Pattern.Variable or Pattern.Tuple or AliasPattern, Source: Expr.Variable
            },
                ..
            ]
            && !LocalFunctionEntries.Walk(parentClause.Body).Any(expression =>
                expression is Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe
                || expression is Expr.Binary { Operator: ErlangOperators.Append, Left: var left }
                    && ReferenceEquals(left, comprehension)))
        {
            var filters = comprehension.Qualifiers.Skip(1).OfType<ComprehensionQualifier.Filter>().ToArray();
            if (filters.Length == comprehension.Qualifiers.Count - 1)
            {
                orderedFilters = filters;
            }
        }

        // v3_core:lc_tq1 keeps the alias in the accepting pattern. A
        // rejected cell or false guard takes the recursive skip branch.
        bool retainedCons = independent && !discarded && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && appendTail is null && filter is not null && ComprehensionGuard.IsTest(filter, sourceModule)
            && comprehension is
            {
                Items: [Expr.Variable returnedCell],
                Qualifiers: [
                ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: AliasPattern cellAlias, Source: Expr.Variable
                },
                ComprehensionQualifier.Filter]
            }
            && IsRetainedConsAlias(cellAlias, returnedCell.Name);

        var selection = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !discarded && appendTail is null
            ? ReadMapListSelection(comprehension) : null;
        if (comprehension is not
            {
                Items: [var mapped], Qualifiers: [ComprehensionQualifier.Generator
                { Pattern: var item, Source: var source } generator, ..]
            }
            || !hasSimpleFilter && orderedFilters is null
            || generator.Strict && (!allowStrict || discarded
                || comprehension.Qualifiers.Count != 1 && !CanLiftStrictListComparison(item, source, filter)
                || item is not (Pattern.Variable or Pattern.Tuple)
                    && selection is null && !(item is AliasPattern strictAlias && IsRecursiveTupleGeneratorAlias(strictAlias))
                || LocalFunctionEntries.Walk(parentClause.Body).Any(expression =>
                    expression is Expr.Try or Expr.Receive or Expr.Maybe
                    or Expr.BinaryComprehension or Expr.MapComprehension))
            || !dynamicRemoteSource && source is not (Expr.Variable or Expr.Call { DynamicRemote: false })
                && !(discarded && IsComputedDiscardedListSource(source))
                && !recordFieldSource
                && !(independent && !discarded && appendTail is null
                    && HasProjectedAppendGenerator(parentClause, comprehension, localFunctions))
                && !(independent && !discarded && !generator.Strict && SsaTypeInferenceEnabled
                    && !ModuleOptimizationDisabled && appendTail is null
                    && IsFixedListComprehensionBinding(parentClause, comprehension))
                && !(source is Expr.List { Items.Count: > 0 } && !generator.Strict && !independent && !discarded
                    && comprehension.Qualifiers.Count == 1
                    && !LocalFunctionEntries.Walk(parentClause.Body).Any(expression =>
                        expression is Expr.Try or Expr.Receive or Expr.Maybe))
                && !(source is Expr.RecordAccess { Value: Expr.Variable } && SsaTypeInferenceEnabled && !discarded
                    && (comprehension.Qualifiers.Count == 1 && ReadTupleListProjection(item, mapped) is not null
                        || !generator.Strict && item is Pattern.Tuple && filter is not null
                            && ComprehensionGuard.IsTest(filter, sourceModule)))
            || !(selection is not null
                || item is Pattern.Variable && (generator.Strict || simpleElement || flatElement || guardedElement || independent || filter is not null
                    || recordFieldSource || lexicalElement || orderedFilters is not null || source is Expr.Call or Expr.List
                    || mapped is Expr.Call { DynamicRemote: false } or Expr.Apply { Function: Expr.Variable })
                || item is (Pattern.Tuple or Pattern.List)
                    && (IsRecursiveListPattern(item)
                        || SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                            && !independent && !discarded && !generator.Strict && appendTail is null
                            && comprehension.Qualifiers.Count == 1 && source is Expr.Variable
                            && IsListAliasProjection(mapped) && CanLiftNestedListAlias(item)
                            && !LocalFunctionEntries.Walk(parentClause.Body).Any(expression =>
                                expression is Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe))
                || item is AliasPattern alias && SsaTypeInferenceEnabled && !discarded
                    && (retainedCons || orderedFilters is not null && IsRecursiveTupleGeneratorAlias(alias)
                        || comprehension.Qualifiers.Count == 1 && ReadTupleListProjection(alias, mapped) is not null
                        || (!independent || generator.Strict || independentTupleAlias
                            || IsOwnedTupleAliasFilter(alias, mapped, filter)
                                && (allowGuardedAliasSibling || !generator.Strict && appendTail is null
                                    && source is Expr.Variable && !ModuleOptimizationDisabled
                                    && ReadListProducerElement(parentClause, comprehension, source) is Expr.Tuple))
                            && IsRecursiveTupleGeneratorAlias(alias)
                            && source is Expr.Variable or Expr.Call { DynamicRemote: false }
                            && (comprehension.Qualifiers.Count == 1
                                || comprehension.Qualifiers[^1] is ComprehensionQualifier.Filter acceptedGuard
                                    && ComprehensionGuard.IsTest(acceptedGuard.Expression, sourceModule))
                            && !LocalFunctionEntries.Walk(parentClause.Body).Any(expression =>
                                expression is Expr.Try or Expr.Receive or Expr.Maybe))))
        {
            return null;
        }

        if (source is Expr.RecordAccess && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && !generator.Strict && filter is not null && ComprehensionGuard.IsTest(filter, sourceModule)
            && item is Pattern.Tuple pattern && mapped is Expr.Tuple construction
            && pattern.Items.Count == construction.Items.Count
            && pattern.Items.Zip(construction.Items).All(pair => pair.First is Pattern.Variable field
                && field.Name != VariableScopeNames.Wildcard
                && pair.Second is Expr.Variable value && field.Name == value.Name))
        {
            // v3_core matches the source field once. Preserve the matched tuple
            // across the recursive call when the result reconstructs its fields.
            var matchedTuple = new Pattern.Variable("$list_generator_tuple");
            item = new AliasPattern(matchedTuple, item);
            mapped = new Expr.Variable(matchedTuple.Name);
        }

        var mappedOperands = LocalFunctionEntries.Walk(mapped).ToArray();
        if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !independent && !discarded
            && !generator.Strict && source is Expr.Variable && comprehension.Qualifiers.Count == 1
            && mappedOperands.Any(expression => expression is Expr.Bits)
            && !LocalFunctionEntries.Walk(parentClause.Body).Any(expression =>
                expression is Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe
                || appendTail is null && expression is Expr.Binary { Operator: ErlangOperators.Append, Left: var left }
                    && ReferenceEquals(left, comprehension)))
        {
            // A closed, target-independent bitstring is a value in Core.
            // Keep dynamic or invalid segments in the original expression path.
            mapped = BeamTargetedInlining.Rewrite(
                mapped,
                expression =>
                expression is Expr.Bits bits && bits.Segments.All(segment =>
                    segment.Endian != BitByteOrders.Native && segment.Value is Expr.Literal
                    && segment.Size is null or Expr.Literal)
                && AttributeLiteral.TryNormalizeConstant(bits, out Term constant)
                    ? new Expr.Literal(constant) : expression
            );
            mappedOperands = LocalFunctionEntries.Walk(mapped).ToArray();
        }

        Expr[] filterOperands = orderedFilters is not null
            ? orderedFilters.SelectMany(qualifier => LocalFunctionEntries.Walk(qualifier.Expression)).ToArray()
            : filter is null ? [] : LocalFunctionEntries.Walk(filter).ToArray();
        bool measured = !discarded && !generator.Strict && appendTail is null && SsaTypeInferenceEnabled
            && !ModuleOptimizationDisabled && comprehension.Qualifiers.Count == 1 && GeneralEmitter.IsSizedMapper(item, mapped)
            && mapped is Expr.Bits measuredBits && measuredBits.Segments[0].Value is Expr.Call size && ResolvesErlangBif(size);
        bool flatOutput = mappedOperands.All(operand => CanUseMappedExpression(operand) || measured && ReferenceEquals(operand, mapped))
            && filterOperands.All(CanUseExpression);
        // The source stays in the parent and runs once, before the helper can bind a generator pattern.
        if (orderedFilters is not null && !flatOutput
            || !simpleElement && !flatOutput && !guardedElement
            || !dynamicRemoteSource && !LocalFunctionEntries.Walk(source).All(operand => CanUseExpression(operand)
                || measured && operand is Expr.Bits constant && AttributeLiteral.TryNormalizeConstant(constant, out _)))
        {
            return null;
        }

        var bound = Semantics.Variables(item).ToHashSet(StringComparer.Ordinal);
        Expr[] output = [.. mappedOperands, .. filterOperands];
        if (!ModuleOptimizationDisabled && flatOutput && orderedFilters is null)
        {
            var constants = ReadDominatingHelperConstants(
                parentClause,
                comprehension,
                allowListComprehensionPrefix: discarded && (IsComputedDiscardedListSource(source)
                    || SsaTypeInferenceEnabled && comprehension.Qualifiers.Count == 1 && source is Expr.Variable prior
                        && HasProperListBinding(parentClause, comprehension, prior.Name)
                        && mapped is Expr.Call { DynamicRemote: false } direct
                        && direct.Arguments.All(argument => argument is Expr.Variable or Expr.Literal)),
                allowFixedListComprehensionPrefix: independent && !lexicalElement && SsaTypeInferenceEnabled
                    && IsFixedListComprehensionBinding(parentClause, comprehension)
            );
            foreach (string name in bound)
            {
                constants.Remove(name);
            }

            foreach (Expr.Apply apply in output.OfType<Expr.Apply>())
            {
                if (apply.Function is Expr.Variable function)
                {
                    constants.Remove(function.Name);
                }
            }

            if (output.OfType<Expr.Variable>().Any(variable => constants.ContainsKey(variable.Name)))
            {
                mapped = SubstituteHelperOperandConstants(mapped, constants);
                filter = filter is null ? null : SubstituteHelperOperandConstants(filter, constants);
                output = LocalFunctionEntries.Walk(mapped)
                    .Concat(filter is null ? [] : LocalFunctionEntries.Walk(filter)).ToArray();
            }
        }

        HashSet<string> free;
        if (lexicalElement)
        {
            if (ClosureCaptures.ReadListComprehensionBindings(parentClause, comprehension) is not { } visible)
            {
                return null;
            }

            // A new match binding belongs to the element. A match against a
            // name already visible outside the generator needs that capture.
            visible.ExceptWith(bound);
            free = ClosureCaptures.ReadEntryReferences(new Clause([], filter, mapped), visible);
        }
        else
        {
            free = (guardedElement ? [] : output.OfType<Expr.Variable>())
                .Select(variable => variable.Name)
                .Where(name => !bound.Contains(name))
                .ToHashSet(StringComparer.Ordinal);
        }

        if (selection?.Capture is { } keyCapture)
        {
            free.Add(keyCapture);
        }

        if (appendTail is Expr.Variable capturedTail)
        {
            free.Add(capturedTail.Name);
        }

        // Core names incoming arguments before variables defined in the clause body.
        var captures = parentClause.Patterns.OfType<Pattern.Variable>()
            .Select(parameter => parameter.Name)
            .Where(free.Remove)
            .Concat(free.Order(StringComparer.Ordinal))
            .ToArray();
        if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !discarded && appendTail is null
            && OrderProjectedMapperCaptures(parentClause, comprehension, captures) is { } numbered)
        {
            captures = numbered;
        }

        // Match the capture order of record fields bound in the head when
        // the entire environment consists of these projected filter keys.
        // Change both the entry and the recursive call at the same point.
        if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && captures.Length > 1
            && parentClause is { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, ..] columns }] }
            && columns.Count == captures.Length + 1 && ReferenceEquals(parentClause.Body, comprehension)
            && comprehension.Qualifiers.Count == captures.Length + 1
            && comprehension.Qualifiers.Skip(1).All(qualifier => qualifier is ComprehensionQualifier.Filter
            {
                Expression: Expr.Binary { Operator: ErlangOperators.OrElse, Right: Expr.Binary { Left: Expr.RecordAccess } }
            }))
        {
            var projected = columns.Skip(1).OfType<Pattern.Variable>().Select(field => field.Name).Reverse().ToArray();
            if (projected.Length == captures.Length && captures.ToHashSet(StringComparer.Ordinal).SetEquals(projected))
            {
                captures = projected;
            }
        }
        if (captures.Length + 1 >= FirstReservedXRegister)
        {
            return null;
        }

        int line = generator.GeneratorLine != 0 ? generator.GeneratorLine
            : comprehension.PreprocessorLine != 0 ? comprehension.PreprocessorLine
            : comprehension.Source?.Line ?? location.Line;
        var helperLocation = new BeamSourceLocation(generator.GeneratorFile ?? comprehension.PreprocessorFile ?? location.File, line);
        var recursiveCall = new Expr.Call(null, helperName, [source, .. captures.Select(name => new Expr.Variable(name))])
        {
            SourceLine = line,
            PreprocessorFile = helperLocation.File
        };
        BeamSourceLocation? invalidSource = source switch
        {
            _ when generator.InputLine != 0 => new(generator.InputFile ?? helperLocation.File, generator.InputLine),
            Expr.Call producer when generator.Strict => CallLocation(producer, helperLocation),
            _ when generator.Strict => helperLocation,
            _ => null
        };
        var projection = ReadTupleListProjection(item, mapped);
        var optionCall = !discarded ? ReadTupleOptionGenerator(item, mapped) : null;
        bool hasProvenTupleInput = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !generator.Strict
            && filter is null && orderedFilters is null && (projection is not null || optionCall is not null)
            && HasProvenTupleGenerator(
                source,
                parentClause,
                comprehension,
                localFunctions,
                projection?.Arity ?? 2,
                projection?.Tag
            );
        if (discarded && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !generator.Strict
            && appendTail is null && comprehension.Qualifiers.Count == 1 && item is Pattern.Tuple elements
            && source is Expr.List { Tail: null } && elements.Items.All(field => field is Pattern.Variable))
        {
            hasProvenTupleInput = HasProvenTupleGenerator(
                source,
                parentClause,
                comprehension,
                localFunctions,
                elements.Items.Count,
                null
            );
        }

        bool hasProvenTupleFilterInput = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && !generator.Strict && !discarded && appendTail is null && captures.Length == 0
            && item is Pattern.Variable filteredItem && mapped is Expr.Variable retained && retained.Name == filteredItem.Name
            && filter is not null && ComprehensionGuard.IsTest(filter, sourceModule)
            && ReadTupleFieldExclusions(filter, filteredItem.Name) is { } exclusion
            && HasMinimumTupleListInput(
                source,
                parentClause,
                comprehension,
                localFunctions,
                exclusion.Position
            );

        if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !discarded && !generator.Strict
            && appendTail is null && captures.Length == 0 && item is AliasPattern owned
            && IsOwnedTupleAliasFilter(owned, mapped, filter)
            && (owned.Left as Pattern.Tuple ?? owned.Right as Pattern.Tuple) is { } ownedShape
            && ReadListProducerElement(parentClause, comprehension, source) is Expr.Tuple generatedRow
            && ownedShape.Items.Count == generatedRow.Items.Count)
        {
            hasProvenTupleInput = true;
        }

        // An already materialized list of tuples retains its element shape
        // through unary sort and reverse. A different arity must still skip.
        if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !discarded && !generator.Strict
            && appendTail is null && filter is null && orderedFilters is null && captures.Length == 0
            && item is Pattern.Tuple row && row.Items.All(field => field is Pattern.Variable)
            && mapped is Expr.Tuple && ReadListProducerElement(parentClause, comprehension, source) is Expr.Tuple produced)
        {
            hasProvenTupleInput = row.Items.Count == produced.Items.Count;
        }

        if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !discarded && !generator.Strict
            && appendTail is null && comprehension.Qualifiers.Count == 1 && captures.Length == 0
            && item is Pattern.Tuple fields && source is Expr.Variable inputList
            && mapped is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable fieldInput] }
            && fields.Items.All(field => field is Pattern.Variable)
            && fields.Items.OfType<Pattern.Variable>().Where(field => field.Name != VariableScopeNames.Wildcard)
                .Select(field => field.Name).SequenceEqual([fieldInput.Name]))
        {
            hasProvenTupleInput = IsCollectedTupleStream(
                parentClause,
                comprehension,
                inputList,
                fields.Items.Count,
                localFunctions
            );
        }

        bool provenCells = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && !generator.Strict && !discarded && appendTail is null
            && (retainedCons || item is Pattern.List)
            && HasConsComprehensionInput(parentClause, comprehension, source);
        int? integerCapture = null;
        if (provenCells && retainedCons && parentClause.Guard is { } parentGuard)
        {
            // The recursive call forwards each captured argument unchanged.
            for (int index = 0; index < captures.Length; index++)
            {
                string name = captures[index];
                if (parentClause.Patterns.Any(pattern => pattern is Pattern.Variable variable && variable.Name == name)
                    && ProvesIntegerArgument(parentGuard, name))
                {
                    integerCapture = index + 1;
                    break;
                }
            }
        }

        // beam_ssa_type joins the normal returns of a local callee. The
        // generator may skip bad_generator only if every possible result
        // has a nil tail. The call itself, its effects and any failure stay.
        static bool IsProperProducerBody(Expr expression)
        {
            while (expression is Expr.Sequence { Items: [.., var final] })
            {
                expression = final;
            }

            if (expression is Expr.Case choice)
            {
                return choice.Clauses.Count > 0 && choice.Clauses.All(row => IsProperProducerBody(row.Body));
            }

            if (expression is not Expr.Literal literal)
            {
                return IsProperListValue(expression, []) || IsProperListGeneratorCall(expression);
            }

            Term rest = literal.Value;
            while (rest is Cons cell)
            {
                rest = cell.Tail;
            }

            return rest is Nil;
        }

        bool closedListSource = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && OnLoadFunction is null
            && source is Expr.Call { Module: null, DynamicRemote: false } factory
            && !IsDeclaredNative((factory.Function, factory.Arguments.Count))
            && localFunctions.TryGetValue((factory.Function, factory.Arguments.Count), out var producerDefinition)
            && producerDefinition.Clauses.Count > 0
            && producerDefinition.Clauses.All(row => IsProperProducerBody(row.Body));
        // In a guard conjunction the right-hand test must have succeeded.
        // A successful length/1, unlike is_list/1, rules out improper tails.
        bool measuredSource = SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && OnLoadFunction is null
            && !generator.Strict && appendTail is null && !discarded && comprehension.Qualifiers.Count == 1
            && ReferenceEquals(parentClause.Body, comprehension)
            && source is Expr.Variable formal && formal.Name != VariableScopeNames.Wildcard
            && parentClause.Patterns.OfType<Pattern.Variable>().Any(p => p.Name == formal.Name)
            && parentClause.Guard is Expr.Binary
            {
                Operator: ErlangOperators.AndAlso,
                Right: Expr.Binary
                {
                    Left: Expr.Call { Function: AutoImportNames.Length, DynamicRemote: false, Arguments: [Expr.Variable lengthInput] } measuredList,
                    Right: Expr.Literal { Value: Integer }
                }
            } && ResolvesErlangBif(measuredList) && lengthInput.Name == formal.Name;

        // A length call in an earlier, unconditionally evaluated right
        // hand side must have completed before control reaches this row.
        bool HasCompletedLength(string input)
        {
            if (parentClause.Body is not Expr.Sequence sequence)
            {
                return false;
            }

            bool completed = false;
            foreach (var statement in sequence.Items)
            {
                Expr rhs = statement is Expr.Match binding ? binding.Value : statement;
                if (ReferenceEquals(rhs, comprehension))
                {
                    return completed;
                }

                if (rhs is Expr.Binary { Operator: ErlangOperators.IntegerDivide, Right: var divisor })
                {
                    rhs = divisor;
                }

                if (rhs is Expr.Call { Function: AutoImportNames.Length, DynamicRemote: false, Arguments: [Expr.Variable list] } length
                    && list.Name == input && ResolvesErlangBif(length))
                {
                    completed = true;
                }
            }

            return false;
        }

        bool properSource = provenCells || closedListSource || measuredSource
            || selection is not null && OnLoadFunction is null && source is Expr.Variable listInput && HasCompletedLength(listInput.Name)
            || independent && !discarded && appendTail is null && HasProjectedAppendGenerator(parentClause, comprehension, localFunctions)
            || appendTail is Expr.Literal || hasProvenTupleInput || hasProvenTupleFilterInput || IsProperListGeneratorCall(source)
            || SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && OnLoadFunction is null
                && source is Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, var seedList] } fold
                && IsNilExpression(seedList) && !IsDeclaredNative((fold.Function, 2))
                && localFunctions.TryGetValue((fold.Function, 2), out var collector)
                && GeneralEmitter.IsMemberAccumulator(collector)
            || SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && (source is Expr.List { Tail: null or Expr.Literal { Value: Nil } }
                || source is Expr.Variable provenList && (HasProperListBinding(parentClause, comprehension, provenList.Name)
                    || HasProvenGeneratorInput(
                        lexicalParent,
                        parentClause,
                        comprehension,
                        provenList.Name,
                        localFunctions
                    )
                    || HasDominatingListBinding(
                        parentClause,
                        comprehension,
                        provenList.Name,
                        (value, _) => IsProperListGeneratorCall(value),
                        walkAppendConsumer: true
                    )
                    || ReadDominatingComprehensionValue(parentClause, comprehension, provenList.Name) is
                        Expr.Call { Function: AutoImportNames.TupleToList, Arguments.Count: 1 } unpack && ResolvesErlangBif(unpack)));
        var helper = BuildRecursiveMapping(
            helperName,
            item,
            mapped,
            captures.Select(name => new Pattern.Variable(name)).ToArray(),
            properInput: properSource,
            filter: filter is null ? null : (filter, ComprehensionGuard.IsTest(filter, sourceModule)),
            discardResult: discarded,
            strictGeneratorLocation: generator.Strict ? helperLocation : null,
            invalidSourceLocation: invalidSource,
            appendTail: appendTail,
            orderedFilters: orderedFilters?.Select(qualifier => (
                qualifier.Expression,
                ComprehensionGuard.IsTest(qualifier.Expression, sourceModule),
                qualifier.SourceLine
            )).ToArray()
        ) with
        {
            IsRecursiveListMapper = true,
            CapturedListLengthParameter = appendTail is not Expr.Variable || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
                ? null : ReadCapturedListLength(parentClause, comprehension, captures),
            // Here the result is constructed from a nil base, a recursive call, and optional cons cells.
            HasProperListResult = !discarded && !properSource && appendTail is null,
            RecursiveGenerator = selection is not null || SsaTypeInferenceEnabled && !ModuleOptimizationDisabled && !generator.Strict && !discarded && appendTail is null
                ? comprehension : null,
            MappedReturnTypes = filter is not null && captures.Length == 0 && item is Pattern.Tuple
                ? ReadMappedReturnTypes(ReadListProducerElement(parentClause, comprehension, source), localFunctions) : null,
            HasProvenRecursiveConsInput = provenCells,
            RecursiveIntegerCapture = integerCapture,
            HasProvenRecursiveTupleInput = hasProvenTupleInput,
            HasProvenRecursiveTupleFilterInput = hasProvenTupleFilterInput,
            IsStrictRecursiveListMapper = generator.Strict
        };

        return (recursiveCall, helper, helperLocation);

        // Tuple records use the same field expansion in the parent and in a helper.
        // Keep wildcard initializers and unevaluated defaults in the existing path.
        bool CanUseMappedExpression(Expr expression) => CanUseExpression(expression)
            || ReferenceEquals(expression, mapped)
                && !discarded && !generator.Strict && appendTail is null
                && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                && comprehension.Qualifiers.Count == 1 && source is Expr.Variable
                && item is Pattern.Variable variable && mapped is Expr.Call
                {
                    DynamicRemote: true, Module: ErlangModuleNames.Module, Function: AutoImportNames.Apply,
                    Arguments: [Expr.Variable module, Expr.Literal { Value: Atom }, Expr.List
                    {
                        Tail: null, Items: [Expr.Variable elementName, Expr.Variable capture]
                    }]
                } && variable.Name == elementName.Name && module.Name != variable.Name
                && capture.Name != module.Name && capture.Name != variable.Name
                && parentClause.Patterns.OfType<Pattern.Variable>().Any(p => p.Name == capture.Name)
                && !parentClause.Patterns.OfType<Pattern.Variable>().Any(p => p.Name == module.Name)
                && parentClause.Patterns.SelectMany(Semantics.Variables).Contains(module.Name)
            || !discarded && !generator.Strict && appendTail is null && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                && source is Expr.List { Tail: null } && item is Pattern.Variable && comprehension.Qualifiers.Count == 1
                && ReferenceEquals(expression, mapped) && expression is Expr.Map { Base: null } fresh
                && fresh.Fields.All(field => !field.Exact && field.Key is Expr.Literal { Value: Atom })
            || lexicalElement && (expression is Expr.Block or Expr.Sequence
                || expression is Expr.Match match && IsRecursiveListPattern(match.Pattern))
            || caseElement && expression is Expr.Case choice
                && choice.Clauses.All(branch => branch.Patterns.All(IsRecursiveListPattern)
                    && (branch.Guard is null || ComprehensionGuard.IsTest(branch.Guard, sourceModule)))
            || ifElement && expression is Expr.If conditional
                && conditional.Clauses.All(branch => branch.Patterns.Count == 0
                    && branch.Guard is { } condition && ComprehensionGuard.IsTest(condition, sourceModule))
            // Width and segment operands stay inside the selected item branch.
            // Use the regular binary emitter, including its badarg source line.
            || lexicalElement && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
                && expression is Expr.Bits bits && bits.Segments.All(segment =>
                    segment is
                    {
                        Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit, Endian: BitByteOrders.Big,
                        Signed: false, IsStringLiteral: false, Value: Expr.Variable or Expr.Literal { Value: Integer }
                    }
                    && (segment.Size is null or Expr.Literal { Value: Integer { Value.Sign: > 0 } }))
            || discarded && expression is Expr.Call { DynamicRemote: true }
            || !discarded && expression is Expr.RecordUpdate { Value: Expr.Variable }
            || expression is Expr.RecordConstruction { Wildcard: null } record
                && record.Definition.Fields.All(field => record.Fields.Any(value => value.Name == field.Name)
                    || AttributeLiteral.TryNormalizeConstant(field.Value, out _));

        bool CanUseExpression(Expr expression) => CanUseRecursiveListOperand(expression, localFunctions);
    }

    private bool CanUseRecursiveListOperand(
        Expr expression,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
    ) => expression switch
    {
        Expr.Call { DynamicRemote: false } call => call.Module is not null
            || localFunctions.ContainsKey((call.Function, call.Arguments.Count))
            || ResolveExternalModule(call.Function, call.Arguments.Count) is not null,
        Expr.Apply { Function: Expr.Variable } => true,
        Expr.Variable or Expr.Literal or Expr.Tuple or Expr.List or Expr.Unary or Expr.Binary
            or Expr.RecordAccess or Expr.RecordTest => true,
        _ => false
    };

    // A completed comprehension always returns a proper list. Its mapped
    // value fixes each cell independently of how many filters rejected rows.
    private static bool HasPrecedingTupleProjection(
        Expr source,
        Clause parent,
        Expr.ListComprehension consumer,
        int width,
        Atom? tag
    ) => source is Expr.Variable input && ReadDominatingComprehensionValue(parent, consumer, input.Name)
            is Expr.ListComprehension { Items: [Expr.Tuple tuple] }
        && tuple.Items.Count == width
        && (tag is null || width > 0 && tuple.Items[0] is Expr.Literal marker && tag.Equals(marker.Value));

    private bool HasProvenTupleGenerator(
        Expr source,
        Clause parent,
        Expr.ListComprehension comprehension,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions,
        int arity,
        Atom? tag
    )
    {
        if (HasPrecedingTupleProjection(
            source,
            parent,
            comprehension,
            arity,
            tag
        ))
        {
            return true;
        }

        // A direct local producer has the same success type as its
        // output passed through a unary permutation. Preserve evaluation of
        // the original call, including all effects and exceptional exits.
        if (source is Expr.Call { DynamicRemote: false } producer
            && HasRecursiveTupleListResult(
                producer,
                localFunctions,
                arity,
                tag
            ))
        {
            return true;
        }

        if (HasSortedMappedTupleInput(
            source,
            parent,
            comprehension,
            arity,
            tag
        ))
        {
            return true;
        }

        if (source is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 0 } call)
        {
            if (!localFunctions.TryGetValue((call.Function, 0), out var definition)
                || definition.Clauses is not [{ Guard: null, Patterns: [], Body: var literalBody }])
            {
                return false;
            }

            source = literalBody;
        }

        bool nonempty = false;
        while (source is Expr.List list)
        {
            foreach (Expr element in list.Items)
            {
                if (element is not Expr.Tuple tuple || tuple.Items.Count != arity
                    || tag is not null && (tuple.Items[0] is not Expr.Literal literal || !tag.Equals(literal.Value)))
                {
                    return false;
                }

                nonempty = true;
            }

            // Evaluating a tuple field can call user code or raise. The producer
            // still evaluates those expressions before this helper receives a list.
            source = list.Tail ?? new Expr.Literal(Nil.Value);
        }

        var constants = source is Expr.Variable ? ReadDominatingHelperConstants(parent, comprehension) : null;
        if (!AttributeLiteral.TryNormalizeConstant(source, out Term result, constants))
        {
            return false;
        }

        while (result is Cons cell)
        {
            if (cell.Head is not TupleTerm tuple || tuple.Items.Count != arity
                || tag is not null && !tag.Equals(tuple.Items[0]))
            {
                return false;
            }

            nonempty = true;
            result = cell.Tail;
        }

        return nonempty && result is Nil;
    }

    private static bool CanLiftStrictListComparison(Pattern item, Expr source, Expr? filter)
    {
        return source is Expr.Variable && item is Pattern.Tuple tuple && tuple.Items.All(field => field is Pattern.Variable)
            && filter is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual
                    or ErlangOperators.NumericEqual or ErlangOperators.NumericNotEqual
                    or ErlangOperators.Less or ErlangOperators.LessOrEqual
                    or ErlangOperators.Greater or ErlangOperators.GreaterOrEqual,
                Left: Expr.Variable or Expr.Literal,
                Right: Expr.Variable or Expr.Literal
            };
    }

    private bool TryReadRecursiveListFilter(
        IReadOnlyList<ComprehensionQualifier> qualifiers,
        out Expr? filter
    )
    {
        filter = null;
        if (qualifiers.Count == 1)
        {
            return true;
        }

        if (qualifiers is [_, ComprehensionQualifier.Filter single])
        {
            filter = single.Expression;

            return true;
        }

        var guards = qualifiers.Skip(1).OfType<ComprehensionQualifier.Filter>().ToArray();
        if (guards.Length != qualifiers.Count - 1
            || guards.Any(guard => !ComprehensionGuard.IsTest(guard.Expression, sourceModule)))
        {
            return false;
        }

        // The contiguous guard tests share one protected generator clause. Keep ordinary
        // filter expressions on their existing path, which preserves their bad_filter errors.
        filter = guards[^1].Expression;
        for (int index = guards.Length - 2; index >= 0; index--)
        {
            filter = new Expr.Binary(ErlangOperators.AndAlso, guards[index].Expression, filter);
        }

        return true;
    }

    private bool IsDiscardedListEffect(Expr.ListComprehension comprehension)
    {
        if (comprehension is not
            {
                Items: [var effect],
                Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: var pattern, Source: var source }]
            })
        {
            return false;
        }

        if (source is not Expr.Variable && !IsComputedDiscardedListSource(source))
        {
            return false;
        }

        if (effect is Expr.Binary { Operator: ErlangOperators.Send } && SsaTypeInferenceEnabled && !ModuleOptimizationDisabled)
        {
            return pattern is Pattern.Tuple && IsRecursiveListPattern(pattern);
        }

        if (effect is Expr.Call { DynamicRemote: false } or Expr.Apply { Function: Expr.Variable })
        {
            return pattern is Pattern.Variable || pattern is Pattern.Tuple && IsRecursiveListPattern(pattern);
        }

        // The result is ignored, but the comparison and the right hand
        // side of andalso belong to the same accepting generator clause.
        if (SsaTypeInferenceEnabled && !ModuleOptimizationDisabled
            && pattern is Pattern.Variable head && head.Name != VariableScopeNames.Wildcard
            && source is Expr.Call { DynamicRemote: false, Function: AutoImportNames.MapGet, Arguments.Count: 2 } lookup
            && ResolvesErlangBif(lookup)
            && effect is Expr.Binary
            {
                Operator: ErlangOperators.AndAlso,
                Left: Expr.Binary
                {
                    Operator: ErlangOperators.ExactNotEqual,
                    Left: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument] },
                    Right: Expr.Literal
                },
                Right: Expr.Call
                {
                    DynamicRemote: false, Arguments: [
                    Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Literal, Right: Expr.Variable input }]
                }
            }
            && input.Name == head.Name && argument.Name == head.Name)
        {
            return true;
        }

        if (IsDiscardedLexicalListEffect(comprehension))
        {
            return true;
        }

        // The result of a checked dynamic call is unused, but the call, short circuit
        // and relaxed pattern skip must still run in the recursive helper.
        return source is Expr.Variable && pattern is Pattern.Tuple && IsRecursiveListPattern(pattern) && effect is Expr.Binary
        {
            Operator: ErlangOperators.OrElse,
            Left: Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual,
                Left: Expr.Variable receiver,
                Right: Expr.Literal { Value: Atom }
            },
            Right: Expr.Call
            {
                DynamicRemote: true, Arguments: [Expr.Variable receiverCall, Expr.Literal { Value: Atom }, Expr.List { Tail: null }]
            }
        } && receiver.Name == receiverCall.Name;
    }

    private bool IsDiscardedLexicalListEffect(Expr.ListComprehension comprehension)
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || comprehension is not
            {
                Items: [var effect and (Expr.Block or Expr.Sequence)],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: var pattern, Source: Expr.Variable
                }]
            }
            || pattern is not Pattern.Variable && (pattern is not Pattern.Tuple || !IsRecursiveListPattern(pattern)))
        {
            return false;
        }

        // The accepting helper executes this block before its tail transfer.
        // Branch locals stay in the block and only enclosing references are captured.
        return LocalFunctionEntries.Walk(effect).All(expression => expression is not
            (Expr.Fun or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension
            or Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe or Expr.Case
            or Expr.Apply { Function: not Expr.Variable } or Expr.Call { DynamicRemote: true }));
    }

    private static bool IsComputedDiscardedListSource(Expr source) =>
        source is Expr.Call { DynamicRemote: false }
            or Expr.RecordAccess { Value: Expr.Variable }
            or Expr.List { Items.Count: >= 2 };

    private static bool IsProperListGeneratorCall(Expr expression) => expression is Expr.Call
    {
        DynamicRemote: false,
        Arguments.Count: 1
    } call && (call is
    {
        Module: ListModuleNames.Module,
        Function: ListModuleNames.Reverse or ListModuleNames.Sort or ListModuleNames.UniqueSort
            or ListModuleNames.Flatten or ListModuleNames.DropLast
    }
        || call is { Module: "maps", Function: "keys" or "values" or "to_list" });

    private bool ProvesIntegerArgument(Expr guard, string name) => guard switch
    {
        Expr.Call
        {
            Function: AutoImportNames.IsInteger, DynamicRemote: false, Arguments: [Expr.Variable variable]
        } test => variable.Name == name && ResolvesErlangBif(test),
        Expr.Binary { Operator: ErlangOperators.AndAlso } both =>
            ProvesIntegerArgument(both.Left, name) || ProvesIntegerArgument(both.Right, name),
        Expr.GuardAlternatives { Items.Count: > 0 } alternatives =>
            alternatives.Items.All(item => ProvesIntegerArgument(item, name)),
        _ => false
    };

    private static Expr? ReadListProducerElement(Clause clause, Expr.ListComprehension consumer, Expr source) =>
        ReadListProducerElement(
            clause,
            consumer,
            source,
            out _
        );

    private static Expr? ReadListProducerElement(
        Clause clause,
        Expr.ListComprehension consumer,
        Expr source,
        out Pattern? singleGenerator
    )
    {
        singleGenerator = null;
        // Only the unary list operations preserve the element set without
        // introducing a callback or another tail.
        while (source is Expr.Call
            {
                Module: "lists", Function: "sort" or "reverse", DynamicRemote: false, Arguments: [var input]
            })
        {
            source = input;
        }

        if (source is not Expr.Variable binding
            || ReadDominatingComprehensionValue(clause, consumer, binding.Name) is not Expr.ListComprehension
            {
                Items: [var value], Qualifiers: [ComprehensionQualifier.Generator generator, ..]
            } producer)
        {
            return null;
        }

        if (producer.Qualifiers.Skip(1).All(qualifier => qualifier is ComprehensionQualifier.Filter))
        {
            singleGenerator = generator.Pattern;
        }

        while (value is Expr.Block or Expr.Sequence { Items.Count: > 0 })
        {
            value = value is Expr.Block block ? block.Body : ((Expr.Sequence)value).Items[^1];
        }

        return value;
    }

    private static bool HasConsComprehensionInput(Clause clause, Expr.ListComprehension consumer, Expr source)
    {
        Expr? value = ReadListProducerElement(
            clause,
            consumer,
            source,
            out Pattern? generator
        );

        return value is Expr.List { Items.Count: > 0 }
            || value is Expr.Variable cell && generator is AliasPattern alias
                && IsRetainedConsAlias(alias, cell.Name);
    }

    private static bool IsRetainedConsAlias(AliasPattern alias, string name)
    {
        return Matches(alias.Left, alias.Right) || Matches(alias.Right, alias.Left);

        bool Matches(Pattern binding, Pattern shape) => binding is Pattern.Variable whole
            && whole.Name == name && whole.Name != VariableScopeNames.Wildcard
            && shape is Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }
            && head.Name != whole.Name && tail.Name != whole.Name
            && (head.Name != tail.Name || head.Name == VariableScopeNames.Wildcard);
    }

    private static bool IsRecursiveTupleGeneratorAlias(AliasPattern alias) => alias switch
    {
        { Left: Pattern.Variable { Name: not VariableScopeNames.Wildcard }, Right: Pattern.Tuple tuple } =>
            IsRecursiveListPattern(tuple),
        { Left: Pattern.Tuple tuple, Right: Pattern.Variable { Name: not VariableScopeNames.Wildcard } } =>
            IsRecursiveListPattern(tuple),
        _ => false
    };

    private static bool IsListAliasProjection(Expr expression) => expression switch
    {
        Expr.Variable or Expr.Literal => true,
        Expr.Tuple tuple => tuple.Items.All(IsListAliasProjection),
        _ => false
    };

    private static bool CanLiftNestedListAlias(Pattern pattern)
    {
        // Each name is bound by this generator alone. The alias remains part of the
        // accepting pattern, so a rejected head takes the same recursive skip clause.
        var names = new HashSet<string>(StringComparer.Ordinal);

        return Matches(pattern);

        bool Matches(Pattern item) => item switch
        {
            Pattern.Variable { Name: VariableScopeNames.Wildcard } => true,
            Pattern.Variable variable => names.Add(variable.Name),
            Pattern.Literal => true,
            Pattern.Tuple tuple => tuple.Items.All(Matches),
            Pattern.List list => list.Items.All(Matches) && (list.Tail is null || Matches(list.Tail)),
            AliasPattern
            {
                Left: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                Right: Pattern.Tuple shape
            } => Matches(binding) && Matches(shape),
            AliasPattern
            {
                Left: Pattern.Tuple shape,
                Right: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding
            } => Matches(binding) && Matches(shape),
            _ => false
        };
    }

    // beam_core_to_ssa:get_match builds tuple fields using new_vars/3,
    // which prepends fresh numbers. The free-variable ordset then visits
    // the projected fields in reverse order, after the incoming arguments.
    private static string[]? OrderProjectedMapperCaptures(
        Clause parent,
        Expr.ListComprehension query,
        IReadOnlyList<string> environment
    )
    {
        if (environment.Count < 2 || query is not
            {
                Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Variable head }],
                Items: [Expr.Call { DynamicRemote: false } call]
            } || call.Arguments.Count != environment.Count + 1
            || !environment.Append(head.Name).ToHashSet(StringComparer.Ordinal)
                .SetEquals(call.Arguments.OfType<Expr.Variable>().Select(argument => argument.Name)))
        {
            return null;
        }

        var pending = environment.ToHashSet(StringComparer.Ordinal);
        var ordered = new List<string>();
        foreach (var pattern in parent.Patterns)
        {
            TakeBinding(pattern);
        }

        foreach (var pattern in parent.Patterns)
        {
            TakeFields(pattern);
        }

        // A preceding generator result and a destructured match in this
        // sequence dominate the use. Do not cross an alternative branch.
        if (pending.Count != 0)
        {
            foreach (var sequence in LocalFunctionEntries.Walk(parent.Body).OfType<Expr.Sequence>())
            {
                int index = Array.FindIndex(sequence.Items.ToArray(), item =>
                    ReferenceEquals(item, query) || item is Expr.Match match && ReferenceEquals(match.Value, query));
                if (index < 0)
                {
                    continue;
                }

                foreach (var item in sequence.Items.Take(index).OfType<Expr.Match>())
                {
                    if (item.Value is Expr.ListComprehension)
                    {
                        TakeBinding(item.Pattern);
                    }

                    TakeFields(item.Pattern);
                }

                break;
            }
        }

        return pending.Count == 0 && ordered.Count == environment.Count ? ordered.ToArray() : null;

        void TakeBinding(Pattern pattern)
        {
            if (pattern is Pattern.Variable variable && pending.Remove(variable.Name))
            {
                ordered.Add(variable.Name);
            }
            else if (pattern is AliasPattern alias)
            {
                TakeBinding(alias.Left);
                TakeBinding(alias.Right);
            }
        }

        void TakeFields(Pattern pattern)
        {
            switch (pattern)
            {
                case AliasPattern alias:
                    TakeFields(alias.Left);
                    TakeFields(alias.Right);
                    break;
                case Pattern.Tuple tuple:
                    foreach (var field in tuple.Items.Reverse())
                    {
                        TakeBinding(field);
                    }

                    foreach (var field in tuple.Items)
                    {
                        TakeFields(field);
                    }

                    break;
                case MapPattern { Fields: [{ Key: Expr.Literal, Value: var value }] }:
                    TakeBinding(value);
                    TakeFields(value);
                    break;
            }
        }
    }

    // A relaxed generator skips non-maps, absent keys and failed guards.
    // An alias keeps the original map alive until the row has been accepted.
    private sealed record MapListSelection(Atom? Key, Term? Expected, string? Capture);

    private static MapListSelection? ReadMapListSelection(Expr.ListComprehension query)
    {
        if (query is not
            {
                Items: [Expr.Variable result],
                Qualifiers: [ComprehensionQualifier.Generator { Strict: var strict, Pattern: var item }, ..]
            } || result.Name == VariableScopeNames.Wildcard)
        {
            return null;
        }

        if (item is MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Pattern.Variable value }] }
            && query.Qualifiers.Count == 1 && value.Name == result.Name)
        {
            return new(key, null, null);
        }

        if (strict)
        {
            return null;
        }

        if (item is MapPattern { Fields: [{ Key: Expr.Variable dynamicKey, Value: Pattern.Variable selectedValue }] }
            && query.Qualifiers.Count == 1 && selectedValue.Name == result.Name && dynamicKey.Name != result.Name)
        {
            return new(null, null, dynamicKey.Name);
        }

        var map = item switch
        {
            AliasPattern { Left: Pattern.Variable left, Right: MapPattern right } when left.Name == result.Name => right,
            AliasPattern { Left: MapPattern left, Right: Pattern.Variable right } when right.Name == result.Name => left,
            _ => null
        };
        if (map is { Fields: [] } && query.Qualifiers.Count == 1)
        {
            return new(null, null, null);
        }

        if (map is not { Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: var pattern }] })
        {
            return null;
        }

        if (query.Qualifiers.Count == 1 && pattern is Pattern.Literal { Value: Atom } constant)
        {
            return new(field, constant.Value, null);
        }

        if (pattern is Pattern.Variable projected && projected.Name != result.Name
            && projected.Name != VariableScopeNames.Wildcard
            && query.Qualifiers is [_, ComprehensionQualifier.Filter
            {
                Expression: Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual,
                    Left: Expr.Variable selected,
                    Right: Expr.Variable expected
                }
            }]
            && selected.Name == projected.Name && expected.Name != result.Name && expected.Name != projected.Name)
        {
            return new(field, null, expected.Name);
        }

        return null;
    }

    private static bool IsRecursiveListPattern(Pattern pattern) => pattern switch
    {
        Pattern.Variable or Pattern.Literal => true,
        Pattern.Tuple tuple => tuple.Items.All(IsRecursiveListPattern),
        Pattern.List list => list.Items.All(IsRecursiveListPattern) && (list.Tail is null || IsRecursiveListPattern(list.Tail)),
        _ => false
    };

    private sealed record DelayedGenerator(
        FunctionDefinition LexicalOwner,
        Pattern.Variable Captured,
        Pattern.Variable Size,
        Pattern.Variable Element,
        Atom Tag,
        Integer EmptyKey,
        Term EmptyValue,
        Integer SingleKey,
        bool SingleTuple,
        Expr.Fun Singleton,
        Expr.Call WrapSingle,
        Expr.Binary Adjust,
        Expr.Call Produce,
        Expr.Call Map,
        Expr.Fun Nested,
        Expr.Call WrapElement,
        Expr.Call Finish
    );

    private sealed record DelayedChoices(
        Integer Base,
        Expr.Call[] Leaves,
        Expr.Call Combine,
        Expr.Call Choose,
        Atom RecurKey,
        Expr.Call Scalar,
        Expr.Call WrapScalar,
        DelayedGenerator[] Arms
    );

    private readonly Dictionary<(string Name, int Arity), DelayedChoices> delayedChoices = [];
    private readonly Dictionary<(string Name, int Arity), DelayedGenerator> delayedGenerators = [];

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)? ExtractDelayedGenerators(
        FunctionDefinition function,
        BeamSourceLocation location,
        HashSet<(string Name, int Arity)> declared,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> definitions
    )
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || OnLoadFunction is not null
            || IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
            || function.Clauses is not [
            {
                Guard: null, Patterns: [Pattern.Variable seed, Pattern.Literal { Value: Integer start }],
                Body: Expr.Call { Arguments: [Expr.List { Tail: null, Items: [Expr.Call { Arguments: [Expr.Variable input] }, _, ..] } leaves] } combine
            },
            {
                Guard: null, Patterns: [Pattern.Variable outer, Pattern.Variable size],
                Body: Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable source] } choose,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom again }],
                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable carried, Expr.Literal constant] } recur
                    },
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom scalar }],
                        Body: Expr.Call { Arguments: [Expr.Variable dimension, Expr.Call { Arguments: [] } value] } wrap
                    }, _, _, _, _, _, _]
                } decision
            }]
            || !DistinctBindings(seed) || seed.Name != input.Name || !DistinctBindings(outer, size)
            || size.Name != source.Name || size.Name != dimension.Name || outer.Name != carried.Name
            || !start.Equals(constant.Value) || recur.Function != function.Name || scalar.Equals(again)
            || leaves.Items.Skip(1).Any(expr => expr is not Expr.Call { Arguments: [] })
            || !Ordinary(combine) || !Ordinary(value) || !Ordinary(wrap)
            || leaves.Items.Cast<Expr.Call>().Any(call => !Ordinary(call)) || choose.Module is not null || !Ordinary(choose))
        {
            return null;
        }

        // A generator reserves its letrec ordinal before Core visits closures
        // in its expression. The selector arms below admit no other definitions.
        var ordinals = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
        foreach (var expression in OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Core))
        {
            if (!ordinals.TryAdd(expression, ordinals.Count))
            {
                return null;
            }

            if (expression is Expr.ListComprehension list)
            {
                foreach (var nested in list.Items.SelectMany(item => OrderedLocalDefinitions(item, ListComprehensionOrder.Core)))
                {
                    if (!ordinals.TryAdd(nested, ordinals.Count))
                    {
                        return null;
                    }
                }
            }
        }

        var groups = decision.Clauses.Skip(2).Chunk(3).ToArray();
        if (groups.Any(rows => rows[0].Patterns is not [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, _] }]))
        {
            return null;
        }

        var helpers = new List<(FunctionDefinition Function, BeamSourceLocation Location)>();
        var arms = new List<DelayedGenerator>();
        var replacements = new Dictionary<Expr, Expr>(ReferenceEqualityComparer.Instance);
        foreach (var rows in groups.OrderBy(
            group => ((Pattern.Literal)((Pattern.Tuple)group[0].Patterns[0]).Items[0]).Value,
            Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true))
        ))
        {
            if (rows is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Literal { Value: Integer zero }] }],
                    Body: var empty
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal first, Pattern.Literal { Value: Integer one }] }],
                    Body: var single
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal second, Pattern.Variable count] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable values, Value: Expr.Call
                            {
                                Module: null, Arguments: [
                            Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable initial, Right: Expr.Literal { Value: Integer } } adjust,
                            Expr.Variable slots]
                            } produce
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.ListComprehension
                            {
                                Items: [Expr.Call
                                {
                                    Arguments: [Expr.Fun
                                    {
                                        SelfName: null, Clauses: [
                                        { Guard: null, Patterns: [], Body: Expr.Call { Arguments: [Expr.Variable arg, Expr.Variable current] } deferred }
                            ]
                                    } lazy]
                                } wrapItem],
                                Qualifiers: [ComprehensionQualifier.Generator
                                {
                                    Strict: false, Pattern: Pattern.Variable item, Source: Expr.Variable elements
                                } generator]
                            } comprehension]
                        } finish]
                    }
                }]
                || !tag.Equals(first.Value) || !tag.Equals(second.Value) || zero.Value >= one.Value
                || !AttributeLiteral.TryNormalizeConstant(empty, out var emptyValue)
                || !DistinctBindings([outer, size, count, values, item]) || values.Name != elements.Name || initial.Name != size.Name
                || count.Name != slots.Name || arg.Name != outer.Name || current.Name != item.Name
                || !Ordinary(produce) || !Ordinary(finish) || !Ordinary(wrapItem) || !Ordinary(deferred)
                || !definitions.TryGetValue((produce.Function, 2), out var producer)
                || producer.Clauses.Any(row => !IsProperListValue(row.Body, []))
                || !ordinals.TryGetValue(comprehension, out int core) || !ordinals.TryGetValue(lazy, out int nestedOrdinal))
            {
                return null;
            }

            var singleValue = single switch
            {
                Expr.List { Tail: null, Items: [var element] } => element,
                Expr.Tuple { Items: [var element] } => element,
                _ => null
            };
            if (singleValue is not Expr.Call
                {
                    Arguments: [Expr.Fun
                    {
                        SelfName: null, Clauses: [
                            {
                                Guard: null, Patterns: [], Body: Expr.Call
                                {
                                    Arguments: [Expr.Variable outside,
                    Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable bound, Right: Expr.Literal { Value: Integer } }]
                                } action
                            }
            ]
                    } singleton]
                } wrapSingle
                || outside.Name != outer.Name || bound.Name != size.Name || !Ordinary(action) || !Ordinary(wrapSingle)
                || !ordinals.TryGetValue(singleton, out int singleOrdinal))
            {
                return null;
            }

            string name = MappingName(
                function.Name,
                function.Arity,
                core,
                arms.Count
            );
            if (declared.Contains((name, 2)))
            {
                return null;
            }

            int line = generator.GeneratorLine != 0 ? generator.GeneratorLine
                : comprehension.PreprocessorLine != 0 ? comprehension.PreprocessorLine : comprehension.Source?.Line ?? location.Line;
            var helperLocation = new BeamSourceLocation(generator.GeneratorFile ?? comprehension.PreprocessorFile ?? location.File, line);
            var call = new Expr.Call(null, name, [elements, new Expr.Variable(outer.Name)])
            {
                SourceLine = helperLocation.Line,
                PreprocessorFile = helperLocation.File
            };
            var closure = lazy with { CoreOrdinal = nestedOrdinal };
            var direct = singleton with { CoreOrdinal = singleOrdinal };
            var mapped = wrapItem with { Arguments = [closure] };
            var helper = BuildRecursiveMapping(
                name,
                item,
                mapped,
                [outer],
                properInput: true
            ) with
            { HasProperListResult = true, IsRecursiveListMapper = true };
            helpers.Add((helper, helperLocation));
            replacements.Add(comprehension, call);
            replacements.Add(singleton, direct);
            arms.Add(new(
                function,
                outer,
                size,
                item,
                tag,
                zero,
                emptyValue,
                one,
                single is Expr.Tuple,
                direct,
                wrapSingle,
                adjust,
                produce,
                call,
                closure,
                mapped,
                finish
            ));
        }

        if (arms[0].Tag.Equals(arms[1].Tag) || !ClosedChoice(
            choose,
            again,
            scalar,
            arms
        ))
        {
            return null;
        }

        var parent = function with
        {
            Clauses = function.Clauses.Select(row => row with
            {
                Body = BeamTargetedInlining.Rewrite(
                    row.Body,
                    expr => expr,
                    rewriteScope: expr => replacements.GetValueOrDefault(expr)
                )
            }).ToArray()
        };
        var signature = (function.Name, function.Arity);
        delayedChoices.Add(signature, new(
            start,
            leaves.Items.Cast<Expr.Call>().ToArray(),
            combine,
            choose,
            again,
            value,
            wrap,
            arms.ToArray()
        ));
        var order = new List<(string Name, int? Arity)>();
        foreach (var arm in arms.AsEnumerable().Reverse())
        {
            var key = (arm.Map.Function, 2);
            declared.Add(key);
            delayedGenerators.Add(key, arm);
            order.Add((AnonymousClosureName(function, arm.Singleton.CoreOrdinal!.Value), null));
            order.Add(key);
        }

        recursiveDefinitionOrder.Add(signature, order.ToArray());
        hasMixedRecursiveDefinitions = true;

        return (parent, helpers);

        bool Ordinary(Expr.Call call) => !call.DynamicRemote && (call.Module is not null && call.Module != ErlangModuleNames.Module
            || call.Module is null && definitions.ContainsKey((call.Function, call.Arguments.Count))
                && !IsDeclaredNative((call.Function, call.Arguments.Count)));

        bool ClosedChoice(
            Expr.Call selector,
            Atom left,
            Atom right,
            List<DelayedGenerator> choices
        )
        {
            var expected = new HashSet<Atom> { left, right };
            var tags = choices.Select(arm => arm.Tag).ToHashSet();
            if (definitions[(selector.Function, 1)].Clauses is not [{ Body: Expr.Case select }])
            {
                return false;
            }

            foreach (var row in select.Clauses)
            {
                if (row.Body is Expr.Literal { Value: Atom value } && expected.Contains(value))
                {
                    continue;
                }

                if (row.Body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom type }, Expr.Call { Module: null } numeric] }
                    || !tags.Contains(type) || !Ordinary(numeric)
                    || definitions[(numeric.Function, numeric.Arguments.Count)].Clauses.Any(clause => clause.Body is not Expr.Binary
                    {
                        Operator: ErlangOperators.Minus or ErlangOperators.Plus or ErlangOperators.Multiply
                    }))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private sealed partial class GeneralEmitter
    {
        internal static bool ReadSingletonAlias(AliasPattern alias, string name) =>
            TryReadPatternAlias(alias, out var binding, out var shape) && binding.Name == name
            && shape is Pattern.List { Items: [var head], Tail: { } tail }
            && IsEffectWildcard(head) && IsEffectWildcard(tail);

        private void EmitSingletonTraversal(FunctionDefinition function, SingletonTraversal plan)
        {
            int outer = entries[(plan.Outer, 2)];
            int inner = entries[(plan.Inner, 4)];
            int empty = Label();
            int invalid = Label();
            int skip = Label();
            int next = Label();
            int arity = function.Arity;
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                arity,
                XRegisterTag,
                0
            );
            owner.EmitTupleCheck(arity, 2, skip);
            if (function.Name == plan.Outer)
            {
                EmitFrameAllocation(3, 3);
                SaveOutgoingX(0, 1);
                SaveOutgoingX(1, 2);
                owner.EmitTuplePart(2, 0, 0);
                EmitSavedTupleField(
                    XRegisterTag,
                    2,
                    1,
                    0
                );
                owner.EmitConstant(plan.Member, 1);
                owner.EmitCallLine(plan.Produce, location);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
                owner.EmitNonemptyList(0, next);
                owner.Op(GetTail, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                ReloadOutgoingY(2, 0);
                var at = EmitBranchCall(plan.Read, CallLocation(plan.Produce, location));
                ReloadOutgoingY(0, 3);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                EmitTailLocal(inner, 4, 3);
                Mark(next);
                ReloadOutgoingY(2, 1);
                ReloadOutgoingY(1, 0);
                EmitTailLocal(outer, 2, 3);
                Mark(skip);
                EmitTailLocal(outer, 2, null);
                owner.EmitMappingEnd(empty, invalid, at == location ? null : location);

                return;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 6);
            owner.EmitClosureHeap(1, 5, 1);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(1, 5);
            EmitSavedTupleField(
                XRegisterTag,
                4,
                0,
                1
            );
            // The lifted fun still belongs to the original Erlang function.
            var previous = parentFunction;
            try
            {
                parentFunction = plan.Owner;
                EmitMonitorClosure(plan.Predicate, new Dictionary<string, int>(StringComparer.Ordinal) { [plan.Capture] = 3 });
            }
            finally
            {
                parentFunction = previous;
            }
            owner.EmitTuplePart(4, 1, 1);
            var after = EmitBranchCall(plan.Consume, location);
            SaveOutgoingX(0, 0);
            owner.EmitNonemptyList(0, next);
            Reload();
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                5
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 2);
            if (after != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitFieldCall(4, inner);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);

            Mark(next);
            Reload();
            EmitTailLocal(inner, 4, 6);
            Mark(skip);
            EmitTailLocal(inner, 4, null);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.MoveToX0(XRegisterTag, 2);
            EmitTailLocal(outer, 2, null);
            Mark(invalid);
            owner.EmitListMappingError(1, 0, ErlangErrorReasons.BadGenerator);

            void Reload()
            {
                ReloadOutgoingY(3, 3);
                ReloadOutgoingY(4, 2);
                ReloadOutgoingY(5, 1);
                ReloadOutgoingY(2, 0);
            }
        }

        private bool TryEmitDelayedGenerators(FunctionDefinition function)
        {
            if (recursiveClosure is not null)
            {
                return false;
            }

            var source = owner.layoutProbeSource ?? owner;
            var signature = (function.Name, function.Arity);
            if (source.singletonTraversals.TryGetValue(signature, out var traversal))
            {
                EmitSingletonTraversal(function, traversal);

                return true;
            }

            if (source.delayedGenerators.TryGetValue(signature, out var helper))
            {
                EmitDelayedGenerator(helper);

                return true;
            }

            if (!source.delayedChoices.TryGetValue(signature, out var plan))
            {
                return false;
            }

            int select = Label();
            owner.Op(ExactEqualTest, LabelTag, select);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Base);
            int slots = plan.Leaves.Length - 1;
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, slots);
            var at = location;
            for (int index = 0; index < plan.Leaves.Length; index++)
            {
                at = EmitBranchCall(plan.Leaves[index], at);
                if (index < slots)
                {
                    SaveOutgoingX(0, slots - 1 - index);
                }
            }

            EmitOwnedRecordHeap(plan.Leaves.Length * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int slot = 0; slot < slots; slot++)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, 0);
            }

            EmitBranchTail(plan.Combine, slots, at);
            Mark(select);
            int other = Label();
            int atom = Label();
            int scalar = Label();
            EmitBranchFrame(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(plan.Choose, location);
            owner.Op(IsTuple, LabelTag, atom);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(1, plan.Arms[1].Tag.Name, other);
            EmitDelayedChoice(plan.Arms[1], at);
            Mark(other);
            EmitDelayedChoice(plan.Arms[0], at);
            Mark(atom);
            EmitConfigurationAtomTest(plan.RecurKey, scalar);
            owner.EmitConstant(plan.Base, 1);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entries[signature]), 2, 2);
            Mark(scalar);
            CompactCallSlots(new Dictionary<string, int> { [plan.Arms[0].Size.Name] = 0 }, 2);
            at = EmitBranchCall(plan.Scalar, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(plan.WrapScalar, 1, at);

            return true;
        }

        private void EmitDelayedChoice(DelayedGenerator arm, BeamSourceLocation previous)
        {
            int one = Label();
            int empty = Label();
            int several = Label();
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.Operand(LabelTag, several);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(arm.EmptyKey);
            owner.Operand(LabelTag, empty);
            owner.LiteralOperand(arm.SingleKey);
            owner.Operand(LabelTag, one);
            Mark(one);
            EmitDelayedClosure(arm, false);
            EmitRangeTrim(2, 0);
            EmitBranchCall(arm.WrapSingle, previous);
            EmitOwnedRecordHeap(arm.SingleTuple ? 2 : ConsHeapWords, 1);
            if (arm.SingleTuple)
            {
                owner.EmitTupleHeader(XRegisterTag, 1, 0);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            }

            owner.EmitFrameReturn(0);
            Mark(empty);
            owner.EmitConstant(arm.EmptyValue, 0);
            owner.EmitFrameReturn(2);
            Mark(several);
            owner.EmitArithmeticLine(arm.Adjust.SourceLine, ref previous);
            EmitCheckedArithmetic(arm.Adjust.Operator, 1);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(((Expr.Literal)arm.Adjust.Right).Value);
            owner.Operand(XRegisterTag, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 1);
            var at = EmitBranchCall(arm.Produce, previous);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 0);
            at = EmitBranchCall(arm.Map, at);
            EmitBranchTail(arm.Finish, 0, at);
        }

        private void EmitDelayedClosure(DelayedGenerator plan, bool nested)
        {
            var previousOwner = parentFunction;
            var previous = variables;
            var order = entryCaptureOrder;
            parentFunction = plan.LexicalOwner;
            string second = nested ? plan.Element.Name : plan.Size.Name;
            var positions = new Dictionary<string, int> { [plan.Captured.Name] = 1, [second] = 0 };
            entryCaptureOrder = new Dictionary<string, int> { [plan.Captured.Name] = 0, [second] = 1 };
            variables = nested ? new(StringComparer.Ordinal) : positions;
            EmitGeneralClosure(
                nested ? plan.Nested : plan.Singleton,
                heapChecked: nested,
                captureRegisters: nested ? positions : null
            );
            entryCaptureOrder = order;
            variables = previous;
            parentFunction = previousOwner;
        }

        private void EmitDelayedGenerator(DelayedGenerator plan)
        {
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(2, 2, 1);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitDelayedClosure(plan, true);
            var at = EmitBranchCall(plan.WrapElement, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(plan.Map, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(empty);
            // Every incoming producer result has been proved proper and each
            // recursive step consumes exactly one cons cell.
            owner.instructions.WriteByte(Return);
        }
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMappedConstructors(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Arity != 1 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 1)))
            {
                return false;
            }

            if (function.IsRecursiveListMapper)
            {
                return TryEmitFreshMapMapper(function);
            }

            if (function.Clauses.Count < 2)
            {
                return false;
            }

            var branches = new SortedDictionary<Atom, Action>(MapKeyOrder);
            bool dynamicRow = false;
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Pattern.List { Items: [Pattern.Literal { Value: Atom key }], Tail: null }],
                        Body: Expr.Sequence sequence
                    } || branches.ContainsKey(key))
                {
                    return false;
                }

                var scope = new Dictionary<string, Term>(StringComparer.Ordinal);
                if (sequence.Items is [Expr.Call { Arguments: [] } action,
                        Expr.Match { Pattern: Pattern.Variable prefix, Value: var initial },
                        Expr.Match
                    {
                        Pattern: Pattern.Variable list,
                        Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [var input] } call
                    },
                        Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom tag },
                            Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] }]
                    }]
                    && DistinctBindings(prefix, list) && a.Name == prefix.Name && b.Name == list.Name
                    && AttributeLiteral.TryNormalizeConstant(initial, out Term fixedValue)
                    && AttributeLiteral.TryNormalizeConstant(input, out Term source) && TryResolveOrdinaryCallTarget(action, out _)
                    && localFunctions.TryGetValue((call.Function, 1), out var helper) && helper.IsRecursiveListMapper
                    && entries.ContainsKey((call.Function, 1)))
                {
                    dynamicRow = true;
                    branches.Add(
                        key,
                        () =>
                    {
                        EmitFrameAllocation(0, 0);
                        var at = EmitBranchCall(action, location);
                        owner.EmitConstant(source, 0);
                        EmitBranchCall(call, at);
                        EmitOwnedRecordHeap(6, 1);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(fixedValue);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(tag);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitFrameReturn(0);
                    }
                    );
                    continue;
                }

                foreach (var item in sequence.Items.SkipLast(1))
                {
                    if (item is not Expr.Match { Pattern: Pattern.Variable variable } match || IsWildcard(variable)
                        || !AttributeLiteral.TryNormalizeConstant(match.Value, out Term constant, scope) || !scope.TryAdd(variable.Name, constant))
                    {
                        return false;
                    }
                }

                if (sequence.Items.Count == 0 || !AttributeLiteral.TryNormalizeConstant(sequence.Items[^1], out Term result, scope))
                {
                    return false;
                }

                branches.Add(key, () =>
                {
                    owner.EmitConstant(result, 0);
                    owner.instructions.WriteByte(Return);
                });
            }

            if (!dynamicRow)
            {
                return false;
            }

            var targets = branches.Keys.Reverse().ToDictionary(key => key, _ => Label());
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(SelectValue, XRegisterTag, 1);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, targets.Count * 2);
            foreach (var key in branches.Keys)
            {
                owner.LiteralOperand(key);
                owner.Operand(LabelTag, targets[key]);
            }

            foreach (var (key, emit) in branches.Reverse())
            {
                Mark(targets[key]);
                owner.EmitNilTest(XRegisterTag, 2, failure);
                emit();
            }

            return true;
        }

        private bool TryEmitFreshMapMapper(FunctionDefinition function)
        {
            if (function.IsStrictRecursiveListMapper || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable item], Tail: Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.Map { Base: null, Fields.Count: > 0 } map],
                        Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable cursor] } recur
                    }
                },
                { Guard: null, Patterns: [Pattern.Variable empty], Body: Expr.Variable result }]
                || !DistinctBindings(item, tail) || !DistinctBindings(empty) || empty.Name != result.Name
                || tail.Name != cursor.Name || recur.Function != function.Name || !entries.ContainsKey((function.Name, 1)))
            {
                return false;
            }

            // Only pure constructor trees can be scheduled tail first. The
            // operand of each folded literal is delayed until its consumer.
            var writes = new List<Action>();
            var fields = new SortedDictionary<Atom, Action>(MapKeyOrder);
            int words = 0;
            int live = 2;
            foreach (var field in map.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } } || fields.ContainsKey(key)
                    || Plan(field.Value, live) is not { } value)
                {
                    return false;
                }

                if (field.Value is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(field.Value, out _))
                {
                    live++;
                }

                fields.Add(key, value);
            }

            if (words == 0)
            {
                return false;
            }

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, 1, words);
            EmitFrameInitialization(0, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            foreach (var write in writes)
            {
                write();
            }

            EmitMapInstruction(
                false,
                0,
                null,
                live,
                fields.Count,
                0,
                YRegisterTag
            );
            foreach (var (key, value) in fields)
            {
                owner.LiteralOperand(key);
                value();
            }

            EmitBranchCall(recur, location);
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            EmitRecursiveListMappingEnd(function, done);

            return true;

            Action? Plan(Expr expression, int destination)
            {
                if (destination >= FirstReservedXRegister)
                {
                    return null;
                }

                if (expression is Expr.Variable use && use.Name == item.Name)
                {
                    return () => owner.Operand(XRegisterTag, 1);
                }

                if (AttributeLiteral.TryNormalizeConstant(expression, out var constant))
                {
                    return () => owner.LiteralOperand(constant);
                }

                Action output = () => owner.Operand(XRegisterTag, destination);
                if (expression is Expr.Tuple tuple)
                {
                    var parts = new List<Action>();
                    int register = destination;
                    foreach (var element in tuple.Items)
                    {
                        if (Plan(element, register) is not { } part)
                        {
                            return null;
                        }

                        parts.Add(part);
                        if (element is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(element, out _))
                        {
                            register++;
                        }
                    }

                    words += parts.Count + 1;
                    writes.Add(() =>
                    {
                        owner.EmitTupleHeader(XRegisterTag, parts.Count, destination);
                        foreach (var part in parts)
                        {
                            part();
                        }
                    });
                }
                else if (expression is Expr.List { Items.Count: > 0, Tail: null } list)
                {
                    for (int i = list.Items.Count - 1; i >= 0; i--)
                    {
                        bool last = i == list.Items.Count - 1;
                        if (Plan(list.Items[i], last ? destination : destination + 1) is not { } head)
                        {
                            return null;
                        }

                        words += 2;
                        writes.Add(() => EmitBranchCons(head, last ? null : destination, destination));
                    }
                }
                else
                {
                    return null;
                }

                return output;
            }
        }

        private bool TryEmitSingletonProjectionMapper(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.Arity != 1 || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable element], Tail: null }] }],
                    Body: Expr.List { Items: [Expr.Variable kept] }
                }
                || IsWildcard(element) || element.Name != kept.Name
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            // Consume the outer cell once. Both inner pattern failures continue with
            // the same tail in X0, so only a successful projection needs a frame.
            int skip = Label();
            int empty = Label();
            EmitProjectList(
                0,
                1,
                0,
                empty
            );
            EmitProjectList(
                1,
                2,
                1,
                skip
            );
            EmitProjectionTest(IsNil, 1, skip);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitRecursiveCons(entry, 1);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, rejectedRegister: 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitIdentityListComprehension(FunctionDefinition function)
        {
            if (TryEmitSizedMapper(function))
            {
                return true;
            }

            if (TryEmitSingletonProjectionMapper(function))
            {
                return true;
            }

            if (!function.IsRecursiveListMapper || function.Clauses[0] is not
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable item] }],
                    Body: Expr.List { Items: [Expr.Variable value] }
                } match
                || item.Name != value.Name || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            var registerGuard = match with { Patterns = [new Pattern.Variable(VariableScopeNames.Wildcard), item] };
            if (!CanEmitSeparateEntryGuard(registerGuard, match.Guard))
            {
                return false;
            }

            int skip = match.Guard is null ? 0 : Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            if (match.Guard is null)
            {
                EmitFrameAllocation(1, 1);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
            }
            else
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                EmitEntryGuardPrefix(registerGuard, match.Guard, skip);
                EmitFrameAllocation(2, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
            }

            owner.EmitRecursiveCons(entry, 1);
            if (skip != 0)
            {
                Mark(skip);
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(LabelTag, entry);
            }

            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitMapListSelection(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || !function.IsRecursiveListMapper
                || function.RecursiveGenerator is not { } query || ReadMapListSelection(query) is not { } selection
                || function.Arity != (selection.Capture is null ? 1 : 2)
                || selection.Capture is { } captured && (function.Clauses[0].Patterns[1] is not Erlang.Pattern.Variable parameter || parameter.Name != captured)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int head = function.Arity;
            int empty = Label();
            int skip = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                head,
                XRegisterTag,
                0
            );
            int result = function.IsStrictRecursiveListMapper ? head + 1 : head;
            if (selection.Key is null)
            {
                EmitMapTest(head, skip);
                if (selection.Capture is not null)
                {
                    owner.Op(GetMapElements, LabelTag, skip);
                    owner.EmitTypedRegister(head, MapTypeBits);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, result);
                }
            }
            else
            {
                bool compare = selection.Expected is not null || selection.Capture is not null;
                int field = compare ? head + 1 : result;
                EmitCheckedMapRead(
                    head,
                    selection.Key,
                    field,
                    skip
                );
                if (compare)
                {
                    owner.Op(ExactEqualTest, LabelTag, skip);
                    owner.Operand(XRegisterTag, field);
                    if (selection.Expected is { } constant)
                    {
                        owner.LiteralOperand(constant);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 1);
                    }
                }
            }

            EmitFrameAllocation(result + 1, 1);
            SaveOutgoingX(result, 0);
            owner.EmitRecursiveCons(entry, function.Arity);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, head);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitRecursiveListCallMapping(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || !function.IsRecursiveListMapper
                || function.IsStrictRecursiveListMapper || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable item] }],
                    Body: Expr.List { Items: [var element] }
                }
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            bool callChain = element is Expr.Call;
            if (callChain && !(function is
                {
                    Arity: 1, HasNilTerminatedMapperResult: true, HasProperListResult: true,
                    RecursiveGenerator.Qualifiers: [ComprehensionQualifier.Generator { Strict: false }],
                    Clauses: [_, { Guard: null, Patterns: [var nil], Body: var result }, { Guard: null, Body: Expr.Call }]
                } && IsEmptyListPattern(nil) && IsNilExpression(result)))
            {
                return false;
            }

            Expr mapped = element;
            Term[] prefix = [];
            if (element is Expr.Binary { Operator: ErlangOperators.Append } append)
            {
                prefix = ReadFoldedListMapperPrefix(append.Left);
                mapped = prefix.Length == 0 ? append : append.Right;
            }
            else if (!callChain)
            {
                return false;
            }

            var calls = new List<ListMapperCall>();
            if (!AppendListMapperCalls(
                mapped,
                item.Name,
                calls,
                allowAppend: !callChain
            ) || callChain && calls.Any(stage => stage.Arguments.Length != 1
                || !TryResolveOrdinaryCallTarget(stage.Call, out _))
                || calls.Any(stage => stage.Call.Module is null
                && !entries.ContainsKey((stage.Call.Function, stage.Arguments.Length))
                && owner.ResolveExternalModule(stage.Call.Function, stage.Arguments.Length) is null))
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            if (prefix.Length == 0)
            {
                EmitFrameAllocation(1, 1);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                var current = EmitListMapperCalls(calls, location);
                owner.EmitMappingResult(entry, current == location ? null : location);
            }
            else
            {
                EmitFoldedListMapperPrefix(prefix, calls, entry);
            }

            // Return to the generator location for recursion, then use the
            // entry proof for this loop alone. The elements of a proper
            // list may still be improper lists in the nested generator.
            if (callChain && (owner.layoutProbeSource ?? owner).HasProperListEntryFact((function.Name, 1), 0))
            {
                Mark(empty);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitRecursiveListMappingEnd(function, empty);
            }

            return true;
        }

        private static Term[] ReadFoldedListMapperPrefix(Expr left)
        {
            if (!AttributeLiteral.TryNormalizeConstant(left, out Term value)
                || AppendPrefix(new Expr.Literal(value)) is not { Count: > 0 } items)
            {
                return [];
            }

            return items.Cast<Expr.Literal>().Select(item => item.Value).ToArray();
        }

        private void EmitFoldedListMapperPrefix(Term[] prefix, List<ListMapperCall> calls, int entry)
        {
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );

            var current = EmitListMapperCalls(calls, location);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords * prefix.Length);
            owner.Operand(BeamWire.UnsignedTag, 1);
            for (int index = prefix.Length - 1; index >= 0; index--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(prefix[index]);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(index == 0 ? YRegisterTag : XRegisterTag, 0);
            }

            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            if (current != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitRecursiveCons(entry, 1);
        }

        private bool IsRecursiveListGeneratorFailure(Expr.Call call) =>
            call.IsListGeneratorSourceFailure || parentFunction is { IsRecursiveListMapper: true } mapper
            && mapper.Clauses[^1].Body is Expr.Call failure
            && ReferenceEquals(failure.Arguments, call.Arguments);

        private void EmitRecursiveListMappingEnd(FunctionDefinition function, int empty)
        {
            if (function.IsRecursiveListMapper && function.Clauses[^1] is
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable],
                    Body: Expr.Literal { Value: Cons continuation }
                })
            {
                // The proper-list plan replaces the nil result with this literal.
                Mark(empty);
                owner.EmitConstant(continuation, 0);
                owner.instructions.WriteByte(Return);

                return;
            }

            int baseResult = function.IsRecursiveListMapper ? RecursiveListBaseResultRegister(function) : 0;
            if (function.IsRecursiveListMapper && function.Clauses[^1].Body is Expr.Variable)
            {
                Mark(empty);
                if (baseResult != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        baseResult,
                        XRegisterTag,
                        0
                    );
                }
                owner.instructions.WriteByte(Return);
            }
            else
            {
                BeamSourceLocation? invalid = function.IsRecursiveListMapper
                    && function.Clauses[^1].Body is Expr.Call { SourceLine: not 0 } badGenerator
                    ? CallLocation(badGenerator, location) : null;
                owner.EmitMappingEnd(
                    empty,
                    Label(),
                    invalid,
                    baseResult
                );
            }
        }

        private void EmitRecursiveListMappingRejection(
            FunctionDefinition function,
            int entry,
            int rejectedRegister
        )
        {
            if (function.IsStrictRecursiveListMapper)
            {
                owner.EmitListMappingError(rejectedRegister + 1, rejectedRegister, ErlangErrorReasons.BadMatch);

                return;
            }

            owner.Op(TailLocalCall, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
        }

        private bool TryEmitImmediateListMapping(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List
                    {
                        Items: [Pattern.Variable item],
                        Tail: Pattern.Variable tail
                    }, ..],
                    Body: Expr.List
                    {
                        Items: [var value],
                        Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable input, ..]
                        } recursive
                    }
                } branch
                || recursive.Function != function.Name || recursive.Arguments.Count != function.Arity
                || input.Name != tail.Name || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            Term? literal = null;
            bool captured = branch.Patterns is [_, Pattern.Variable capture]
                && value is Expr.Variable variable && variable.Name == capture.Name && variable.Name != item.Name
                && recursive.Arguments[1] is Expr.Variable retained && retained.Name == capture.Name;
            if (!captured && (function.Arity != 1 || !AttributeLiteral.TryNormalizeConstant(value, out literal)))
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(function.Arity, captured ? 1 : 0);
            if (captured)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
            }

            // A variable or wildcard generator pattern never rejects the head.
            // When the result is independent of the head, only copy its tail.
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            if (captured)
            {
                owner.EmitRecursiveCons(entry, function.Arity);
            }
            else
            {
                owner.EmitFieldCall(function.Arity, entry);
                owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(literal!);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }

            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitStaticListClosureMapping(FunctionDefinition function)
        {
            if (function.StaticListClosureTarget is not int target
                || !entries.TryGetValue((function.Name, 2), out int recurse))
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitFieldCall(1, target);
            Load(0, 2);
            Load(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitRecursiveCons(recurse, 2);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitCapturedListMapping(FunctionDefinition function)
        {
            // Both strict and relaxed generators reach this dispatch.
            if (TryEmitMapListSelection(function)
                || TryEmitStaticListClosureMapping(function) || TryEmitImmediateListMapping(function))
            {
                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable item], Tail: Pattern.Variable { Name: "@BeamComprehensionTail" } },
                        Pattern.Variable capture],
                    Body: Expr.List { Items: [var expression] }
                }, ..])
            {
                return false;
            }

            // Keep the mapper's evaluation and failure before recursion.
            // A closed literal tail has no effects or captured registers.
            Term? suffix = null;
            if (expression is Expr.List { Items: [Expr.Call first, ..] } list
                && function.IsRecursiveListMapper && !function.IsStrictRecursiveListMapper
                && function.RecursiveGenerator is { Qualifiers: [ComprehensionQualifier.Generator] }
                && AttributeLiteral.TryNormalizeConstant(new Expr.List(list.Items.Skip(1).ToArray(), list.Tail), out Term rest))
            {
                suffix = rest;
                expression = first;
            }

            if (expression is not Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable environment, Expr.Variable element]
                } mapped
                || !DistinctBindings(item, capture)
                || !(environment.Name == capture.Name && element.Name == item.Name
                    || environment.Name == item.Name && element.Name == capture.Name
                        && function.IsRecursiveListMapper && !function.IsStrictRecursiveListMapper
                        && function.RecursiveGenerator is { Qualifiers: [ComprehensionQualifier.Generator] }
                        && function.Clauses[0].Body is Expr.List { Tail: Expr.Call loop }
                        && loop.Function == function.Name && loop.Module is null
                        && loop.Arguments is [Expr.Variable { Name: "@BeamComprehensionTail" }, Expr.Variable forwarded]
                        && forwarded.Name == capture.Name)
                || !entries.TryGetValue((mapped.Function, 2), out int mapper)
                || !entries.TryGetValue((function.Name, 2), out int recurse))
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            bool itemFirst = environment.Name == item.Name;
            owner.EmitListParts(
                0,
                XRegisterTag,
                itemFirst ? 0 : 1,
                YRegisterTag,
                0
            );
            if (!itemFirst)
            {
                Load(1, 0);
            }

            owner.EmitCallLine(mapped, location);
            owner.EmitFieldCall(2, mapper);

            Load(0, 2);
            Load(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            if (CallLocation(mapped, location) != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitRecursiveCons(recurse, 2, suffix: suffix);
            // Both the recursive call and a rejected generator refer to
            // the generator line. Only a distinct failure site needs a line.
            if (itemFirst && function.Clauses[^1].Body is Expr.Call failure
                && CallLocation(failure, location) == location)
            {
                owner.EmitMappingEnd(empty, Label());
            }
            else
            {
                EmitRecursiveListMappingEnd(function, empty);
            }

            return true;
        }
    }

    // The only exits of a single-clause producer are a successful return
    // and an exception. Infer facts on the former edge only.
    private int[]? ReadMappedReturnTypes(
        Expr? element,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> functions
    )
    {
        if (element is not Expr.Call { Module: null, DynamicRemote: false } call
            || !functions.TryGetValue((call.Function, call.Arguments.Count), out var target)
            || target.Clauses is not [{ Body: Expr.Sequence sequence } clause]
            || sequence.Items.LastOrDefault() is not Expr.Tuple result)
        {
            return null;
        }

        var types = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var parameter in clause.Patterns.OfType<Pattern.Variable>())
        {
            if (clause.Guard is { } guard && ProvesAtom(guard, parameter.Name))
            {
                types[parameter.Name] = AtomTypeBits;
            }
        }

        foreach (var binding in sequence.Items.OfType<Expr.Match>())
        {
            // A fold can also return its initial accumulator on empty input.
            if (binding is
                {
                    Pattern: Pattern.Variable name,
                    Value: Expr.Call
                    {
                        Module: "lists", Function: "foldl", DynamicRemote: false,
                        Arguments: [Expr.Fun { Clauses: [{ Body: Expr.Binary { Operator: ErlangOperators.Plus } }] },
                            Expr.Literal { Value: Integer }, _]
                    }
                })
            {
                types[name.Name] = NumberTypeBits;
            }
        }

        return result.Items.Select(item => item is Expr.Variable variable ? types.GetValueOrDefault(variable.Name) : 0).ToArray();

        bool ProvesAtom(Expr guard, string name) => guard switch
        {
            Expr.Call
            {
                Module: null or ErlangModuleNames.Module, Function: AutoImportNames.IsAtom,
                DynamicRemote: false, Arguments: [Expr.Variable variable]
            } test =>
                variable.Name == name && ResolvesErlangBif(test),
            Expr.Binary { Operator: ErlangOperators.AndAlso } both =>
                ProvesAtom(both.Left, name) || ProvesAtom(both.Right, name),
            Expr.GuardAlternatives { Items.Count: > 0 } alternatives =>
                alternatives.Items.All(item => ProvesAtom(item, name)),
            _ => false
        };
    }

    private sealed partial class GeneralEmitter
    {
        // v3_core:lc_tq emits a recursive helper in both contexts.
        // sys_core_fold discards the cons in effect context, never the
        // send. Keep the tail in X0 on rejection and root it on success.
        private bool TryEmitProjectedRowSend(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Tuple row], Tail: Pattern.Variable tail }]
                } first || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            bool discarded = first.Body is Expr.Sequence;
            var operation = first.Body switch
            {
                Expr.Sequence { Items: [Expr.Binary effect, Expr.Call next] } => (effect, next),
                Expr.List { Items: [Expr.Binary value], Tail: Expr.Call next } when function.RecursiveGenerator is not null => (value, next),
                _ => default
            };
            if (operation.Item1 is not
                {
                    Operator: ErlangOperators.Send,
                    Left: Expr.Variable receiver,
                    Right: Expr.Tuple { Items: [Expr.Variable key, Expr.Literal payload] } message
                } send || operation.Item2 is not { Module: null, Arguments: [Expr.Variable rest] } recurse
                || recurse.Function != function.Name || rest.Name != tail.Name || receiver.Name == key.Name)
            {
                return false;
            }

            int target = -1;
            int field = -1;
            for (int index = 0; index < row.Items.Count; index++)
            {
                if (row.Items[index] is not Pattern.Variable variable)
                {
                    return false;
                }

                if (IsEffectWildcard(variable))
                {
                    continue;
                }

                if (variable.Name == receiver.Name && target < 0)
                {
                    target = index;
                }
                else if (variable.Name == key.Name && field < 0)
                {
                    field = index;
                }
                else
                {
                    return false;
                }
            }

            if (field < 0 || target < 0)
            {
                return false;
            }

            int skip = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                row.Items.Count,
                skip
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, message.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(1, field, 0);
            owner.EmitTupleHeader(XRegisterTag, message.Items.Count);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(payload.Value);
            owner.EmitTuplePart(1, target, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var current = location;
            owner.EmitArithmeticLine(send.PreprocessorLine > 0 ? send.PreprocessorLine : send.SourceLine, ref current);
            owner.instructions.WriteByte(Send);
            if (discarded)
            {
                ReloadOutgoingY(0, 0);
                owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(LabelTag, entry);
                owner.Operand(BeamWire.UnsignedTag, 1);
            }
            else
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(LocalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(LabelTag, entry);
                owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Op(PutList, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitDiscardedRowCallback(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Tuple { Items: [Pattern.Variable value, Pattern.Variable callback] }] }, Pattern.Variable capture],
                    Body: Expr.Sequence { Items: [var effect, Expr.Call recurse] }
                } || recurse.Function != function.Name || recurse.Module is not null
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !DistinctBindings(value, callback, capture))
            {
                return false;
            }

            Expr body = effect is Expr.Block block ? block.Body : effect;
            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Literal { Value: Atom expected }, Value: Expr.Call
                        {
                            Module: not null, DynamicRemote: false, Arguments: [Expr.Variable first, var payload]
                        } call
                    } match,
                        Expr.Apply { Function: Expr.Variable target, Arguments: [Expr.Variable forwarded, Expr.Variable field] } apply
                    ]
                } || first.Name != capture.Name || forwarded.Name != capture.Name
                || target.Name != callback.Name || field.Name != value.Name
                || !AttributeLiteral.TryNormalizeConstant(payload, out var constant)
                || function.Clauses[^1].Body is not Expr.Call failure)
            {
                return false;
            }

            // Neither field is live before the effect. Keep the original row
            // until its result has matched, then release it before call_fun.
            int skip = Label();
            int empty = Label();
            int invalid = Label();
            int failed = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                2,
                skip
            );
            EmitFrameAllocation(3, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitConstant(constant, 1);
            var current = CallLocation(call, location);
            if (current != location)
            {
                owner.EmitLine(current);
            }

            Call(call.Module, call.Function, 2);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                0,
                YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            if (apply.SourceLine != 0 && apply.SourceLine != current.Line)
            {
                owner.EmitLine(new BeamSourceLocation(location.File, apply.SourceLine));
            }

            owner.Op(CallFun, BeamWire.UnsignedTag, apply.Arguments.Count);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 2);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 2);
            owner.EmitMappingEnd(empty, invalid, failure.SourceLine != 0 ? CallLocation(failure, location) : null);
            Mark(failed);
            owner.EmitLine(match.SourceLine == 0 ? current : new BeamSourceLocation(match.PreprocessorFile, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitProjectedDictionaryPair(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Arity != 1
                || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.RecursiveGenerator is not
                {
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Tuple row }],
                    Items: [Expr.Tuple { Items: [var first, var second] } pair]
                }
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            bool keyFirst = first is Expr.Variable;
            if ((keyFirst ? first : second) is not Expr.Variable key
                || (keyFirst ? second : first) is not Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Variable argument]
                } read
                || key.Name != argument.Name || !owner.ResolvesErlangBif(read)
                || !IndependentVariables(row.Items))
            {
                return false;
            }

            int field = Array.FindIndex(row.Items.ToArray(), item => item is Pattern.Variable variable
                && !IsWildcard(variable) && variable.Name == key.Name);
            if (field < 0)
            {
                return false;
            }

            // The read must precede recursion. Only construction of the
            // immutable pair can be sunk into the cons allocation.
            int skip = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(1, row.Items.Count, skip);
            EmitFrameAllocation(2, 2);
            owner.EmitTuplePart(
                1,
                field,
                1,
                outputTag: YRegisterTag
            );
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, read.Function, 1));
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Op(LocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            EmitOwnedRecordHeap(pair.Items.Count + 1 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, pair.Items.Count, 1);
            owner.Operand(YRegisterTag, keyFirst ? 1 : 0);
            owner.Operand(YRegisterTag, keyFirst ? 0 : 1);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            Mark(skip);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitMappedPairList(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Arity != 1
                || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.RecursiveGenerator is not
                {
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false, Pattern: Pattern.Tuple { Items: [Pattern.Variable left, Pattern.Variable right] }
                    }],
                    Items: [Expr.Call
                    {
                        Arguments: [var seed, Expr.List { Items: [Expr.Variable first, Expr.Variable second], Tail: null }]
                    } consume]
                }
                || !DistinctBindings(left, right) || first.Name == second.Name
                || !(first.Name == left.Name && second.Name == right.Name || first.Name == right.Name && second.Name == left.Name)
                || !TryFoldSourceConstant(seed, out var initial) || !TryResolveOrdinaryCallTarget(consume, out _)
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            // A rejected row keeps the tail in the recursive argument
            // register. Only the successful path needs space for two cells.
            int skip = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(1, 2, skip);
            EmitFrameAllocation(2, 1, 2 * ConsHeapWords);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 1);

            int head = first.Name == left.Name ? 0 : 1;
            int tail = 1 - head;
            owner.Op(PutList, XRegisterTag, tail);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, tail);
            owner.Op(PutList, XRegisterTag, head);
            owner.Operand(XRegisterTag, tail);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(initial, 0);
            var at = EmitBranchCall(consume, location);
            owner.EmitMappingResult(entry, at == location ? null : location);

            Mark(skip);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitCarriedListMapping(FunctionDefinition function)
        {
            int width = function.Arity;
            int last = width - 1;
            if (width < 2 || width >= FirstReservedXRegister || width >= BeamWire.MaximumArity
                || !CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, width)) || !entries.TryGetValue((function.Name, width), out int entry)
                || function.Clauses is not [var a, var b, ..] || function.Clauses.Count > 3)
            {
                return false;
            }

            var (zero, step) = IsEmptyListPattern(a.Patterns[last]) ? (a, b) : (b, a);
            if (zero.Guard is not null || !IsEmptyListPattern(zero.Patterns[last])
                || !IndependentVariables(zero.Patterns.Take(last))
                || !TryFoldSourceConstant(zero.Body, out var endValue) || endValue is not Nil
                || step is not
                {
                    Guard: null,
                    Patterns: [.., Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.Call { DynamicRemote: false, Module: null } map],
                        Tail: Expr.Call { DynamicRemote: false, Module: null } recur
                    }
                }
                || !IndependentVariables(step.Patterns.Take(last), head, tail)
                || step.Patterns.Take(last).Any(IsWildcard) || IsWildcard(head) || IsWildcard(tail)
                || recur.Function != function.Name || map.Function == function.Name || !entries.ContainsKey((map.Function, width)))
            {
                return false;
            }

            var carried = step.Patterns.Take(last).Cast<Pattern.Variable>().ToArray();
            if (!MatchesVariables(map.Arguments, [.. carried, head]) || !MatchesVariables(recur.Arguments, [.. carried, tail]))
            {
                return false;
            }

            Expr.Call? reject = null;
            Atom? reason = null;
            if (function.Clauses.Count == 3)
            {
                if (function.Clauses[2] is not
                    {
                        Guard: null, Patterns: [.., Pattern.Variable bad],
                        Body: Expr.Call
                        {
                            DynamicRemote: false, Module: null,
                            Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable argument] }]
                        } error
                    } fallback
                    || !IndependentVariables(fallback.Patterns) || IsWildcard(bad)
                    || argument.Name != bad.Name || !entries.ContainsKey((error.Function, 1)))
                {
                    return false;
                }

                reject = error;
                reason = tag;
            }

            int functionInfo = owner.nextLabel - 2;
            int empty = Label();
            bool proper = reject is null && (HasProperListEntry(function, last, followForwarding: true)
                || HasSortedMappingSeed(function, recur, last));
            owner.EmitNonemptyList(last, empty);
            EmitFrameAllocation(width, width);
            for (int i = 1; i < width; i++)
            {
                SaveOutgoingX(last - i, i);
            }
            owner.EmitListParts(
                last,
                XRegisterTag,
                last,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(map, location);

            // With a single carried input the result and X0 form a two-way exchange.
            // Additional live arguments require that X0 be restored after the trim.
            for (int i = 1; i < last; i++)
            {
                ReloadOutgoingY(i, last - i);
            }
            if (last == 1)
            {
                owner.Op(Swap, YRegisterTag, last);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                ReloadOutgoingY(last, width);
                SaveOutgoingX(0, last);
            }
            ReloadOutgoingY(0, last);
            EmitRangeTrim(last, 1);
            if (last != 1)
            {
                owner.MoveToX0(XRegisterTag, width);
            }
            owner.EmitCallLine(recur, at);
            owner.EmitRecursiveCons(entry, width);
            Mark(empty);
            int failure = reject is null ? functionInfo : Label();
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, last, failure);
            }
            owner.EmitConstant(endValue, 0);
            owner.instructions.WriteByte(Return);
            if (reject is not null)
            {
                Mark(failure);
                EmitOwnedRecordHeap(3, width);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason!);
                owner.Operand(XRegisterTag, last);
                EmitTailLocal(entries[(reject.Function, 1)], 1, null);
            }

            return true;
        }

        private bool HasSortedMappingSeed(FunctionDefinition function, Expr.Call recur, int parameter)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (ReferenceEquals(call, recur))
                {
                    return true;
                }

                if (call.Arguments[parameter] is not Expr.Variable input)
                {
                    return false;
                }

                foreach (var clause in caller.Clauses)
                {
                    foreach (var node in LocalFunctionEntries.Walk(clause.Body))
                    {
                        if (node is not Expr.Sequence
                            {
                                Items: [.., Expr.Match
                                {
                                    Pattern: Pattern.Variable sorted,
                                    Value: Expr.Call { Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Sort, Arguments.Count: 1 }
                                }, Expr.Tuple product]
                            } || sorted.Name != input.Name)
                        {
                            continue;
                        }

                        if (product.Items.Any(item => ReferenceEquals(item, call)
                            || item is Expr.List list && list.Items.Any(member => ReferenceEquals(member, call))))
                        {
                            seeded = true;

                            return true;
                        }
                    }
                }

                return false;
            }
            ) && seeded;
        }

        private bool TryEmitMappedCallFrame(FunctionDefinition function)
        {
            if (TryEmitCarriedListMapping(function) || TryEmitMappedPairList(function)
                || TryEmitProjectedDictionaryPair(function))
            {
                return true;
            }

            if (function.RecursiveGenerator is not { Items: [var mapped], Qualifiers: [ComprehensionQualifier.Generator generator, ..] } plan
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            if (plan.Qualifiers.Count > 1)
            {
                return TryEmitOrderedTupleGuards(function, plan, entry);
            }

            if (generator.Pattern is Pattern.Tuple row)
            {
                return function.Clauses[0].Patterns is [_, Pattern.Variable capture]
                    && TryEmitCheckedRowCall(
                        function,
                        entry,
                        row,
                        capture.Name,
                        mapped
                    );
            }

            return TryEmitMappedCaptureCall(
                function,
                generator,
                mapped,
                entry
            );
        }

        private bool TryEmitMappedCaptureCall(
            FunctionDefinition function,
            ComprehensionQualifier.Generator generator,
            Expr mapped,
            int entry
        )
        {
            int width = function.Arity;
            if (width < 2 || width >= FirstReservedXRegister || width >= BeamWire.MaximumArity
                || generator.Pattern is not Pattern.Variable input || IsWildcard(input)
                || function.Clauses[0].Patterns.Skip(1).Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var captures = function.Clauses[0].Patterns.Skip(1).Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([input, .. captures]))
            {
                return false;
            }

            int empty;
            BeamSourceLocation target;
            if (mapped is Expr.Call
                {
                    DynamicRemote: false, Module: null,
                    Arguments: [Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Element,
                        Arguments: [Expr.Literal { Value: Integer position }, Expr.Variable source]
                    } projection, ..]
                } call && source.Name == input.Name && call.Arguments.Count == width
                && position.Value.Sign > 0 && position.Value <= int.MaxValue
                && owner.ResolvesErlangBif(projection) && entries.ContainsKey((call.Function, width)))
            {
                bool exchange = captures.Length == 2 && MatchesVariables(call.Arguments.Skip(1).ToArray(), captures[1], captures[0]);
                if (!exchange && !MatchesVariables(call.Arguments.Skip(1).ToArray(), captures))
                {
                    return false;
                }

                // The BIF may raise before entering the call block. Keep the list
                // tail in X0 and use its former head register for the result.
                empty = Label();
                owner.EmitNonemptyList(0, empty);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    width,
                    XRegisterTag,
                    0
                );
                var current = CallLocation(projection, location);
                if (current != location)
                {
                    owner.EmitLine(current);
                }

                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, projection.Function, 2));
                owner.Operand(BeamWire.IntegerTag, (int)position.Value);
                owner.Operand(XRegisterTag, width);
                owner.Operand(XRegisterTag, width);
                EmitFrameAllocation(width + 1, width);
                SaveOutgoingX(0, 0);
                SaveMappedCaptures(width);
                if (exchange)
                {
                    owner.Op(Swap, XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                }

                owner.MoveToX0(XRegisterTag, width);
                target = CallLocation(call, current);
                if (target != current)
                {
                    owner.EmitLine(target);
                }

                Call(null, call.Function, width);
            }
            // The generator element dies in this call. Place it directly in
            // its argument register and reload a displaced capture from its
            // saved slot. Schedule the other copies together to preserve cycles.
            else if (captures.Length > 1 && mapped is Expr.Call direct && direct.Arguments.Count == width
                && direct.Arguments.All(argument => argument is Expr.Variable)
                && TryResolveOrdinaryCallTarget(direct, out var module))
            {
                var arguments = direct.Arguments.Cast<Expr.Variable>().Select(variable => variable.Name).ToArray();
                var slots = captures.Select((capture, index) => (capture.Name, Register: index + 1))
                    .ToDictionary(pair => pair.Name, pair => pair.Register, StringComparer.Ordinal);
                int headRegister = Array.IndexOf(arguments, input.Name);
                if (headRegister < 0 || arguments.Distinct(StringComparer.Ordinal).Count() != width
                    || arguments.Any(name => name != input.Name && !slots.ContainsKey(name)))
                {
                    return false;
                }

                var copies = new List<(int Destination, int Source)>();
                var saved = new List<(int Destination, int Source)>();
                for (int destination = 0; destination < width; destination++)
                {
                    if (destination == headRegister)
                    {
                        continue;
                    }

                    int register = slots[arguments[destination]];
                    if (register == headRegister)
                    {
                        saved.Add((destination, width - register));
                    }
                    else if (register != destination)
                    {
                        copies.Add((destination, register));
                    }
                }

                empty = Label();
                owner.EmitNonemptyList(0, empty);
                EmitFrameAllocation(width, width);
                SaveMappedCaptures(width);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    headRegister,
                    YRegisterTag,
                    0
                );
                owner.EmitOrderedTailMoves(copies, [], saved);
                target = CallLocation(direct, location);
                if (target != location)
                {
                    owner.EmitLine(target);
                }

                Call(module, direct.Function, width);
            }
            // A sole callback capture already has a direct closure mapper.
            else if (captures.Length > 1
                && mapped is Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Variable head, ..] } apply
                && callback.Name == captures[0].Name && head.Name == input.Name
                && MatchesVariables(apply.Arguments.Skip(1).ToArray(), captures[1..]))
            {
                int arity = apply.Arguments.Count;
                bool safe = HasMappedCallbackArity(function, callback, arity);
                empty = Label();
                owner.EmitNonemptyList(0, empty);
                EmitFrameAllocation(width, width);
                SaveMappedCaptures(width);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );

                // Rotate the callback behind its arguments without a temporary.
                for (int index = arity - 1; index > 1; index--)
                {
                    owner.Op(Swap, XRegisterTag, arity);
                    owner.Operand(XRegisterTag, index);
                }
                if (arity > 1)
                {
                    owner.Op(Swap, XRegisterTag, 1);
                    owner.Operand(XRegisterTag, arity);
                }

                target = apply.SourceLine == 0 ? location : new BeamSourceLocation(location.File, apply.SourceLine);
                if (target != location)
                {
                    owner.EmitLine(target);
                }

                if (safe)
                {
                    owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
                    owner.Operand(BeamWire.UnsignedTag, arity);
                    owner.EmitTypedRegister(arity, FunTypeBits);
                }
                else
                {
                    owner.Op(CallFun, BeamWire.UnsignedTag, arity);
                }
            }
            else
            {
                return false;
            }

            // Preserve the tail in a spare X register. Recycle the first
            // capture slot for the mapped head immediately after its last read.
            ReloadOutgoingY(0, width);
            for (int index = width - 2; index > 0; index--)
            {
                ReloadOutgoingY(width - index, index);
            }
            if (width == 2)
            {
                ReloadOutgoingY(1, 1);
            }

            SaveOutgoingX(0, width - 1);
            if (width > 2)
            {
                ReloadOutgoingY(1, width - 1);
            }

            EmitRangeTrim(width - 1, 1);
            owner.MoveToX0(XRegisterTag, width);
            if (target != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitRecursiveCons(entry, width);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private void SaveMappedCaptures(int width)
        {
            for (int index = width - 1; index > 0; index--)
            {
                SaveOutgoingX(index, width - index);
            }
        }

        private bool HasMappedCallbackArity(FunctionDefinition helper, Expr.Variable callback, int arity)
        {
            foreach (var parent in localFunctions.Values)
            {
                if (parent.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause)
                    || MappingName(parent.Name, parent.Arity) != helper.Name
                    || !(ReferenceEquals(clause.Body, helper.RecursiveGenerator)
                        || clause.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, Expr.Variable first, ..] } call
                        && call.Function == helper.Name && first.Name == callback.Name))
                {
                    continue;
                }

                int index = Array.FindIndex(clause.Patterns.ToArray(),
                    pattern => pattern is Pattern.Variable parameter && parameter.Name == callback.Name);

                return index >= 0 && ReadClosedArgumentFact(parent, index, ReadFunctionArgument)?.Arity == arity;
            }

            return false;
        }

        private bool TryEmitCheckedRowCall(
            FunctionDefinition function,
            int entry,
            Pattern.Tuple row,
            string capture,
            Expr mapped
        )
        {
            if (mapped is Expr.Block block)
            {
                mapped = block.Body;
            }

            if (mapped is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Variable key, Value: Expr.Tuple tuple },
                        Expr.Match
                    {
                        Pattern: Pattern.Tuple result, Value: Expr.Call
                        {
                            Module: not null, DynamicRemote: false,
                            Arguments: [Expr.Variable argument, Expr.Literal { Value: Atom option }]
                        } call
                    } match,
                        Expr.List { Items: [Expr.Variable field], Tail: Expr.Variable tail }
                    ]
                }
                || row.Items.Count != 2 || tuple.Items.Count != row.Items.Count + 1
                || key.Name != argument.Name || key.Name != tail.Name || key.Name == field.Name
                || row.Items.Any(item => item is not Erlang.Pattern.Variable)
                || result.Items.Any(item => item is not Erlang.Pattern.Variable)
                || result.Items.Cast<Pattern.Variable>().Count(item => item.Name != VariableScopeNames.Wildcard) != 1)
            {
                return false;
            }

            var names = row.Items.Cast<Pattern.Variable>().Select(item => item.Name).Prepend(capture).ToArray();
            int selected = result.Items.Cast<Pattern.Variable>().Select(item => item.Name).ToList().IndexOf(field.Name);
            if (selected < 0 || names.Append(key.Name).Append(field.Name).Distinct().Count() != names.Length + 2
                || names.Contains(VariableScopeNames.Wildcard) || field.Name == VariableScopeNames.Wildcard
                || key.Name == VariableScopeNames.Wildcard || tuple.Items.Any(item => item is not Expr.Variable)
                || !tuple.Items.Cast<Expr.Variable>().Select(item => item.Name).SequenceEqual(names))
            {
                return false;
            }

            // The relaxed row test must be able to skip without unwinding.
            // Build the retained tuple in its home slot after both tests.
            int skip = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                row.Items.Count,
                skip
            );
            EmitFrameAllocation(3, 4, tuple.Items.Count + 1);
            EmitFrameInitialization(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                3
            );
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitTuplePart(2, 1, 1);
            owner.EmitTupleHeader(YRegisterTag, tuple.Items.Count, 1);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(option, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var current = CallLocation(call, location);
            if (current != location)
            {
                owner.EmitLine(current);
            }

            Call(call.Module, call.Function, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            // Allocate the cold failure label after the generator exit labels.
            int invalid = function.Clauses[^1].Body is Expr.Call ? Label() : 0;
            int failed = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                result.Items.Count,
                failed
            );
            owner.MoveRegister(
                YRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            if (current != location)
            {
                owner.EmitLine(location);
            }

            // The field is safe to sink across recursion only on the success edge.
            owner.EmitFieldCall(function.Arity, entry);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTuplePart(
                1,
                selected,
                1,
                YRegisterTag
            );
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 2);
            if (invalid != 0 && function.Clauses[^1].Body is Expr.Call error)
            {
                var source = CallLocation(error, location);
                owner.EmitMappingEnd(empty, invalid, source != location ? source : null);
            }
            else
            {
                EmitRecursiveListMappingEnd(function, empty);
            }

            Mark(failed);
            owner.EmitLine(match.SourceLine == 0 ? current : new BeamSourceLocation(match.PreprocessorFile, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitOrderedTupleGuards(FunctionDefinition function, Expr.ListComprehension plan, int entry)
        {
            if (function.Arity != 1 || function.MappedReturnTypes is not { Length: >= 2 } types
                || types.Length >= FirstReservedXRegister - 1
                || plan is not
                {
                    Items: [Expr.Tuple output],
                    Qualifiers: [
                        ComprehensionQualifier.Generator { Pattern: Pattern.Tuple row },
                        ComprehensionQualifier.Filter
                    {
                        Expression: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Variable number, Right: Expr.Literal { Value: Integer limit }
                        }
                    },
                        ComprehensionQualifier.Filter
                    {
                        Expression: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable atom, Right: Expr.Literal { Value: Atom excluded }
                        }
                    }
                    ]
                }
                || row.Items.Count != types.Length || output.Items.Count != types.Length
                || row.Items.Any(item => item is not Erlang.Pattern.Variable)
                || output.Items.Any(item => item is not Expr.Variable))
            {
                return false;
            }

            var names = row.Items.Cast<Pattern.Variable>().Select(item => item.Name).ToArray();
            int[] order = output.Items.Cast<Expr.Variable>().Select(item => Array.IndexOf(names, item.Name)).ToArray();
            int numeric = Array.IndexOf(names, number.Name);
            int symbol = Array.IndexOf(names, atom.Name);
            if (numeric < 0 || symbol < 0 || types[numeric] != NumberTypeBits || types[symbol] != AtomTypeBits
                || names.Contains(VariableScopeNames.Wildcard) || order.Contains(-1) || order.Distinct().Count() != types.Length)
            {
                return false;
            }

            // Delay the second guard's projection to its edge. The last
            // extraction can overwrite the source. No frame on either skip.
            int skip = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            int[] registers = new int[types.Length];
            int next = 2;
            for (int field = 0; field < types.Length; field++)
            {
                if (field != symbol)
                {
                    registers[field] = next++;
                    owner.EmitTuplePart(1, field, registers[field]);
                }
            }

            owner.Op(IsLess, LabelTag, skip);
            owner.LiteralOperand(limit);
            owner.EmitTypedRegister(registers[numeric], types[numeric]);
            registers[symbol] = 1;
            owner.EmitTuplePart(1, symbol, 1);
            owner.Op(ExactNotEqualTest, LabelTag, skip);
            owner.EmitTypedRegister(1, types[symbol]);
            owner.LiteralOperand(excluded);
            EmitFrameAllocation(types.Length + 1, types.Length);
            for (int slot = 0; slot < types.Length; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    slot + 1,
                    YRegisterTag,
                    slot
                );
            }

            owner.EmitFieldCall(1, entry);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords + types.Length + 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTupleHeader(XRegisterTag, types.Length, 1);
            foreach (int field in order)
            {
                owner.Operand(YRegisterTag, registers[field] - 1);
            }

            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(types.Length);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }
    }
}
