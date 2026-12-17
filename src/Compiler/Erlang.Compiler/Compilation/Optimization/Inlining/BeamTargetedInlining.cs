namespace Erlang.Compiler;

internal static class BeamTargetedInlining
{
    internal const int DefaultAutomaticInlineSize = 24;
    internal const int AutomaticInlineEffort = 150;
    private const int CoreApplyWeight = 3;
    private const int CoreFunctionWeight = 6;
    private const int CoreConstructorWeight = 1;
    private const int CoreElementWeight = 1;
    private const int CoreLiteralWeight = 1;
    private const int CoreArgumentWeight = 1;
    private const int CoreClauseWeight = 1;
    private const int CoreMapPatternWeight = 4;
    private const int CoreMapPairWeight = 3;

    // A constructor dispatch with a catch-all needs no function_clause
    // stub. Account for the whole tree before any caller-specific pruning.
    // cerl_inline charges construction and pattern extraction alike.
    private static int ConstructorDispatchCost(FunctionDefinition function, int budget)
    {
        if (function.Arity < 2 || function.Clauses.Count < 2
            || !BeamModuleCompiler.HasUnconditionalParameters(function.Clauses[^1])
            || !function.Clauses.Any(row => row.Patterns.Any(pattern => pattern is Pattern.List)))
        {
            return 0;
        }

        long size = 0;
        foreach (Clause row in function.Clauses)
        {
            if (row.Guard is not null || row.Body is not Expr.List)
            {
                return 0;
            }

            size += CoreClauseWeight;
            foreach (var pattern in row.Patterns)
            {
                if (Weight(pattern) is not long weight)
                {
                    return 0;
                }

                size += weight;
            }

            foreach (var node in LocalFunctionEntries.Walk(row.Body))
            {
                size += node switch
                {
                    Expr.Variable => 0L,
                    Expr.Literal => CoreLiteralWeight,
                    Expr.Tuple tuple => CoreConstructorWeight + (long)CoreElementWeight * tuple.Items.Count,
                    Expr.List list => (CoreConstructorWeight + 2L * CoreElementWeight) * list.Items.Count
                        + (list.Tail is null ? CoreLiteralWeight : 0),
                    Expr.Call { Module: not null, DynamicRemote: false } call =>
                        CoreApplyWeight + 2L * CoreLiteralWeight + (long)CoreArgumentWeight * call.Arguments.Count,
                    _ => AutomaticInlineEffort
                };
                if (size >= AutomaticInlineEffort || size >= (long)budget + CoreApplyWeight + function.Arity)
                {
                    return 0;
                }
            }
        }

        return (int)size;

        static long? Weight(Pattern pattern) => pattern switch
        {
            Pattern.Variable => 0L,
            Pattern.Literal => CoreLiteralWeight,
            Pattern.Tuple tuple => tuple.Items.Aggregate(
                (long?)(CoreConstructorWeight + (long)CoreElementWeight * tuple.Items.Count),
                (size, part) => size + Weight(part)),
            Pattern.List list => list.Items.Aggregate(
                (CoreConstructorWeight + 2L * CoreElementWeight) * list.Items.Count
                    + (list.Tail is null ? CoreLiteralWeight : Weight(list.Tail)),
                (size, part) => size + Weight(part)
            ),
            _ => null
        };
    }

    private static int GuardedPairDispatchCost(FunctionDefinition function, int budget)
    {
        if (function.Arity < 1 || function.Clauses is not [{ Guard: { } guard, Body: Expr.Sequence body } row]
            || row.Patterns.Any(p => p is not Pattern.Tuple { Items: [Pattern.Variable, Pattern.Variable] })
            || body.Items.Count <= 1 || body.Items[^1] is not Expr.Tuple || body.Items.SkipLast(1).Any(item =>
                item is not Expr.Match { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } }))
            return 0;

        var names = row.Patterns.Cast<Pattern.Tuple>().SelectMany(tuple => tuple.Items.Cast<Pattern.Variable>())
            .Select(v => v.Name).ToArray();
        var seen = names.ToHashSet(StringComparer.Ordinal);
        if (seen.Count != names.Length || seen.Contains(VariableScopeNames.Wildcard))
            return 0;

        // Core charges for the entire constructor pattern and each
        // projected element. Let bindings and variable reads cost zero.
        long size = CoreClauseWeight + function.Arity * (CoreConstructorWeight + 2L * CoreElementWeight);
        var tested = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in LocalFunctionEntries.Walk(guard))
        {
            switch (node)
            {
                case Expr.Binary { Operator: ErlangOperators.AndAlso }:
                case Expr.Variable:
                    break;
                case Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                    Function: AutoImportNames.IsFloat, Arguments: [Expr.Variable value]
                } when tested.Add(value.Name):
                    size += CoreApplyWeight + CoreArgumentWeight;
                    break;
                default:
                    return 0;
            }
        }

        if (!tested.SetEquals(seen))
            return 0;

        foreach (var item in body.Items)
        {
            var value = item is Expr.Match assignment ? assignment.Value : item;
            foreach (var node in LocalFunctionEntries.Walk(value))
            {
                switch (node)
                {
                    case Expr.Variable v when seen.Contains(v.Name):
                        break;
                    case Expr.Tuple tuple:
                        size += CoreConstructorWeight + tuple.Items.Count * CoreElementWeight;
                        break;
                    case Expr.Literal { Value: FloatTerm or Integer }:
                        size += CoreLiteralWeight;
                        break;
                    case Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply or ErlangOperators.Divide }:
                        size += CoreApplyWeight + 2 * CoreArgumentWeight;
                        break;
                    case Expr.Call { Module: MathNativeNames.Module, DynamicRemote: false } call:
                        size += CoreApplyWeight + call.Arguments.Count * CoreArgumentWeight;
                        break;
                    default:
                        return 0;
                }
            }

            if (item is Expr.Match { Pattern: Pattern.Variable local } && !seen.Add(local.Name))
                return 0;
        }

        return size < budget + (long)CoreApplyWeight + function.Arity && size < AutomaticInlineEffort ? (int)size : 0;
    }

    // cerl_inline:i_fun/5 visits the body in value context. A captured
    // closure is not free: opening it at each call site would copy every
    // retained clause, including its pattern projections and arithmetic.
    private static bool ExceedsCallbackBudget(Clause clause, int budget)
    {
        if (clause.Body is not Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses.Count: > 1 }, ..] })
            return false;

        const int functionWeight = 6;
        long limit = budget + (long)CoreApplyWeight + clause.Patterns.Count;
        long size = 0;
        foreach (var expression in LocalFunctionEntries.Walk(clause.Body))
        {
            size += expression switch
            {
                Expr.Fun closure => functionWeight + closure.Clauses.Sum(row =>
                    CoreClauseWeight + row.Patterns.Sum(PatternCost)),
                Expr.Call call => CoreApplyWeight + call.Arguments.Count * CoreArgumentWeight,
                Expr.Apply apply => CoreApplyWeight + apply.Arguments.Count * CoreArgumentWeight,
                Expr.Binary
                {
                    Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply
                    or ErlangOperators.Divide
                } => CoreApplyWeight + 2 * CoreArgumentWeight,
                Expr.Tuple tuple => CoreConstructorWeight + tuple.Items.Count * CoreElementWeight,
                Expr.Literal => CoreLiteralWeight,
                _ => 0L
            };
            if (size >= limit || size >= AutomaticInlineEffort)
                return true;
        }

        return false;

        static long PatternCost(Pattern pattern) => pattern switch
        {
            Pattern.Tuple tuple => CoreConstructorWeight + tuple.Items.Count * CoreElementWeight + tuple.Items.Sum(PatternCost),
            Pattern.List list => (CoreConstructorWeight + 2 * CoreElementWeight) * list.Items.Count
                + list.Items.Sum(PatternCost) + (list.Tail is null ? CoreLiteralWeight : PatternCost(list.Tail)),
            AliasPattern alias => PatternCost(alias.Left) + PatternCost(alias.Right),
            Pattern.Literal => CoreLiteralWeight,
            _ => 0L
        };
    }

    // sys_core_inline measures the original v3_core body, before folding.
    // Count the entry case, its argument values and generated failure arm.
    // An unknown shape cannot establish a strictly smaller nested target.
    private static int? OriginalBodyWeight(FunctionDefinition function)
    {
        const int node = 1;
        const int functionFailure = 6;
        const int zeroArityFailure = 5;
        const int matchFailure = 8;
        const int bindTemporary = 3;
        const int callAndTarget = 2;
        const int remoteAndTarget = 3;
        int arity = function.Arity;
        int inputs = arity == 1 ? node : node + arity;
        int failure = arity == 0 ? zeroArityFailure : functionFailure + 2 * arity;

        return node + inputs + failure + Clauses(function.Clauses);

        static int? Clauses(IReadOnlyList<Clause> rows)
        {
            int? size = 0;
            foreach (var row in rows)
            {
                if (row.Guard is not null)
                {
                    return null;
                }

                size += node + node + Expression(row.Body);
                foreach (Pattern pattern in row.Patterns)
                {
                    size += PatternWeight(pattern);
                }
            }

            return size;
        }

        static int? PatternWeight(Pattern pattern)
        {
            int? weight;
            switch (pattern)
            {
                case Pattern.Variable or Pattern.Literal:
                    return node;
                case Pattern.Tuple tuple:
                    weight = node;
                    foreach (Pattern item in tuple.Items)
                    {
                        weight += PatternWeight(item);
                    }

                    return weight;
                case Pattern.List list:
                    weight = list.Tail is null ? node : PatternWeight(list.Tail);
                    foreach (Pattern item in list.Items)
                    {
                        weight += node + PatternWeight(item);
                    }

                    return weight;
                default:
                    return null;
            }
        }

        static int? Operand(Expr expression) => expression switch
        {
            Expr.Block block => Operand(block.Body),
            Expr.Variable or Expr.Literal or Expr.List or Expr.Tuple or Expr.RecordConstruction => Expression(expression),
            _ => bindTemporary + Expression(expression)
        };

        static int? Arguments(IReadOnlyList<Expr> arguments)
        {
            int? total = 0;
            foreach (Expr argument in arguments)
            {
                total += Operand(argument);
            }

            return total;
        }

        static int? Expression(Expr expression)
        {
            switch (expression)
            {
                case Expr.Literal or Expr.Variable:
                    return node;
                case Expr.Block block:
                    return Expression(block.Body);
                case Expr.Call { DynamicRemote: false } call:
                    return (call.Module is null ? callAndTarget : remoteAndTarget) + Arguments(call.Arguments);
                case Expr.Binary binary when binary.Operator is not (ErlangOperators.AndAlso or ErlangOperators.OrElse):
                    return remoteAndTarget + Operand(binary.Left) + Operand(binary.Right);
                case Expr.RecordConstruction { Wildcard: null } record:
                    return Expression(RecordExpressions.Create(record));
                case Expr.Tuple tuple:
                    return node + Arguments(tuple.Items);
                case Expr.List list:
                    return AttributeLiteral.TryNormalizeConstant(list, out _) ? node
                        : list.Items.Count + Arguments(list.Items) + (list.Tail is null ? node : Operand(list.Tail));
                case Expr.Sequence { Items.Count: > 1 } sequence when sequence.Items.SkipLast(1).All(step =>
                    step is Expr.Match { Pattern: Pattern.Variable }):
                    int? total = Expression(sequence.Items[^1]);
                    foreach (Expr.Match assignment in sequence.Items.SkipLast(1).Cast<Expr.Match>())
                    {
                        // A plain binding contributes c_let and its c_var.
                        total += node + node + Expression(assignment.Value);
                    }

                    return total;
                case Expr.Sequence { Items: [Expr.Match match, Expr result] }:
                    return node + Expression(match.Value) + matchFailure + node + PatternWeight(match.Pattern)
                        + node + Expression(result);
                case Expr.Case selection:
                    return node + Expression(selection.Value) + matchFailure + Clauses(selection.Clauses);
                case Expr.If decision:
                    // v3_core builds case <> and appends a failure clause:
                    // c_clause, true guard, c_primop, match_fail and if_clause.
                    const int ifFailure = 5;
                    int? cost = node + node + ifFailure;
                    foreach (var row in decision.Clauses)
                    {
                        int? guard = row.Guard switch
                        {
                            Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } => node,
                            Expr.RecordTest { Value: Expr.Variable, Arity: > 0 } => remoteAndTarget + 3 * node,
                            Expr.Call
                            {
                                Module: ErlangModuleNames.Module, Function: RecordPredicateNames.IsRecord,
                                DynamicRemote: false, Arguments: [Expr.Variable, Expr.Literal { Value: Atom },
                                    Expr.Literal { Value: Integer }]
                            } => remoteAndTarget + 3 * node,
                            _ => null
                        };
                        if (row.Patterns.Count != 0 || guard is null)
                        {
                            return null;
                        }

                        cost += node + guard + Expression(row.Body);
                    }

                    return cost;
                default:
                    return null;
            }
        }
    }

    internal static (IReadOnlyList<FunctionDefinition>, IReadOnlyList<BeamSourceLocation>) Apply(
        ModuleDefinition module,
        IReadOnlyList<BeamSourceLocation> locations,
        IReadOnlySet<(string Name, int Arity)> exports,
        BeamReleaseLeafInliningPlan profileInlining = default
    )
    {
        var targets = new Dictionary<(string, int), (Term? Constant, int Argument, Expr.Match? ListCheck, Clause? Template)>();
        var dispatches = new Dictionary<(string, int), (FunctionDefinition Function, BeamSourceLocation Location)>();
        var failureStubs = new Dictionary<(string, int), (FunctionDefinition Function, BeamSourceLocation Location)>();
        var automaticCosts = new Dictionary<(string, int), int>();
        var releaseTargets = new HashSet<(string, int)>();
        var closedListDispatches = new HashSet<(string, int)>();
        var recursiveListDispatches = new Dictionary<(string, int), (string, int)>();
        var predicateAdapters = new Dictionary<(string, int), (string Name, int Arity)?>();
        var constructorTemplates = new HashSet<(string, int)>();
        var defaultConstructors = new HashSet<(string, int)>();
        var recordAdapters = new HashSet<(string, int)>();
        ILookup<(string, int), (Clause Row, Expr.Call Call)>? recordAdapterSites = null;
        var releaseMapCallbacks = new HashSet<(string, int)>();
        var substitutedReleaseTargets = new HashSet<(string, int)>();
        bool sourceAutomatic = module.AutomaticInlining && !profileInlining.SuppressAutomatic;
        for (int index = 0; index < module.DeclaredFunctions.Count; index++)
        {
            var function = module.DeclaredFunctions[index];
            var signature = (function.Name, function.Arity);
            if (!module.InlineTargets.Contains(signature))
            {
                if ((!sourceAutomatic && profileInlining.Size is null) || module.DeclaredNifs?.Contains(signature) == true
                    || function.Name == module.OnLoadFunction && function.Arity == 0)
                {
                    continue;
                }
                if (!exports.Contains(signature)
                    && ConstructorDispatchCost(
                        function,
                        sourceAutomatic
                        ? module.AutomaticInlineSize ?? DefaultAutomaticInlineSize
                        : profileInlining.Size.GetValueOrDefault()
                    ) is > 0 and var dispatchCost)
                {
                    dispatches.Add(signature, (function, locations[index]));
                    automaticCosts.Add(signature, dispatchCost);

                    continue;
                }

                if (sourceAutomatic && !exports.Contains(signature)
                    && GuardedPairDispatchCost(function, module.AutomaticInlineSize ?? DefaultAutomaticInlineSize) is > 0 and var pairCost)
                {
                    dispatches.Add(signature, (function, locations[index]));
                    automaticCosts.Add(signature, pairCost);
                    continue;
                }

                static bool IsLeadingMarker(
                    Pattern shape,
                    Pattern binding,
                    string name,
                    Atom expected
                ) =>
                    shape is Pattern.List
                    {
                        Items: [Pattern.Literal { Value: Atom key }],
                        Tail: Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    }
                    && key.Equals(expected) && binding is Pattern.Variable variable && name == variable.Name;

                // cerl_inline counts variable uses and case dispatch itself
                // as zero. Do not duplicate the argument, even for a call
                // nested in a closure. The dispatch rewriter binds it once.
                if (function.Arity == 1 && !module.HasOtherCompileOptions && !exports.Contains(signature)
                    && function.Clauses is [
                    { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable whole },
                    {
                        Guard: null, Patterns: [Pattern.Variable rest],
                        Body: Expr.List
                        {
                            Items: [Expr.Literal { Value: Atom marker }], Tail: Expr.Binary
                            {
                                Operator: ErlangOperators.SubtractList, Left: Expr.Variable input, Right: var removal
                            }
                        }
                    }]
                    && rest.Name != VariableScopeNames.Wildcard && rest.Name == input.Name
                    && whole.Name != VariableScopeNames.Wildcard
                    && (IsLeadingMarker(
                        alias.Left,
                        alias.Right,
                        whole.Name,
                        marker
                    )
                        || IsLeadingMarker(
                            alias.Right,
                            alias.Left,
                            whole.Name,
                            marker
                        ))
                    && AttributeLiteral.TryNormalizeConstant(removal, out var removed)
                    && removed.Equals(Term.List(marker)))
                {
                    const int cons = CoreConstructorWeight + 2 * CoreElementWeight;
                    const int cost = 2 * CoreClauseWeight + 2 * cons + CoreApplyWeight
                        + 2 * CoreArgumentWeight + 3 * CoreLiteralWeight;
                    int budgetForRows = sourceAutomatic ? module.AutomaticInlineSize ?? DefaultAutomaticInlineSize
                        : profileInlining.Size.GetValueOrDefault();
                    if (cost < budgetForRows + (long)CoreApplyWeight + function.Arity && cost < AutomaticInlineEffort)
                    {
                        dispatches.Add(signature, (function, locations[index]));
                        automaticCosts.Add(signature, cost);

                        continue;
                    }
                }

                if (!sourceAutomatic && profileInlining.Size is int budget && function.Arity == 1
                    && function.Clauses.Count > 1 && !exports.Contains(signature)
                    && IsSmallListDispatch(function, budget))
                {
                    dispatches.Add(signature, (function, locations[index]));
                    releaseTargets.Add(signature);

                    continue;
                }
                if (function.Clauses is not [{ Guard: null } candidate]
                    || !BeamModuleCompiler.HasUnconditionalParameters(candidate))
                {
                    continue;
                }

                if (sourceAutomatic)
                {
                    int limit = module.AutomaticInlineSize ?? DefaultAutomaticInlineSize;
                    if (ExceedsCallbackBudget(candidate, limit))
                    {
                        continue;
                    }

                    int cost = 0;
                    foreach (Expr expression in LocalFunctionEntries.Walk(candidate.Body))
                    {
                        if (++cost > limit || !IsTemplateExpression(expression))
                        {
                            cost = 0;
                            break;
                        }
                    }

                    if (cost == 0 || ReadListReduction(candidate) is not null)
                    {
                        continue;
                    }

                    automaticCosts.Add(signature, cost);
                }
                else if (profileInlining.Size is int size)
                {
                    if (IsBoundedReleaseMapCallback(candidate, size))
                    {
                        releaseMapCallbacks.Add(signature);
                    }
                    else if (IsRecordAdapter(function, candidate, size))
                    {
                        recordAdapters.Add(signature);
                    }
                    else if (IsBoundedDefaultConstructor(function, candidate, size))
                    {
                        constructorTemplates.Add(signature);
                        defaultConstructors.Add(signature);
                    }
                    else if (IsRecordConstructorTemplate(function, candidate, size))
                    {
                        constructorTemplates.Add(signature);
                    }
                    else if (!IsPredicateAdapter(function, candidate, size)
                        && !IsBoundedReleaseLeaf(candidate, size) && !IsBoundedReleaseDispatch(candidate, size)
                        && (exports.Contains(signature) || !IsBoundedScalarAdapter(candidate, size))
                        && !IsForwardingAdapter(function, candidate, size)
                        && !IsBoundedCallTemplate(function, candidate, size)
                        && !IsProjectedMembership(function, candidate, size)
                        && !IsFilterAdapter(function, candidate, size))
                    {
                        continue;
                    }

                    releaseTargets.Add(signature);
                }
                else
                {
                    continue;
                }
            }
            if (function.Clauses is not [{ Guard: null } clause] || !BeamModuleCompiler.HasUnconditionalParameters(clause))
            {
                if (function.Clauses.All(clause => clause.Patterns.All(IsTemplatePattern))
                    && LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk).All(IsTemplateExpression))
                {
                    dispatches.Add(signature, (function, locations[index]));
                    continue;
                }

                throw Unsupported(signature);
            }

            if (AttributeLiteral.TryNormalizeConstant(clause.Body, out Term constant))
            {
                targets.Add(signature, (constant, -1, null, null));
                continue;
            }
            if (clause.Body is Expr.Variable variable)
            {
                int argument = Array.FindIndex(clause.Patterns.Cast<Pattern.Variable>().ToArray(), pattern => pattern.Name == variable.Name);
                if (argument >= 0)
                {
                    targets.Add(signature, (null, argument, null, null));
                    continue;
                }
            }
            if (ReadListReduction(clause) is { } check)
            {
                targets.Add(signature, (null, 0, check, null));
                continue;
            }

            if (LocalFunctionEntries.Walk(clause.Body).All(IsTemplateExpression))
            {
                targets.Add(signature, (null, -1, null, clause));
                continue;
            }

            throw Unsupported(signature);
        }
        if (targets.Count + dispatches.Count - automaticCosts.Count - releaseTargets.Count != module.InlineTargets.Count)
        {
            throw Unsupported(module.InlineTargets.First(signature =>
                !targets.ContainsKey(signature) && !dispatches.ContainsKey(signature)));
        }

        var functions = new List<FunctionDefinition>();
        var lines = new List<BeamSourceLocation>();
        var originalWeights = module.DeclaredFunctions
            .Where(item => module.InlineTargets.Contains((item.Name, item.Arity)))
            .ToDictionary(item => (item.Name, item.Arity), OriginalBodyWeight);
        int freshBinding = 0;
        for (int index = 0; index < module.DeclaredFunctions.Count; index++)
        {
            var function = module.DeclaredFunctions[index];
            var signature = (function.Name, function.Arity);
            var clauses = new List<Clause>(function.Clauses.Count);
            foreach (var clause in function.Clauses)
            {
                Clause rewritten = clause;
                if (targets.TryGetValue(signature, out var own) && own.ListCheck is { } ownCheck)
                {
                    rewritten = clause with { Body = CheckList(ownCheck, (Expr.Variable)ownCheck.Value) };
                }
                else if (clause.Body is Expr.Call { Module: null, DynamicRemote: false } call
                    && targets.TryGetValue((call.Function, call.Arguments.Count), out var target)
                    && call.Arguments.All(argument => argument is Expr.Variable || AttributeLiteral.TryNormalizeConstant(argument, out _)))
                {
                    if (target.ListCheck is { } listCheck)
                    {
                        if (call.Arguments[target.Argument] is Expr.Variable input
                            && function.Clauses.Count == 1 && clause.Guard is null
                            && BeamModuleCompiler.HasUnconditionalParameters(clause))
                        {
                            rewritten = clause with { Body = CheckList(listCheck, input) };
                        }
                    }
                }

                var active = new HashSet<(string, int)> { signature };
                int remainingEffort = AutomaticInlineEffort;
                int explicitDepth = 0;
                int? enclosingWeight = null;
                rewritten = rewritten with
                {
                    Body = Rewrite(rewritten.Body, Inline, rewriteScope: RewriteGeneratorScope),
                    Guard = rewritten.Guard is { } guard ? Rewrite(guard, Inline, rewriteScope: RewriteGeneratorScope) : null
                };

                // sys_core_inline visits the generated loop and its qualifiers.
                // Only explicitly selected callees participate in this pass.
                // Reuse the normal operand bindings and the current recursion
                // stack while keeping automatic heuristics outside this scope.
                Expr? RewriteGeneratorScope(Expr expression)
                {
                    if (originalWeights.Count == 0 || expression is not
                        (Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension))
                    {
                        return null;
                    }

                    return Rewrite(
                        expression,
                        node => node is Expr.Call { Module: null, DynamicRemote: false } call
                            && originalWeights.ContainsKey((call.Function, call.Arguments.Count)) ? Inline(node) : node,
                        rewriteComprehensions: true
                    );
                }

                Expr Inline(Expr expression)
                {
                    if (expression is not Expr.Call { Module: null, DynamicRemote: false } local)
                    {
                        return expression;
                    }

                    var targetKey = (local.Function, local.Arguments.Count);
                    // inline_inline substitutes smaller original bodies once.
                    // inline_func then uses these prepared copies without
                    // revisiting calls inserted by that substitution.
                    bool explicitTarget = originalWeights.TryGetValue(targetKey, out var weight);
                    if (explicitTarget && (explicitDepth > 1
                        || explicitDepth == 1 && !(weight < enclosingWeight)))
                    {
                        return expression;
                    }

                    bool dispatch = dispatches.TryGetValue(targetKey, out var branchTarget);
                    bool releaseLeaf = releaseTargets.Contains(targetKey);
                    bool constructor = constructorTemplates.Contains(targetKey);
                    bool predicate = predicateAdapters.TryGetValue(targetKey, out var pendingCallback);
                    if (predicate && (pendingCallback == signature || local.Arguments[0] is not Expr.Variable
                        || !IsPredicateInput(local.Arguments[1])))
                    {
                        return expression;
                    }

                    if ((!dispatch && !targets.ContainsKey(targetKey))
                        || releaseLeaf && !predicate && !recordAdapters.Contains(targetKey)
                            && !local.Arguments.All(argument => IsInlineOperand(argument, constructor))
                        || recursiveListDispatches.TryGetValue(targetKey, out var sibling)
                            && (sibling == signature || local.Arguments[0] is not Expr.Variable)
                        || closedListDispatches.Contains(targetKey) && local.Arguments[0] is not Expr.Variable
                        || releaseMapCallbacks.Contains(targetKey) && !local.Arguments.All(argument => argument is Expr.Variable)
                        || automaticCosts.TryGetValue(targetKey, out int cost) && cost > remainingEffort
                        || !active.Add(targetKey))
                    {
                        return expression;
                    }

                    int? outerWeight = enclosingWeight;
                    if (explicitTarget)
                    {
                        enclosingWeight = weight;
                        explicitDepth++;
                    }

                    remainingEffort -= cost;
                    if (releaseLeaf)
                    {
                        substitutedReleaseTargets.Add(targetKey);
                    }

                    var evaluation = new List<Expr>();
                    var operands = new Expr[local.Arguments.Count];
                    for (int index = 0; index < operands.Length; index++)
                    {
                        Expr argument = local.Arguments[index];
                        // A constructed actual precedes calls in record defaults.
                        // Keep the binding so sinking cannot invert those events.
                        bool beforeDefaults = defaultConstructors.Contains(targetKey) && !IsImmutableReleaseOperand(argument);
                        if (predicate || !beforeDefaults && IsInlineOperand(argument, constructor)
                            || recordAdapters.Contains(targetKey) && IsVariableList(argument))
                        {
                            operands[index] = argument;
                            continue;
                        }

                        string temporary = FreshBinding();
                        evaluation.Add(new Expr.Match(new Pattern.Variable(temporary), argument));
                        operands[index] = new Expr.Variable(temporary);
                    }

                    Expr body;
                    if (dispatch)
                    {
                        var branches = new List<Clause>();
                        foreach (Clause branch in branchTarget.Function.Clauses)
                        {
                            var names = new Dictionary<string, Expr>(StringComparer.Ordinal);
                            Pattern[] patterns = branch.Patterns.Select(pattern => RewritePattern(pattern, names)).ToArray();
                            Expr? branchGuard = branch.Guard is { } guard ? RewriteTemplate(guard, names) : null;
                            branches.Add(new([new Pattern.Tuple(patterns)], branchGuard, RewriteTemplate(branch.Body, names)));
                        }
                        if (!closedListDispatches.Contains(targetKey)
                            && !branchTarget.Function.Clauses.Any(branch => branch.Guard is null
                            && BeamModuleCompiler.HasUnconditionalParameters(branch)))
                        {
                            string stub = FormattableString.Invariant($"-inlined-{local.Function}/{local.Arguments.Count}-");
                            failureStubs.TryAdd(targetKey, (new FunctionDefinition(stub, local.Arguments.Count, [])
                            {
                                IsInlineFailure = true
                            }, branchTarget.Location));
                            branches.Add(new([new Pattern.Variable(VariableScopeNames.Wildcard)], null,
                                local with { Function = stub, Arguments = operands }));
                        }
                        body = new Expr.Case(new Expr.Tuple(operands), branches);
                    }
                    else if (targets[targetKey] is { ListCheck: { } listCheck, Argument: var checkedArgument })
                    {
                        body = CheckList(listCheck, operands[checkedArgument]);
                    }
                    else if (targets[targetKey] is { Constant: { } constant })
                    {
                        body = new Expr.Literal(constant);
                    }
                    else if (targets[targetKey].Template is not { } template)
                    {
                        body = operands[targets[targetKey].Argument];
                    }
                    else
                    {
                        var arguments = new Dictionary<string, Expr>(StringComparer.Ordinal);
                        for (int index = 0; index < template.Patterns.Count; index++)
                        {
                            var parameter = (Pattern.Variable)template.Patterns[index];
                            if (parameter.Name != VariableScopeNames.Wildcard)
                            {
                                arguments.Add(parameter.Name, operands[index]);
                            }
                        }

                        body = RewriteTemplate(template.Body, arguments);
                    }

                    Expr RewriteTemplate(Expr template, Dictionary<string, Expr> arguments) =>
                        Rewrite(
                            template,
                            node => node switch
                        {
                            Expr.Variable variable => arguments[variable.Name],
                            Expr.Match match => match with { Pattern = RewritePattern(match.Pattern, arguments) },
                            _ => Inline(node)
                        },
                            pattern => RewritePattern(pattern, arguments),
                            rewriteScope: expression => expression switch
                        {
                            Expr.Fun fun => RewriteClosure(fun, arguments),
                            Expr.ListComprehension comprehension => RewriteListComprehension(comprehension, arguments),
                            _ => null
                        }
                        );

                    Expr.ListComprehension RewriteListComprehension(
                        Expr.ListComprehension comprehension,
                        Dictionary<string, Expr> outer
                    )
                    {
                        var scope = new Dictionary<string, Expr>(outer, StringComparer.Ordinal);
                        var qualifiers = new List<ComprehensionQualifier>(comprehension.Qualifiers.Count);
                        foreach (var qualifier in comprehension.Qualifiers)
                        {
                            if (qualifier is ComprehensionQualifier.Generator generator)
                            {
                                Expr source = RewriteTemplate(generator.Source, scope);
                                foreach (string name in Semantics.Variables(generator.Pattern))
                                {
                                    scope.Remove(name);
                                }

                                qualifiers.Add(generator with { Source = source, Pattern = RewritePattern(generator.Pattern, scope) });
                            }
                            else if (qualifier is ComprehensionQualifier.Filter filter)
                            {
                                qualifiers.Add(filter with { Expression = RewriteTemplate(filter.Expression, scope) });
                            }
                            else
                            {
                                throw Unsupported(targetKey);
                            }
                        }

                        return comprehension with
                        {
                            Items = comprehension.Items.Select(item => RewriteTemplate(item, scope)).ToArray(),
                            Qualifiers = qualifiers
                        };
                    }

                    Expr.Fun RewriteClosure(Expr.Fun fun, Dictionary<string, Expr> outer)
                    {
                        string? self = fun.SelfName is null ? null : FreshBinding();
                        var clauses = new List<Clause>(fun.Clauses.Count);
                        foreach (Clause clause in fun.Clauses)
                        {
                            var scope = new Dictionary<string, Expr>(outer, StringComparer.Ordinal);
                            foreach (string parameter in clause.Patterns.SelectMany(Semantics.Variables))
                            {
                                scope.Remove(parameter);
                            }
                            if (self is not null)
                            {
                                scope[fun.SelfName!] = new Expr.Variable(self);
                            }

                            var patterns = clause.Patterns.Select(pattern => RewritePattern(pattern, scope)).ToArray();
                            Expr? guard = clause.Guard is { } condition ? RewriteTemplate(condition, scope) : null;
                            clauses.Add(clause with
                            {
                                Patterns = patterns,
                                Guard = guard,
                                Body = RewriteTemplate(clause.Body, scope)
                            });
                        }

                        return fun with
                        {
                            Clauses = clauses,
                            SelfName = self
                        };
                    }

                    Pattern RewritePattern(Pattern pattern, Dictionary<string, Expr> arguments)
                    {
                        switch (pattern)
                        {
                            case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                            case Pattern.Literal:
                                return pattern;
                            case Pattern.Variable variable:
                                if (!arguments.TryGetValue(variable.Name, out Expr? binding))
                                {
                                    binding = new Expr.Variable(FreshBinding());
                                    arguments.Add(variable.Name, binding);
                                }

                                return binding is Expr.Variable renamed
                                    ? new Pattern.Variable(renamed.Name)
                                    : AttributeLiteral.TryNormalizeConstant(binding, out Term literal)
                                        ? new Pattern.Literal(literal) : throw Unsupported(targetKey);
                            case AliasPattern alias:
                                return alias with
                                {
                                    Left = RewritePattern(alias.Left, arguments),
                                    Right = RewritePattern(alias.Right, arguments)
                                };
                            case MapPattern map:
                                Expr[] keys = map.Fields.Select(field => RewriteTemplate(field.Key, arguments)).ToArray();

                                return map with
                                {
                                    Fields = map.Fields.Select((field, index) => field with
                                    {
                                        Key = keys[index],
                                        Value = RewritePattern(field.Value, arguments)
                                    }).ToArray()
                                };
                            case BitPattern bits:
                                return bits with
                                {
                                    Segments = bits.Segments.Select(segment =>
                                    {
                                        Expr? size = segment.Specification.Size is { } expression
                                            ? RewriteTemplate(expression, arguments) : null;

                                        return segment with
                                        {
                                            Value = RewritePattern(segment.Value, arguments),
                                            Specification = segment.Specification with { Size = size }
                                        };
                                    }).ToArray()
                                };
                            case Pattern.Tuple tuple:
                                return tuple with { Items = tuple.Items.Select(item => RewritePattern(item, arguments)).ToArray() };
                            case Pattern.List list:
                                return list with
                                {
                                    Items = list.Items.Select(item => RewritePattern(item, arguments)).ToArray(),
                                    Tail = list.Tail is null ? null : RewritePattern(list.Tail, arguments)
                                };
                            default:
                                throw Unsupported(targetKey);
                        }
                    }
                    if (explicitTarget)
                    {
                        explicitDepth--;
                        enclosingWeight = outerWeight;
                    }

                    active.Remove(targetKey);

                    return evaluation.Count == 0 ? body : new Expr.Sequence([.. evaluation, body]);
                }

                string FreshBinding() => FormattableString.Invariant($"$inline{freshBinding++}");
                clauses.Add(rewritten);
            }
            functions.Add(function with { Clauses = clauses });
            lines.Add(locations[index]);
        }

        foreach (var (stub, location) in failureStubs.Values.OrderBy(entry => entry.Function.Name, StringComparer.Ordinal))
        {
            functions.Add(stub);
            lines.Add(location);
        }

        return BeamSourceReachability.Retain(
            functions,
            lines,
            IsInliningRoot
        );

        bool IsProjectedMembership(FunctionDefinition adapter, Clause clause, int baseSize)
        {
            if (clause.Patterns is not [Pattern.Variable parameter]
                || clause.Body is not Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                    Arguments: [Expr.Literal, Expr.RecordAccess { Value: Expr.Variable input } access]
                } || parameter.Name != input.Name || parameter.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            long cost = 2 * CoreApplyWeight + 3 * (CoreArgumentWeight + CoreLiteralWeight) + CoreClauseWeight;
            if (cost >= (long)baseSize + CoreApplyWeight + adapter.Arity || cost >= AutomaticInlineEffort)
            {
                return false;
            }

            // A failed projection must keep its original frame. A successful projection is followed by
            // a tail call, so even an improper list fails in the same external member/2 frame.
            return BeamModuleCompiler.ProveInlineRecordShape(
                module,
                exports,
                adapter,
                access
            );
        }

        bool IsPredicateAdapter(FunctionDefinition target, Clause clause, int budget)
        {
            if (clause.Patterns is not [Pattern.Variable key, Pattern.Variable input]
                || exports.Contains((target.Name, target.Arity))
                || key.Name == VariableScopeNames.Wildcard || input.Name == VariableScopeNames.Wildcard
                || clause.Body is not Expr.Call
                {
                    Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Any or ListModuleNames.All,
                    Arguments: [Expr.Fun
                    {
                        SelfName: null, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Variable parameter],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable outer, Expr.Variable item]
                            } invoke
                        }]
                    }, Expr.Variable source]
                } || source.Name != input.Name || outer.Name != key.Name || parameter.Name == key.Name
                || item.Name != parameter.Name || item.Name == VariableScopeNames.Wildcard
                || invoke.Function == target.Name || module.DeclaredNifs?.Contains((invoke.Function, invoke.Arguments.Count)) == true
                || !module.DeclaredFunctions.Any(fn => fn.Name == invoke.Function && fn.Arity == invoke.Arguments.Count))
            {
                return false;
            }

            // Charge two applications plus the value closure, its clause and
            // each parameter. Actual arguments are pure and used exactly once.
            long cost = 2 * (CoreApplyWeight + 2 * CoreArgumentWeight) + CoreConstructorWeight
                + CoreClauseWeight + CoreArgumentWeight;
            if (cost >= (long)budget + CoreApplyWeight + target.Arity || cost >= AutomaticInlineEffort)
            {
                return false;
            }

            foreach (var caller in module.DeclaredFunctions)
            {
                foreach (var node in LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk))
                {
                    if (node is not Expr.Call { Module: null, DynamicRemote: false } use
                        || use.Function != target.Name || use.Arguments.Count != target.Arity)
                    {
                        continue;
                    }

                    // When the callback's body is reached while expanding the wrapper,
                    // a recursive reference to the pending binding stays out of line.
                    var callee = (invoke.Function, invoke.Arguments.Count);
                    predicateAdapters.Add((target.Name, target.Arity),
                        (caller.Name, caller.Arity) == callee ? null : callee);

                    return true;
                }
            }

            return false;
        }

        static bool IsPredicateInput(Expr value) => value is Expr.Variable
            || value is Expr.List { Items.Count: 1 or 2, Tail: null or Expr.Variable } list
                && list.Items.All(item => item is Expr.Variable);

        static bool IsVariableList(Expr value) => value is Expr.List { Tail: null } list
            && list.Items.All(item => item is Expr.Variable);

        // cerl_inline charges for applications and constructed fields. A
        // literal subtree is a single operand. Keep the substitution within
        // record builders whose arguments need no observable evaluation.
        bool IsRecordAdapter(FunctionDefinition target, Clause clause, int baseSize)
        {
            if (exports.Contains((target.Name, target.Arity))
                || clause.Body is not (Expr.RecordConstruction or Expr.Sequence { Items: [.., Expr.Call] }))
            {
                return false;
            }

            var names = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            bool applied = false;
            long limit = Math.Min(AutomaticInlineEffort, (long)baseSize + CoreApplyWeight + target.Arity);
            if (!Charge(clause.Body) || !applied)
            {
                return false;
            }

            recordAdapterSites ??= module.DeclaredFunctions.SelectMany(caller => caller.Clauses)
                .SelectMany(row => LocalFunctionEntries.ClauseExpressions([row]).SelectMany(LocalFunctionEntries.Walk)
                    .OfType<Expr.Call>().Where(call => call is { Module: null, DynamicRemote: false })
                    .Select(call => (Row: row, Call: call)))
                .ToLookup(site => (site.Call.Function, site.Call.Arguments.Count));
            var sites = recordAdapterSites[(target.Name, target.Arity)];

            return sites.Any() && sites.All(site => site.Row.Guard is null
                && site.Row.Patterns is [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, ..] }, .., Pattern.List { Tail: null }]
                && site.Row.Body is Expr.Sequence { Items: [.., Expr.RecordConstruction] }
                && site.Call.Arguments.All(a => IsImmutableReleaseOperand(a) || IsVariableList(a)));

            bool Charge(Expr value)
            {
                if (limit <= 0)
                {
                    return false;
                }

                if (value is Expr.Variable variable)
                {
                    return names.Contains(variable.Name);
                }

                if (value is Expr.RecordConstruction { Wildcard: null } construction)
                {
                    value = RecordExpressions.Create(construction);
                }

                if (AttributeLiteral.TryNormalizeConstant(value, out _))
                {
                    limit -= CoreLiteralWeight;

                    return limit > 0;
                }

                switch (value)
                {
                    case Expr.Sequence sequence:
                        return sequence.Items.All(Charge);
                    case Expr.Match { Pattern: Pattern.Variable local } match:
                        return local.Name != VariableScopeNames.Wildcard && Charge(match.Value) && names.Add(local.Name);
                    case Expr.Call { Module: not null, DynamicRemote: false } invoke:
                        applied = true;
                        limit -= CoreApplyWeight + (long)CoreArgumentWeight * invoke.Arguments.Count;

                        return limit > 0 && invoke.Arguments.All(Charge);
                    case Expr.List { Tail: null } list:
                        limit -= (CoreConstructorWeight + 2L * CoreElementWeight) * list.Items.Count;

                        return limit > 0 && list.Items.All(Charge);
                    case Expr.Tuple tuple:
                        limit -= CoreConstructorWeight + (long)CoreElementWeight * tuple.Items.Count;

                        return limit > 0 && tuple.Items.All(Charge);
                    default:
                        return false;
                }
            }
        }

        bool IsRecordConstructorTemplate(FunctionDefinition target, Clause clause, int baseSize)
        {
            if (exports.Contains((target.Name, target.Arity)) || clause.Body is not
                (Expr.RecordConstruction or Expr.Tuple { Items: [Expr.RecordConstruction, ..] }))
            {
                return false;
            }

            long remaining = Math.Min((long)baseSize + CoreApplyWeight + target.Arity, AutomaticInlineEffort);
            var inputs = clause.Patterns.OfType<Pattern.Variable>().Select(item => item.Name)
                .Where(name => name != VariableScopeNames.Wildcard).ToHashSet(StringComparer.Ordinal);

            bool Constructor(Expr expression)
            {
                if (remaining <= 0)
                {
                    return false;
                }

                if (expression is Expr.RecordConstruction { Wildcard: null } record)
                {
                    if (record.Fields.Any(field => field.Value is not (Expr.RecordConstruction or Expr.Variable)
                        && !AttributeLiteral.TryNormalizeConstant(field.Value, out _))
                        || record.Definition.Fields.Any(field => !record.Fields.Any(value => field.Name == value.Name)
                            && !AttributeLiteral.TryNormalizeConstant(field.Value, out _)))
                    {
                        return false;
                    }

                    expression = RecordExpressions.Create(record);
                }

                if (expression is Expr.Tuple tuple)
                {
                    remaining -= CoreConstructorWeight + (long)CoreElementWeight * tuple.Items.Count;

                    return remaining > 0 && tuple.Items.All(Constructor);
                }

                // Allow a single checked offset as the last field of the outer product.
                // Preserve the operator's original line and any badarith in the inlined body.
                if (expression is Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                        Left: Expr.Variable value, Right: Expr.Literal { Value: Integer }
                    } && clause.Body is Expr.Tuple pair && ReferenceEquals(expression, pair.Items[^1])
                    && inputs.Contains(value.Name))
                {
                    remaining -= CoreApplyWeight + 2 * (CoreArgumentWeight + CoreLiteralWeight);

                    return remaining > 0;
                }

                remaining -= CoreLiteralWeight;

                return remaining > 0 && (expression is Expr.Variable variable && inputs.Contains(variable.Name)
                    || AttributeLiteral.TryNormalizeConstant(expression, out _));
            }

            return Constructor(clause.Body);
        }

        // cerl_inline charges uses of variables at zero and charges the
        // residual application against the original call and size allowance.
        // Restrict substitution here to linear arguments. A potentially
        // effectful actual must still be evaluated at the call site.
        bool IsBoundedCallTemplate(FunctionDefinition adapter, Clause clause, int budget)
        {
            if (adapter.Arity == 0 || exports.Contains((adapter.Name, adapter.Arity))
                || clause.Body is not Expr.Call { DynamicRemote: false } call)
            {
                return false;
            }

            var formals = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            if (formals.Contains(VariableScopeNames.Wildcard))
            {
                return false;
            }

            long cost = CoreApplyWeight + (long)CoreArgumentWeight * call.Arguments.Count;
            if (call.Module is null)
            {
                // Simple suffix extension follows the existing dispatch and
                // single-use policy. Here at least one argument is reordered.
                if (call.Arguments.Count <= adapter.Arity
                    || clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name)
                        .SequenceEqual(call.Arguments.Take(adapter.Arity).Select(arg => (arg as Expr.Variable)?.Name))
                    || !module.DeclaredFunctions.Any(target => target.Name == call.Function && target.Arity == call.Arguments.Count)
                    || module.DeclaredNifs?.Contains((call.Function, call.Arguments.Count)) == true)
                {
                    return false;
                }
            }
            else
            {
                // Auto-imported BIFs need their own folding and exception
                // rules even when the source spells the module explicitly.
                if (call.Module == ErlangModuleNames.Module && AutoImportSignatures.Contains(call.Function, call.Arguments.Count))
                {
                    return false;
                }
                cost += 2L * CoreLiteralWeight;
            }

            foreach (var operand in call.Arguments)
            {
                if (operand is Expr.Variable variable && formals.Remove(variable.Name))
                {
                    continue;
                }

                if (operand is Expr.FunctionReference reference && module.DeclaredFunctions.Any(target =>
                    target.Name == reference.Name && target.Arity == reference.Arity))
                {
                    cost += CoreFunctionWeight;
                }
                else if (AttributeLiteral.TryNormalizeConstant(operand, out _))
                {
                    cost += CoreLiteralWeight;
                }
                else
                {
                    return false;
                }
            }

            return formals.Count == 0 && cost < (long)budget + CoreApplyWeight + adapter.Arity && cost < AutomaticInlineEffort;
        }

        // Expand record defaults before charging their construction cost.
        // A default call is evaluated once per construction and must remain
        // at that position relative to the other fields.
        bool IsBoundedDefaultConstructor(FunctionDefinition target, Clause row, int budget)
        {
            if (row.Body is not Expr.RecordConstruction { Wildcard: null } record
                || exports.Contains((target.Name, target.Arity)))
            {
                return false;
            }

            var tuple = RecordExpressions.Create(record);
            long cost = CoreConstructorWeight + (long)CoreElementWeight * tuple.Items.Count;
            var inputs = row.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            bool hasDefaultCall = false;
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable variable && inputs.Remove(variable.Name))
                {
                    continue;
                }

                if (item is Expr.Call { Module: not null, DynamicRemote: false, Arguments: [] }
                    && !record.Fields.Any(field => ReferenceEquals(field.Value, item)))
                {
                    cost += CoreApplyWeight + 2L * CoreLiteralWeight;
                    hasDefaultCall = true;
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out _))
                {
                    cost += CoreLiteralWeight;
                }
                else
                {
                    return false;
                }
            }

            return hasDefaultCall && inputs.Count == 0 && cost < (long)budget + CoreApplyWeight + target.Arity && cost < AutomaticInlineEffort;
        }

        bool IsForwardingAdapter(FunctionDefinition adapter, Clause clause, int baseSize)
        {
            if (adapter.Arity == 0 || exports.Contains((adapter.Name, adapter.Arity))
                || clause.Body is not Expr.Call { Module: null, DynamicRemote: false } call
                || call.Arguments.Count != adapter.Arity + 1
                || !AttributeLiteral.TryNormalizeConstant(call.Arguments[^1], out _)
                || !module.DeclaredFunctions.Any(target => target.Name == call.Function && target.Arity == call.Arguments.Count))
            {
                return false;
            }

            for (int index = 0; index < adapter.Arity; index++)
            {
                if (clause.Patterns[index] is not Pattern.Variable parameter
                    || call.Arguments[index] is not Expr.Variable argument || argument.Name != parameter.Name
                    || parameter.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }
            }

            long cost = CoreApplyWeight + (long)call.Arguments.Count * (CoreArgumentWeight + CoreLiteralWeight);
            if (cost >= (long)baseSize + CoreApplyWeight + adapter.Arity || cost >= AutomaticInlineEffort)
            {
                return false;
            }

            var forwarded = module.DeclaredFunctions.First(target => target.Name == call.Function
                && target.Arity == call.Arguments.Count);
            if (forwarded.Clauses is [{ Guard: null, Body: Expr.RecordConstruction } constructor]
                && module.DeclaredNifs?.Contains((forwarded.Name, forwarded.Arity)) != true
                && BeamModuleCompiler.HasUnconditionalParameters(constructor)
                && IsRecordConstructorTemplate(forwarded, constructor, baseSize))
            {
                return true;
            }

            int sites = 0;
            foreach (var caller in module.DeclaredFunctions)
            {
                foreach (Expr node in LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk))
                {
                    if (node is Expr.FunctionReference reference && reference.Name == adapter.Name && reference.Arity == adapter.Arity)
                    {
                        return false;
                    }
                    if (node is Expr.Call { Module: null, DynamicRemote: false } use
                        && use.Function == adapter.Name && use.Arguments.Count == adapter.Arity
                        && (++sites > 1 || !use.Arguments.All(IsImmutableReleaseOperand)))
                    {
                        return false;
                    }
                }
            }

            return sites == 1;
        }

        bool IsSmallListDispatch(FunctionDefinition target, int budget)
        {
            if (target.Clauses[^1] is not
                {
                    Guard: null, Patterns: [
                Pattern.List { Items: [], Tail: null } or Pattern.Literal { Value: Nil }
            ]
                } last || !AttributeLiteral.TryNormalizeConstant(last.Body, out var empty) || empty is not Nil)
            {
                return false;
            }
            var id = (target.Name, target.Arity);
            long cost = target.Clauses.Count * CoreClauseWeight;
            foreach (var expression in LocalFunctionEntries.ClauseExpressions(target.Clauses).SelectMany(LocalFunctionEntries.Walk))
            {
                if (!IsTemplateExpression(expression))
                {
                    return false;
                }
                cost += expression is Expr.Call ? CoreApplyWeight : expression is Expr.Variable ? CoreArgumentWeight : CoreConstructorWeight;
            }
            if (cost >= budget + (long)CoreApplyWeight + target.Arity || cost >= AutomaticInlineEffort)
            {
                return false;
            }

            if (target.Clauses is [
                {
                    Guard: null, Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple
                        {
                            Items: [
                        Pattern.Literal { Value: Atom }, Pattern.Variable item
                    ]
                        }], Tail: Pattern.Variable rest
                    }],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable field, Expr.Variable remaining, Expr.Literal or Expr.List { Items: [], Tail: null }]
                    } branch
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.Variable value], Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable next]
                        } loop
                    }
                }, _
            ] && item.Name == field.Name && remaining.Name == rest.Name && value.Name == head.Name
                && next.Name == tail.Name && loop.Function == target.Name
                && module.DeclaredFunctions.Any(f => f.Name == branch.Function && f.Arity == 3))
            {
                // A recursive SCC is unrolled only from outside the cycle.
                recursiveListDispatches.Add(id, (branch.Function, 3));

                return true;
            }

            if (target.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom }, Expr.Call { Function: ListModuleNames.Reverse, DynamicRemote: false, Arguments: [Expr.Variable argument] } reverse
                    ]
                        }], Tail: null
                    }
                }, _
            ] || (alias.Left, alias.Right) is not (Pattern.List
            {
                Items: [
                    Pattern.Variable { Name: VariableScopeNames.Wildcard }
                ], Tail: Pattern.Variable { Name: VariableScopeNames.Wildcard }
            }, Pattern.Variable binding)
                || (reverse.Module ?? SourceCallResolution.ExternalModule(module, reverse.Function, 1)) != ListModuleNames.Module
                || argument.Name != binding.Name || !AllInputsClosed())
            {
                return false;
            }
            closedListDispatches.Add(id);

            return true;

            bool AllInputsClosed()
            {
                var visited = new HashSet<(string, int, int)>();
                bool seeded = false;

                return Verify(target, 0) && seeded;

                bool Verify(FunctionDefinition function, int slot)
                {
                    var key = (function.Name, function.Arity);
                    if (exports.Contains(key) || module.DeclaredNifs?.Contains(key) == true)
                    {
                        return false;
                    }
                    if (!visited.Add((key.Name, key.Arity, slot)))
                    {
                        return true;
                    }

                    foreach (var caller in module.DeclaredFunctions)
                    {
                        foreach (var row in caller.Clauses)
                        {
                            var expressions = LocalFunctionEntries.ClauseExpressions([row]).SelectMany(LocalFunctionEntries.Walk).ToArray();
                            foreach (var expression in expressions)
                            {
                                if (expression is Expr.FunctionReference f && (f.Name, f.Arity) == key)
                                {
                                    return false;
                                }
                                if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                                    || (call.Function, call.Arguments.Count) != key)
                                {
                                    continue;
                                }
                                if (expressions.Any(e => e is Expr.Fun or Expr.ListComprehension or Expr.MapComprehension
                                    or Expr.BinaryComprehension && LocalFunctionEntries.Walk(e).Any(n => ReferenceEquals(n, call))))
                                {
                                    return false;
                                }
                                Expr operand = call.Arguments[slot];
                                if (AttributeLiteral.TryNormalizeConstant(operand, out Term term) && term is Nil)
                                {
                                    seeded = true;

                                    continue;
                                }
                                if (operand is Expr.List { Tail: Expr.Variable src })
                                {
                                    operand = src;
                                }
                                if (operand is not Expr.Variable v || v.Name == VariableScopeNames.Wildcard)
                                {
                                    return false;
                                }
                                int parameter = Array.FindIndex(row.Patterns.ToArray(), p => p is Pattern.Variable x && x.Name == v.Name);
                                if (parameter < 0 || !Verify(caller, parameter))
                                {
                                    return false;
                                }
                            }
                        }
                    }

                    return true;
                }
            }
        }

        bool IsFilterAdapter(FunctionDefinition function, Clause clause, int size)
        {
            if (exports.Contains((function.Name, function.Arity)))
            {
                return false;
            }
            bool supported = clause.Body switch
            {
                Expr.ListComprehension
                {
                    Items: [Expr.Call
                    {
                        Function: AutoImportNames.MapGet, DynamicRemote: false,
                        Arguments: [Expr.Variable, Expr.Variable]
                    } read],
                    Qualifiers: [
                        ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Variable, Source: Expr.Variable },
                        ComprehensionQualifier.Filter
                    {
                        Expression: Expr.Call
                        {
                            Module: not null, DynamicRemote: false,
                            Arguments: [Expr.Variable, Expr.Variable]
                        }
                    }
                    ]
                } => read.Module == ErlangModuleNames.Module || read.Module is null
                    && SourceCallResolution.IsGuardAutoImport(module, AutoImportNames.MapGet, 2),
                Expr.Case
                {
                    Value: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Literal, Expr.Variable] },
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom }], Body: Expr.Variable },
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom }], Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.FunctionReference, Expr.Variable]
                        }
                    }
                    ]
                } => true,
                _ => false
            };
            if (!supported)
            {
                return false;
            }
            long cost = LocalFunctionEntries.Walk(clause.Body).Sum(expr => expr is Expr.Call
                ? CoreApplyWeight : expr is Expr.Variable ? CoreArgumentWeight : CoreConstructorWeight);
            cost += clause.Body is Expr.ListComprehension
                ? CoreApplyWeight + 3 * CoreClauseWeight + 2 * CoreConstructorWeight
                : 3 * CoreClauseWeight;

            return cost < size + (long)CoreApplyWeight + function.Arity && cost < AutomaticInlineEffort;
        }

        bool IsInliningRoot(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);

            return (!function.IsInlineFailure && !targets.ContainsKey(signature) && !dispatches.ContainsKey(signature))
                || releaseTargets.Contains(signature) && !substitutedReleaseTargets.Contains(signature)
                || exports.Contains(signature) || function.Arity == 0 && function.Name == module.OnLoadFunction;
        }
    }

    // cerl_inline counts retained clauses, calls, argument transfers and
    // literals. Bound substitutions as literals. The release rewriter
    // accepts only variables and immutable operands, never dropped calls.
    private static bool IsBoundedScalarAdapter(Clause clause, int baseSize)
    {
        long cost;
        if (clause.Body is Expr.Call
            {
                DynamicRemote: false, Module: ErlangModuleNames.Module,
                Function: AutoImportNames.Max or AutoImportNames.Min,
                Arguments: [Expr.Binary
                {
                    Operator: ErlangOperators.Multiply or ErlangOperators.Plus,
                    Left: Expr.Call { DynamicRemote: false, Module: null, Arguments: [Expr.Variable] },
                    Right: Expr.Literal { Value: Integer }
                }, Expr.Literal { Value: Integer }]
            })
        {
            cost = 3 * CoreApplyWeight + 5 * CoreArgumentWeight + 3 * CoreLiteralWeight;
        }
        else if (clause.Body is Expr.Sequence
        {
            Items: [
                    Expr.Case
            {
                Value: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [] },
                Clauses: [
                {
                    Guard: null, Patterns: [Pattern.Literal],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Pattern.Variable { Name: VariableScopeNames.Wildcard },
                            Value: Expr.Call { Module: not null, DynamicRemote: false } effect
                        }, Expr.Literal]
                    }
                },
                { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Literal }
                        ]
            },
                    Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable] }]
        } && effect.Arguments.All(a => AttributeLiteral.TryNormalizeConstant(a, out _)))
        {
            cost = 3 * CoreApplyWeight + (1L + effect.Arguments.Count) * CoreArgumentWeight
                + 2 * CoreClauseWeight + (4L + effect.Arguments.Count) * CoreLiteralWeight;
        }
        else
        {
            return false;
        }

        return cost < (long)baseSize + CoreApplyWeight + clause.Patterns.Count && cost < AutomaticInlineEffort;
    }

    private static bool IsBoundedReleaseDispatch(Clause clause, int baseSize)
    {
        if (clause.Body is not Expr.Case
            {
                Value: Expr.Call { DynamicRemote: false, Module: not null } selector,
                Clauses: [{ Guard: null, Patterns: [Pattern.Literal], Body: Expr.Literal },
                { Guard: null, Patterns: [Pattern.Literal], Body: Expr.Call { Module: null, DynamicRemote: false } continuation }]
            }
            || selector.Arguments.Any(a => a is not (Expr.Literal or Expr.Variable))
            || continuation.Arguments.Any(a => a is not Expr.Variable))
        {
            return false;
        }

        // cerl_inline counts argument transfers and retained clauses. Charge
        // literal substitutions conservatively, including the failed case arm.
        long arguments = selector.Arguments.Count + continuation.Arguments.Count;
        long cost = 2 * CoreApplyWeight + arguments * (CoreArgumentWeight + CoreLiteralWeight)
            + 3 * CoreClauseWeight + 3 * CoreLiteralWeight;
        long budget = (long)baseSize + CoreApplyWeight + clause.Patterns.Count;

        return cost < budget && cost < AutomaticInlineEffort;
    }

    private static bool IsBoundedReleaseLeaf(Clause clause, int baseSize)
    {
        if (clause.Body is Expr.Variable or Expr.Literal)
        {
            return true;
        }

        if (clause.Body is not Expr.Tuple tuple
            || tuple.Items.Any(item => item is not (Expr.Literal or Expr.Variable)))
        {
            return false;
        }

        if (AttributeLiteral.TryNormalizeConstant(tuple, out _))
        {
            return true;
        }

        // Charge each slot as a literal to bound all substitutions, even when
        // an apparently variable actual is constant in the caller's Core form.
        // A discarded tuple has no construction cost and stays within this bound.
        long size = CoreConstructorWeight + (CoreElementWeight + CoreLiteralWeight) * (long)tuple.Items.Count;
        long limit = (long)baseSize + CoreApplyWeight + clause.Patterns.Count;

        // The counters reject when the remaining budget reaches zero.
        return size < limit && tuple.Items.Count < AutomaticInlineEffort - 1;
    }

    private static bool IsBoundedReleaseMapCallback(Clause clause, int baseSize)
    {
        if (clause.Patterns.Count != 3 || clause.Body is not Expr.Case
            {
                Value: Expr.Variable map,
                Clauses:
                [
                {
                    Guard: null,
                    Patterns:
                        [
                            MapPattern
                        {
                            Fields: [{ Key: Expr.Variable key, Value: Pattern.Variable binding }]
                        }
                        ],
                    Body: Expr.Variable selected
                },
                {
                    Guard: null,
                    Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                    Body: Expr.Apply
                    {
                        Function: Expr.Variable callback, Arguments: [Expr.Variable fallbackKey]
                    }
                }
                ]
            }
            || binding.Name == VariableScopeNames.Wildcard || selected.Name != binding.Name || fallbackKey.Name != key.Name)
        {
            return false;
        }

        var formals = clause.Patterns.OfType<Pattern.Variable>()
            .Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);
        if (!formals.SetEquals([map.Name, key.Name, callback.Name]) || formals.Contains(binding.Name))
        {
            return false;
        }

        // Two retained clauses, one dynamic map-pattern pair and one unary
        // apply. Variable visits and the two literal guards add no size.
        const int size = 2 * CoreClauseWeight + CoreMapPatternWeight + CoreMapPairWeight
            + CoreApplyWeight + CoreArgumentWeight;
        long limit = (long)baseSize + CoreApplyWeight + clause.Patterns.Count;

        return size < limit;
    }

    // A singleton with a bound variable has no failure or side effect to reorder.
    private static bool IsInlineOperand(Expr argument, bool constructor) =>
        IsImmutableReleaseOperand(argument) || constructor && (argument is Expr.List { Items: [Expr.Variable], Tail: null }
            || argument is Expr.Tuple tuple && tuple.Items.All(IsImmutableReleaseOperand));

    private static bool IsImmutableReleaseOperand(Expr operand) =>
        operand is Expr.Variable || AttributeLiteral.TryNormalizeConstant(operand, out _);

    private static bool IsTemplateExpression(Expr expression) =>
        expression is Expr.Literal or Expr.Variable or Expr.Tuple or Expr.List or Expr.Map or Expr.Bits
            or Expr.Call or Expr.Apply or Expr.Unary or Expr.Binary or Expr.Block or Expr.Sequence
            or Expr.RecordConstruction or Expr.RecordUpdate or Expr.RecordAccess or Expr.RecordTest or Expr.FunctionReference
        || expression is Expr.Match match && IsTemplatePattern(match.Pattern)
        || expression is Expr.Case decision && decision.Clauses.All(clause => clause.Patterns.All(IsTemplatePattern))
        || expression is Expr.Receive receive && HasTemplatePatterns(receive.Clauses)
        || expression is Expr.Try attempt && HasTemplatePatterns(attempt.Clauses) && HasTemplatePatterns(attempt.Catches)
        || expression is Expr.Fun fun && fun.Clauses.All(clause => clause.Patterns.All(IsScopedTemplatePattern))
        || expression is Expr.ListComprehension comprehension
            && comprehension.Qualifiers.All(qualifier => qualifier is ComprehensionQualifier.Filter
                || qualifier is ComprehensionQualifier.Generator generator && IsScopedTemplatePattern(generator.Pattern))
        || expression is Expr.Catch or Expr.If or Expr.GuardAlternatives;

    private static bool IsScopedTemplatePattern(Pattern pattern) => pattern switch
    {
        Pattern.Variable or Pattern.Literal => true,
        AliasPattern alias => IsScopedTemplatePattern(alias.Left) && IsScopedTemplatePattern(alias.Right),
        Pattern.Tuple tuple => tuple.Items.All(IsScopedTemplatePattern),
        Pattern.List list => list.Items.All(IsScopedTemplatePattern)
            && (list.Tail is null || IsScopedTemplatePattern(list.Tail)),
        _ => false
    };

    private static bool HasTemplatePatterns(IEnumerable<Clause> clauses) =>
        clauses.All(clause => clause.Patterns.All(IsTemplatePattern));

    private static bool IsTemplatePattern(Pattern pattern) => pattern switch
    {
        Pattern.Variable or Pattern.Literal => true,
        AliasPattern alias => IsTemplatePattern(alias.Left) && IsTemplatePattern(alias.Right),
        MapPattern map => map.Fields.All(field => IsTemplatePattern(field.Value)
            && LocalFunctionEntries.Walk(field.Key).All(IsTemplateExpression)),
        BitPattern bits => bits.Segments.All(segment => IsTemplatePattern(segment.Value)
            && (segment.Specification.Size is null || LocalFunctionEntries.Walk(segment.Specification.Size).All(IsTemplateExpression))),
        Pattern.Tuple tuple => tuple.Items.All(IsTemplatePattern),
        Pattern.List list => list.Items.All(IsTemplatePattern)
            && (list.Tail is null || IsTemplatePattern(list.Tail)),
        _ => false
    };

    internal static Expr Rewrite(
        Expr expression,
        Func<Expr, Expr> transform,
        Func<Pattern, Pattern>? patternTransform = null,
        bool rewriteComprehensions = false,
        Func<Expr, Expr?>? rewriteScope = null
    )
    {
        if (rewriteScope?.Invoke(expression) is { } scoped)
        {
            return scoped;
        }

        Expr Visit(Expr child) => Rewrite(
            child,
            transform,
            patternTransform,
            rewriteComprehensions,
            rewriteScope
        );

        Expr? Optional(Expr? child) => child is null ? null : Visit(child);

        Expr[] Items(IEnumerable<Expr> children) => children.Select(Visit).ToArray();

        ComprehensionQualifier Qualifier(ComprehensionQualifier qualifier) => qualifier switch
        {
            ComprehensionQualifier.Generator item => item with { Source = Visit(item.Source) },
            ComprehensionQualifier.MapGenerator item => item with { Source = Visit(item.Source) },
            ComprehensionQualifier.BinaryGenerator item => item with { Source = Visit(item.Source) },
            ComprehensionQualifier.Filter item => item with { Expression = Visit(item.Expression) },
            ComprehensionQualifier.Zip item => item with { Generators = item.Generators.Select(Qualifier).ToArray() },
            _ => qualifier
        };

        Clause[] Clauses(IEnumerable<Clause> clauses) => clauses.Select(clause =>
            clause with
            {
                Patterns = patternTransform is null ? clause.Patterns : clause.Patterns.Select(patternTransform).ToArray(),
                Guard = Optional(clause.Guard),
                Body = Visit(clause.Body)
            }).ToArray();

        return transform(expression switch
        {
            Expr.Tuple tuple => tuple with { Items = Items(tuple.Items) },
            Expr.List list => list with { Items = Items(list.Items), Tail = Optional(list.Tail) },
            Expr.ListComprehension list when rewriteComprehensions => list with
            {
                Items = Items(list.Items),
                Qualifiers = list.Qualifiers.Select(Qualifier).ToArray()
            },
            Expr.BinaryComprehension bits when rewriteComprehensions => bits with
            {
                Body = Visit(bits.Body),
                Qualifiers = bits.Qualifiers.Select(Qualifier).ToArray()
            },
            Expr.MapComprehension map when rewriteComprehensions => map with
            {
                Fields = map.Fields.Select(field => field with { Key = Visit(field.Key), Value = Visit(field.Value) }).ToArray(),
                Qualifiers = map.Qualifiers.Select(Qualifier).ToArray()
            },
            Expr.Map map => map with
            {
                Base = Optional(map.Base),
                Fields = map.Fields.Select(field => field with { Key = Visit(field.Key), Value = Visit(field.Value) }).ToArray()
            },
            Expr.Bits bits => bits with
            {
                Segments = bits.Segments.Select(segment =>
                    segment with { Value = Visit(segment.Value), Size = Optional(segment.Size) }).ToArray()
            },
            Expr.Call call => call with { Arguments = Items(call.Arguments) },
            Expr.Apply apply => apply with { Function = Visit(apply.Function), Arguments = Items(apply.Arguments) },
            Expr.Unary unary => unary with { Operand = Visit(unary.Operand) },
            Expr.Binary binary => binary with { Left = Visit(binary.Left), Right = Visit(binary.Right) },
            Expr.RecordConstruction record => record with
            {
                Fields = record.Fields.Select(field => field with { Value = Visit(field.Value) }).ToArray(),
                Wildcard = Optional(record.Wildcard)
            },
            Expr.RecordUpdate record => record with
            {
                Value = Visit(record.Value),
                Fields = record.Fields.Select(field => field with { Value = Visit(field.Value) }).ToArray()
            },
            Expr.RecordAccess record => record with { Value = Visit(record.Value) },
            Expr.RecordTest record => record with { Value = Visit(record.Value) },
            Expr.Block block => block with { Body = Visit(block.Body) },
            Expr.Sequence sequence => sequence with { Items = Items(sequence.Items) },
            Expr.Match match => match with { Value = Visit(match.Value) },
            Expr.MaybeMatch match => match with { Value = Visit(match.Value) },
            Expr.Maybe maybe => maybe with { Items = Items(maybe.Items), Clauses = Clauses(maybe.Clauses) },
            Expr.Case decision => decision with { Value = Visit(decision.Value), Clauses = Clauses(decision.Clauses) },
            Expr.If decision => decision with { Clauses = Clauses(decision.Clauses) },
            Expr.Receive receive => receive with
            {
                Clauses = Clauses(receive.Clauses),
                Timeout = Optional(receive.Timeout),
                After = Optional(receive.After)
            },
            Expr.Try attempt => attempt with
            {
                Body = Visit(attempt.Body),
                Clauses = Clauses(attempt.Clauses),
                Catches = Clauses(attempt.Catches),
                After = Optional(attempt.After)
            },
            Expr.Catch attempt => attempt with { Operand = Visit(attempt.Operand) },
            Expr.Fun fun => fun with { Clauses = Clauses(fun.Clauses) },
            Expr.GuardAlternatives alternatives => alternatives with { Items = Items(alternatives.Items) },
            _ => expression
        });
    }

    private static Expr.Match? ReadListReduction(Clause clause)
    {
        if (clause is not
            {
                Patterns: [Pattern.Variable parameter],
                Body: Expr.Sequence sequence
            }
            || sequence.Items is not [
                    Expr.Match
            {
                Pattern: Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail },
                Value: Expr.Variable input
            } match,
                    Expr.List { Items: [var returnedHead], Tail: Expr.Variable returnedTail }
                ]
            || input.Name != parameter.Name || returnedTail.Name != tail.Name
            || head.Name == tail.Name || head.Name == input.Name || tail.Name == input.Name
            || (returnedHead is Expr.Block block ? block.Body : returnedHead) is not Expr.Variable item
            || item.Name != head.Name)
        {
            return null;
        }

        return match;
    }

    private static Expr.Sequence CheckList(Expr.Match match, Expr input)
    {
        var discard = new Pattern.Variable(VariableScopeNames.Wildcard);
        var check = match with { Pattern = new Pattern.List([discard], discard), Value = input };

        return new([check, input]);
    }

    private static NotSupportedException Unsupported((string Name, int Arity) target) =>
        new(BeamEmissionFormat.UnsupportedInlineTarget(target.Name, target.Arity));
}
