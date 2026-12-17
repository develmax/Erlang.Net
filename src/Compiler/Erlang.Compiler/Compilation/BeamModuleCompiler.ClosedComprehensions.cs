namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private readonly HashSet<string> properProjectionEntries = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Name, int Arity), FunctionDefinition> directLambdaOwners = [];
    private readonly Dictionary<(string Name, int Arity), int> directCaptureFormals = [];

    // beam_ssa_type:opt_fun_call can call a local definition directly
    // by appending its environment. Remove the constructor only when
    // all uses consume that exact binding at its declared arity.
    private (FunctionDefinition Parent, FunctionDefinition Helper, BeamSourceLocation Location)? LiftClosedCallTarget(
        FunctionDefinition function,
        BeamSourceLocation location,
        HashSet<(string Name, int Arity)> declared
    )
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || automaticCoreInlining || ErasesCoreClosureIds
            || OnLoadFunction is not null || function.IsInlineFailure
            || function.Clauses.All(row => row.Body is not Expr.Sequence))
        {
            return null;
        }

        // Preserve earlier evaluations and their bindings. A match on a
        // previously assigned name is an equality test, not a definition.
        var candidates = function.Clauses.Where(row => row.Body is Expr.Sequence items
            && items.Items.Any(item => item is Expr.Match { Value: Expr.Fun })).ToArray();
        if (candidates is not [{ Body: Expr.Sequence sequence } entry])
        {
            return null;
        }

        var bound = entry.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
        for (int position = 0; position + 1 < sequence.Items.Count; position++)
        {
            var item = sequence.Items[position];
            if (item is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                    Value: Expr.Fun { SelfName: null, Clauses: [var head, ..] } lambda
                }
                && !bound.Contains(binding.Name)
                && Lift(
                    position,
                    binding,
                    lambda,
                    head
                ) is { } result)
            {
                return result;
            }

            try
            {
                Semantics.TrackSourceBindings(item, bound);
            }
            catch (CompileException)
            {
                return null;
            }
        }

        return null;

        (FunctionDefinition Parent, FunctionDefinition Helper, BeamSourceLocation Location)? Lift(
            int position,
            Erlang.Pattern.Variable binding,
            Expr.Fun lambda,
            Clause head
        )
        {
            var rest = sequence.Items.Skip(position + 1).ToArray();
            int arity = head.Patterns.Count;
            int reads = 0;
            int calls = 0;
            foreach (var node in rest.SelectMany(LocalFunctionEntries.Walk))
            {
                if (node is Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension
                    || node is Expr.Fun nested && (nested.CoreOrdinal == null || lambda.CoreOrdinal == null
                        || LocalFunctionEntries.Walk(nested).OfType<Expr.Variable>().Any(v => v.Name == binding.Name)))
                {
                    return null;
                }

                if (node is Expr.Variable variable && variable.Name == binding.Name)
                {
                    reads++;
                }

                if (node is Expr.Apply { Function: Expr.Variable callee } apply && callee.Name == binding.Name)
                {
                    if (apply.Arguments.Count != arity)
                    {
                        return null;
                    }

                    calls++;
                }
            }

            if (calls == 0 || calls != reads)
            {
                return null;
            }

            // Keep the single-use capture for the ordinary inlining path.
            // Partial applications must retain the original failure arity.
            var bindings = bound.ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var environment = ClosureCaptures.Capture(lambda, bindings).Keys.ToArray();
            int liftedArity = arity + environment.Length;
            if (liftedArity > BeamWire.MaximumArity
                || function.Clauses.Count > 1 && lambda.CoreOrdinal is null
                || environment.Length > 0 && (calls < 2 || !HasUnconditionalExit(lambda)
                    || lambda.Clauses.Any(row => row.Patterns.SelectMany(Semantics.Variables).Any(environment.Contains))))
            {
                return null;
            }

            int ordinal = lambda.CoreOrdinal ?? LocalFunctionEntries.ClauseExpressions(lambda.Clauses)
                .SelectMany(LocalFunctionEntries.Walk).Count(node => node is Expr.Fun);
            string name = AnonymousClosureName(function, ordinal);
            if (declared.Contains((name, liftedArity)))
            {
                return null;
            }

            int rewritten = 0;
            bool rebound = false;
            Expr body = BeamTargetedInlining.Rewrite(
                sequence.Items.Count == 2 ? rest[0] : sequence with { Items = [.. sequence.Items.Take(position), .. rest] },
                expression =>
                {
                    if (expression is Expr.Apply { Function: Expr.Variable callee } apply && callee.Name == binding.Name)
                    {
                        rewritten++;

                        return new Expr.Call(null, name, [.. apply.Arguments, .. environment.Select(value => new Expr.Variable(value))])
                        {
                            SourceLine = apply.SourceLine,
                            CanDiscardBifContinuation = apply.CanDiscardContinuation
                        };
                    }

                    return expression;
                },
                pattern =>
                {
                    rebound |= Semantics.Variables(pattern).Contains(binding.Name);

                    return pattern;
                },
                rewriteScope: expression => expression is Expr.Fun ? expression : null
            );
            if (rebound || rewritten != calls || LocalFunctionEntries.Walk(body).OfType<Expr.Variable>().Any(v => v.Name == binding.Name))
            {
                return null;
            }

            declared.Add((name, liftedArity));
            directLambdaOwners.Add((name, liftedArity), function);
            if (environment.Length != 0)
            {
                directCaptureFormals.Add((name, liftedArity), arity);
            }

            var source = lambda.DeclarationLine == 0 ? location : new BeamSourceLocation(lambda.DeclarationFile, lambda.DeclarationLine);

            var clauses = function.Clauses.Select(row => ReferenceEquals(row, entry) ? entry with { Body = body } : row).ToArray();
            var lifted = lambda.Clauses.Select(row => row with
            {
                Patterns = [.. row.Patterns, .. environment.Select(value => new Erlang.Pattern.Variable(value))]
            }).ToArray();

            return (function with { Clauses = clauses }, new FunctionDefinition(name, liftedArity, lifted), source);
        }
    }

    private (IReadOnlyList<FunctionDefinition>, IReadOnlyList<BeamSourceLocation>) ExtractClosedComprehensions(
        IReadOnlyList<FunctionDefinition> functions,
        IReadOnlyList<BeamSourceLocation> locations
    )
    {
        var rewritten = functions.ToArray();
        var helpers = new List<(FunctionDefinition Function, BeamSourceLocation Location)>();
        var declared = functions.Select(function => (function.Name, function.Arity)).ToHashSet();
        var localFunctions = functions.ToDictionary(function => (function.Name, function.Arity));
        for (int index = 0; index < functions.Count; index++)
        {
            var function = functions[index];
            if (LiftClosedCallTarget(function, locations[index], declared) is { } direct)
            {
                rewritten[index] = direct.Parent;
                helpers.Add((direct.Helper, direct.Location));
                continue;
            }

            if ((GeneralEmitter.ExtractDiscardedCursorEffect(
                this,
                function,
                locations[index],
                declared
            )
                ?? GeneralEmitter.ExtractGuardedProjectionLoop(
                    this,
                    function,
                    locations[index],
                    declared
                )
                ?? ExtractMapIteratorPairs(function, locations[index], declared)
                ?? ExtractMapIteratorListProjection(function, locations[index], declared)) is { } iterator)
            {
                rewritten[index] = iterator.Parent;
                helpers.Add((iterator.Helper, iterator.Location));
                continue;
            }

            if (ExtractZippedMapPairs(function, locations[index], declared) is { } zippedMap)
            {
                rewritten[index] = zippedMap.Parent;
                helpers.Add((zippedMap.Helper, zippedMap.Location));
                continue;
            }

            if (ExtractZippedListMapper(
                function,
                locations[index],
                declared,
                localFunctions
            ) is { } zipped)
            {
                helpers.Add(zipped);
                continue;
            }

            if (ExtractWritableBinaryListBuilder(
                function,
                locations[index],
                declared,
                localFunctions
            ) is { } writable)
            {
                helpers.Add(writable);
                continue;
            }

            if ((GeneralEmitter.ExtractCheckedMapIteratorEffects(
                this,
                function,
                locations[index],
                declared
            )
                ?? GeneralEmitter.ExtractMappedCallbackProduct(
                    this,
                    function,
                    locations[index],
                    declared,
                    localFunctions
                )
                ?? GeneralEmitter.ExtractPairedMaps(
                    this,
                    function,
                    locations[index],
                    declared,
                    localFunctions
                )
                ?? GeneralEmitter.ExtractCursorPairs(
                    this,
                    function,
                    locations[index],
                    declared,
                    localFunctions
                )
                ?? GeneralEmitter.ExtractBlockLoop(
                    this,
                    function,
                    locations[index],
                    declared,
                    localFunctions
                )
                ?? GeneralEmitter.ExtractSegmentLoops(
                    this,
                    function,
                    locations[index],
                    declared
                )
                ?? GeneralEmitter.ExtractProjectedSpines(
                    this,
                    function,
                    locations[index],
                    declared,
                    localFunctions
                )
                ?? ExtractNestedListGenerators(function, locations[index], declared)
                ?? ExtractRecursiveListGenerators(
                    function,
                    locations[index],
                    declared,
                    localFunctions
                )) is { } nested)
            {
                rewritten[index] = nested.Parent;
                helpers.AddRange(nested.Helpers);
                continue;
            }

            if (ExtractEmptyComprehensionScan(
                function,
                locations[index],
                declared,
                localFunctions
            ) is { } emptyScan)
            {
                rewritten[index] = emptyScan.Parent;
                helpers.Add((emptyScan.Helper, emptyScan.Location));
                continue;
            }

            if (function.Clauses is [var filteredClause]
                && ExtractCapturedListFilter(
                    function,
                    filteredClause,
                    locations[index],
                    declared
                ) is { } capturedFilter)
            {
                rewritten[index] = function with { Clauses = [filteredClause with { Body = capturedFilter.Body }] };
                helpers.Add((capturedFilter.Helper, capturedFilter.Location));
                continue;
            }

            if (function.Clauses is [var projectionClause])
            {
                string projectionName = MappingName(function.Name, function.Arity);
                if (!declared.Contains((projectionName, 1))
                    && ExtractTupleProjection(projectionClause.Body, projectionName, locations[index]) is { } projection)
                {
                    // Consult the original call graph before the mapper has
                    // replaced the comprehension in its parent's return.
                    if (projectionClause.Body is Expr.ListComprehension original
                        && ReadTupleProjection(original) is { } generatorInput
                        && HasProvenGeneratorInput(
                            function,
                            projectionClause,
                            original,
                            generatorInput.Source.Name,
                            localFunctions
                        ))
                    {
                        properProjectionEntries.Add(projectionName);
                    }

                    declared.Add((projectionName, 1));
                    rewritten[index] = function with { Clauses = [projectionClause with { Body = projection.Body }] };
                    helpers.Add((projection.Helper, projection.Location));
                    if (projection.Body is not Expr.Call { Module: null } call || call.Function != projectionName)
                    {
                        deferredProjections.Add(projectionName);
                    }
                    continue;
                }
            }
            if (ReadTupleKeyFilter(function) is { } filtered)
            {
                string helperName = MappingName(function.Name, function.Arity);
                if (!declared.Add((helperName, 1)))
                {
                    continue;
                }

                var original = function.Clauses[0];
                rewritten[index] = function with
                {
                    Clauses = [original with { Body = new Expr.Call(null, helperName, [filtered.Source]) }]
                };
                var filterHelper = new FunctionDefinition(helperName, 1, [original]);
                var helperLocation = locations[index];
                if (filtered.Comprehension.Source is { } filterLocation)
                {
                    int line = filtered.Comprehension.PreprocessorLine == 0
                        ? filterLocation.Line : filtered.Comprehension.PreprocessorLine;
                    helperLocation = new(filtered.Comprehension.PreprocessorFile ?? helperLocation.File, line);
                }
                helpers.Add((filterHelper, helperLocation));
                continue;
            }
            if (function.Clauses is [var commandClause]
                && commandClause.Body is Expr.Sequence sequence
                && (ExtractWxUnicodeMapping(
                    function,
                    sequence,
                    locations[index],
                    declared
                )
                    ?? ExtractWxOptionMapping(
                        function,
                        sequence,
                        locations[index],
                        declared
                    )) is { } unicode)
            {
                rewritten[index] = function with { Clauses = [commandClause with { Body = unicode.Body }] };
                helpers.Add((unicode.Helper, unicode.Location));
                deferredProjections.Add(unicode.Helper.Name);
                wxUnicodeMappings.Add(unicode.Helper.Name);
                continue;
            }

            if (function.Clauses is [var fieldClause]
                && ExtractListComprehensionHelper(
                    function,
                    fieldClause,
                    locations[index],
                    declared
                ) is { } field)
            {
                rewritten[index] = function with { Clauses = [fieldClause with { Body = field.Body }] };
                helpers.Add((field.Helper, field.Location));
                continue;
            }

            if (function.Clauses is [var capturedClause]
                && ExtractCapturedComprehension(
                    function,
                    capturedClause,
                    locations[index],
                    declared
                ) is { } captured)
            {
                rewritten[index] = function with { Clauses = [capturedClause with { Body = captured.Body }] };
                helpers.Add((captured.Helper, captured.Location));
                continue;
            }

            if (function.Clauses is not [var clause]
                || clause.Body is not Expr.Sequence { Items: [Expr.Match binding, Expr.ListComprehension comprehension] }
                || comprehension is not
                {
                    Items: [var body],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false, Pattern: Pattern.Variable item, Source: Expr.Variable source
                    } generator]
                }
                || binding.Pattern is not Pattern.Variable bound || bound.Name != source.Name
                || item.Name == VariableScopeNames.Wildcard || !ClosedMappingExpression(body, item.Name))
            {
                if (ExtractRecursiveListComprehensions(
                    function,
                    locations[index],
                    declared,
                    localFunctions
                ) is { } recursive)
                {
                    rewritten[index] = recursive.Parent;
                    helpers.AddRange(recursive.Helpers);
                }

                continue;
            }
            Expr mapped = body is Expr.Block block ? block.Body : body;
            if (mapped is not Expr.Call)
            {
                continue;
            }

            string name = MappingName(function.Name, function.Arity);
            if (!declared.Add((name, 1)))
            {
                continue;
            }
            if (item.Name == "BeamComprehensionTail")
            {
                continue;
            }

            var helper = BuildClosedMapping(name, item, mapped);
            rewritten[index] = function with
            {
                Clauses = [clause with { Body = new Expr.Sequence([binding, new Expr.Call(null, name, [source])]) }]
            };
            var location = locations[index];
            if (ReadMappingConversion(mapped) is not null && generator.GeneratorLine != 0)
            {
                location = new(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
            }
            else if (comprehension.Source is { } sourceLocation)
            {
                int line = comprehension.PreprocessorLine == 0 ? sourceLocation.Line : comprehension.PreprocessorLine;
                location = new(comprehension.PreprocessorFile ?? location.File, line);
            }
            helpers.Add((helper, location));
        }

        // A failure stub from inlining belongs to the enclosing module.
        // Once there are also lifted generators, route both kinds through
        // the definition boundaries even if no generator captures a fun.
        hasMixedRecursiveDefinitions |= recursiveDefinitionOrder.Count != 0 && functions.Any(function => function.IsInlineFailure);
        OrderStandaloneComprehensionsWithClosures(functions, helpers);
        if (hasMixedRecursiveDefinitions)
        {
            foreach (var definitions in recursiveDefinitionOrder.Values)
            {
                foreach (var definition in definitions)
                {
                    if (definition.Arity.HasValue)
                    {
                        deferredProjections.Add(definition.Name);
                    }
                }
            }
        }

        helpers.Reverse();

        return helpers.Count == 0
            ? (functions, locations)
            : ([.. rewritten, .. helpers.Select(helper => helper.Function)], [.. locations, .. helpers.Select(helper => helper.Location)]);
    }

    private static (Expr.Sequence Body, FunctionDefinition Helper, BeamSourceLocation Location)? ExtractWxUnicodeMapping(
        FunctionDefinition function,
        Expr.Sequence sequence,
        BeamSourceLocation location,
        HashSet<(string, int)> declared,
        bool option = false
    )
    {
        int index = 0;
        foreach (Expr expression in sequence.Items)
        {
            if (expression is Expr.Match
                {
                    Pattern: Pattern.Variable bound,
                    Value: Expr.ListComprehension
                    {
                        Items: [Expr.Call
                        {
                            Module: "unicode", Function: "characters_to_binary", DynamicRemote: false,
                            Arguments: [var input]
                        } mapped],
                        Qualifiers: [ComprehensionQualifier.Generator
                        {
                            Strict: false, Pattern: Pattern.Variable item, Source: Expr.Variable source
                        } generator]
                    }
                } binding
                && ReadUnicodeMappingInput(input) is { } mappedInput && item.Name == mappedInput.Name
                && item.Name != VariableScopeNames.Wildcard
                && (option
                    ? sequence.Items.Count == 2 && sequence.Items[^1] is Expr.Tuple
                    { Items: [Expr.Literal { Value: Atom }, Expr.Variable result] } && result.Name == bound.Name
                    : sequence.Items.Skip(index + 1).OfType<Expr.Call>().Any(call => IsMappingConsumer(call, bound.Name))))
            {
                string helperName = MappingName(function.Name, function.Arity);
                const string tail = "BeamComprehensionTail";
                if (item.Name == tail || !declared.Add((helperName, 1)))
                {
                    return null;
                }

                var helperLocation = generator.GeneratorLine == 0 ? location
                    : new BeamSourceLocation(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
                var call = new Expr.Call(null, helperName, [source])
                {
                    SourceLine = helperLocation.Line,
                    PreprocessorFile = helperLocation.File
                };
                Expr[] items = sequence.Items.ToArray();
                items[index] = binding with { Value = call };

                return (sequence with { Items = items }, BuildClosedMapping(helperName, item, mapped), helperLocation);
            }

            index++;
        }

        return null;

        bool IsMappingConsumer(Expr.Call call, string name)
        {
            if (call is { Module: "wxe_util", Function: "queue_cmd", DynamicRemote: false })
            {
                return UsesBinding(call.Arguments, name);
            }

            return call is
            {
                DynamicRemote: true, Arguments: [
                Expr.Variable module, Expr.Literal { Value: Atom { Name: "queue_cmd" } },
                Expr.List { Tail: null } operands
            ]
            } && UsesBinding(operands.Items, name) && sequence.Items.Take(index).Any(item => item is Expr.Match
            {
                Pattern: Pattern.Variable binding,
                Value: Expr.Literal { Value: Atom { Name: "wxe_util" } }
            } && binding.Name == module.Name);
        }

        static bool UsesBinding(IReadOnlyList<Expr> operands, string name) =>
            operands.OfType<Expr.Variable>().Any(argument => argument.Name == name);
    }

    private static (string Name, Term? Suffix)? ReadUnicodeMappingInput(Expr input)
    {
        if (input is Expr.Variable variable)
        {
            return (variable.Name, null);
        }

        return input is Expr.List { Items: [Expr.Variable first, ..] } list
            && AttributeLiteral.TryNormalizeConstant(new Expr.List(list.Items.Skip(1).ToArray(), list.Tail), out Term suffix)
            && suffix is Cons { Head: Integer zero, Tail: Nil } && zero.Value.IsZero
            ? (first.Name, suffix) : null;
    }

    private static (Expr.Sequence Body, FunctionDefinition Helper, BeamSourceLocation Location)? ExtractWxOptionMapping(
        FunctionDefinition function,
        Expr.Sequence sequence,
        BeamSourceLocation location,
        HashSet<(string, int)> declared
    )
    {
        if (!sequence.Items.OfType<Expr.Call>().Any(call => call.Module == "wxe_util" && call.Function == "queue_cmd"))
        {
            return null;
        }

        for (int index = 0; index < sequence.Items.Count; index++)
        {
            if (sequence.Items[index] is not Expr.Match { Value: Expr.Fun lambda } binding)
            {
                continue;
            }

            for (int branch = 0; branch < lambda.Clauses.Count; branch++)
            {
                Clause clause = lambda.Clauses[branch];
                if (clause.Body is not Expr.Sequence body
                    || ExtractWxUnicodeMapping(
                        function,
                        body,
                        location,
                        declared,
                        option: true
                    ) is not { } mapping)
                {
                    continue;
                }

                Clause[] clauses = lambda.Clauses.ToArray();
                clauses[branch] = clause with { Body = mapping.Body };
                Expr[] items = sequence.Items.ToArray();
                items[index] = binding with { Value = lambda with { Clauses = clauses } };

                return (sequence with { Items = items }, mapping.Helper, mapping.Location);
            }
        }

        return null;
    }

    private static FunctionDefinition BuildClosedMapping(
        string name,
        Pattern.Variable item,
        Expr mapped,
        Pattern.Variable? capture = null
    ) => BuildRecursiveMapping(
        name,
        item,
        mapped,
        capture is null ? [] : [capture],
        useReservedBindings: capture is not null
    );

    private static FunctionDefinition BuildRecursiveMapping(
        string name,
        Pattern item,
        Expr mapped,
        IReadOnlyList<Pattern.Variable> captures,
        bool useReservedBindings = true,
        bool properInput = false,
        (Expr Expression, bool IsGuard)? filter = null,
        bool discardResult = false,
        BeamSourceLocation? strictGeneratorLocation = null,
        BeamSourceLocation? invalidSourceLocation = null,
        Expr? appendTail = null,
        IReadOnlyList<(Expr Expression, bool IsGuard, int Line)>? orderedFilters = null
    )
    {
        string tail = useReservedBindings ? "@BeamComprehensionTail" : "BeamComprehensionTail";
        string bad = useReservedBindings ? "@BeamComprehensionInput" : "BeamComprehensionInput";
        var ignoredCaptures = captures.Select(_ => new Pattern.Variable(VariableScopeNames.Wildcard)).ToArray();
        var capturedArguments = captures.Select(capture => new Expr.Variable(capture.Name)).ToArray();
        int arity = captures.Count + 1;
        var recur = new Expr.Call(null, name, [new Expr.Variable(tail), .. capturedArguments]);
        Expr? guard = filter is { IsGuard: true } ? filter.Value.Expression : null;
        Expr emit = discardResult ? new Expr.Sequence([mapped, recur]) : new Expr.List([mapped], recur);
        if (filter is { IsGuard: false } condition)
        {
            emit = BuildFilter(condition.Expression, emit, 0);
        }

        if (orderedFilters is not null)
        {
            // Each qualifier reaches the next one only upon success. A guard's
            // failure skips the row, whereas a non-boolean value from an ordinary filter is an error.
            for (int index = orderedFilters.Count - 1; index >= 0; index--)
            {
                var (expression, isGuard, line) = orderedFilters[index];
                emit = isGuard
                    ? new Expr.Case(
                        new Expr.Literal(Term.A("true")),
                        [
                            new([new Pattern.Variable(VariableScopeNames.Wildcard)], expression, emit),
                            new([new Pattern.Variable(VariableScopeNames.Wildcard)], null, recur with { })
                        ]
                    )
                    : BuildFilter(expression, emit, line);
            }
        }

        Clause[] skip = item is Pattern.Variable && guard is null ? [] :
        [
            new(
                [new Pattern.List([new Pattern.Variable(VariableScopeNames.Wildcard)], new Pattern.Variable(tail)), .. captures],
                null,
                recur with { }
            )
        ];
        if (strictGeneratorLocation is { } mismatch && item is not Pattern.Variable)
        {
            const string rejected = "@BeamComprehensionRejected";
            skip =
            [
                new(
                    [new Pattern.List([new Pattern.Variable(rejected)], new Pattern.Variable(VariableScopeNames.Wildcard)),
                        .. ignoredCaptures],
                    null,
                    new Expr.Call(
                        ErlangModuleNames.Module,
                        "error",
                        [new Expr.Tuple([new Expr.Literal(Term.A(ErlangErrorReasons.BadMatch)), new Expr.Variable(rejected)])]
                    )
                    {
                        SourceLine = mismatch.Line,
                        PreprocessorFile = mismatch.File
                    }
                )
            ];
            if (guard is not null)
            {
                // A matched head whose guard fails skips to the next element.
                // Only a head that fails the strict pattern reaches badmatch.
                skip =
                [
                    new(
                        [new Pattern.List([item], new Pattern.Variable(tail)), .. captures],
                        null,
                        recur with { }
                    ),
                    .. skip
                ];
            }
        }

        var finishCaptures = captures.Select((capture, index) =>
            appendTail is Expr.Variable returned && returned.Name == capture.Name ? capture : ignoredCaptures[index]).ToArray();
        Clause[] finish = properInput
            ? [new([new Pattern.Variable(bad), .. finishCaptures], null, appendTail ?? new Expr.Variable(bad))]
            : [
                new([new Pattern.List([], null), .. finishCaptures], null, appendTail ?? new Expr.Literal(Nil.Value)),
                new(
                    [new Pattern.Variable(bad), .. ignoredCaptures],
                    null,
                    new Expr.Call(
                        ErlangModuleNames.Module,
                        "error",
                        [new Expr.Tuple([new Expr.Literal(Term.A(ErlangErrorReasons.BadGenerator)), new Expr.Variable(bad)])]
                    )
                    {
                        SourceLine = invalidSourceLocation?.Line ?? 0,
                        PreprocessorFile = invalidSourceLocation?.File,
                        IsListGeneratorSourceFailure = invalidSourceLocation is { Line: > 0 }
                    }
                )
            ];

        return new FunctionDefinition(name, arity,
        [
            new([new Pattern.List([item], new Pattern.Variable(tail)), .. captures], guard, emit),
            .. skip,
            .. finish
        ])
        {
            HasNilTerminatedMapperResult = !discardResult && appendTail is null
        };

        Expr BuildFilter(Expr expression, Expr next, int line)
        {
            const string invalidFilter = "\0comprehension-filter-result";
            var invalid = new Expr.Call(
                ErlangModuleNames.Module,
                "error",
                [
                    new Expr.Tuple([
                        new Expr.Literal(Term.A(ComprehensionErrorReasons.BadFilter)),
                        new Expr.Variable(invalidFilter)
                    ])
                ]
            )
            { SourceLine = line };

            return new Expr.Case(
                expression,
                [
                    new([new Pattern.Literal(Term.A("true"))], null, next),
                    new([new Pattern.Literal(Term.A("false"))], null, recur with { }),
                    new([new Pattern.Variable(invalidFilter)], null, invalid)
                ]
            );
        }
    }

    private static int RecursiveListBaseResultRegister(FunctionDefinition function)
    {
        var finish = function.Clauses[^1];
        if (finish.Body is not Expr.Variable && function.Clauses.Count > 1)
        {
            finish = function.Clauses[^2];
        }
        if (finish.Body is Expr.Variable result)
        {
            for (int index = 1; index < finish.Patterns.Count; index++)
            {
                if (finish.Patterns[index] is Pattern.Variable capture && result.Name == capture.Name)
                {
                    return index;
                }
            }
        }

        return 0;
    }

    private static bool ClosedMappingExpression(Expr expression, string item) => expression switch
    {
        Expr.Variable variable => variable.Name == item,
        Expr.Block block => ClosedMappingExpression(block.Body, item),
        Expr.Call { DynamicRemote: false } call => call.Arguments.All(argument => ClosedMappingExpression(argument, item)),
        _ => AttributeLiteral.TryNormalizeConstant(expression, out _)
    };
}
