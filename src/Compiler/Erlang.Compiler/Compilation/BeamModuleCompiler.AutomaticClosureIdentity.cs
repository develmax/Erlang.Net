namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // compile.erl can run cerl_inline after sys_core_inline. An explicit
    // inline target list alone does not erase identity annotations.
    internal bool ErasesCoreClosureIds
    {
        get; init;
    }

    private Dictionary<(string Name, int Arity), FunctionDefinition>? automaticClosureSourceFunctions;
    private readonly Dictionary<(string Name, int Arity), bool> automaticClosureIdentities = [];

    private readonly Dictionary<FunctionDefinition, IReadOnlyList<Expr.Fun>> predicateClosureOrder =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<string, int> coreDefinitionOrdinals = new(StringComparer.Ordinal);

    private string? ReadSsaClosureName(FunctionDefinition lexicalOwner, Expr.Fun closure, int coreOrdinal)
    {
        if ((automaticCoreInlining || ErasesCoreClosureIds) && closure.SelfName is null
            && ResidualClosureOrdinals(lexicalOwner) is { } ordinals && (uint)coreOrdinal < (uint)ordinals.Length)
        {
            return LinearClosureName(lexicalOwner, ordinals[coreOrdinal]);
        }

        if (!automaticCoreInlining || sourceModule is null)
        {
            return ErasesCoreClosureIds && IsExhaustiveAnonymousClosure(closure) && HasOnlyAnonymousDefinitions(lexicalOwner)
                ? LinearClosureName(lexicalOwner, coreOrdinal)
                : null;
        }

        if (ReadLinearClosureIdentity(lexicalOwner, closure, coreOrdinal) is { } linear)
        {
            return linear;
        }

        if (ReadListPredicateOrdinal(lexicalOwner, closure) is int predicate)
        {
            string name = FormattableString.Invariant($"-{lexicalOwner.Name}/{lexicalOwner.Arity}-anonymous-{predicate}-");
            coreDefinitionOrdinals[name] = predicate;

            return name;
        }

        int? ordinal = ReadPredicateValueClosureOrdinal(lexicalOwner, closure);
        if (ordinal is null && UsesIndependentSsaClosureIdentity(lexicalOwner, closure, coreOrdinal))
        {
            ordinal = 0;
        }

        // cerl_inline:kill_id_anns discards the source identity on a
        // residual fun. beam_core_to_ssa:uexpr visits the body before
        // assigning the anonymous name. Use the postorder numbering of
        // surviving definitions if no other construct reserves a name.
        if (ordinal is null && IsExhaustiveAnonymousClosure(closure)
            && HasOnlyAnonymousDefinitions(lexicalOwner))
        {
            ordinal = coreOrdinal;
        }

        return ordinal is { } value
            ? FormattableString.Invariant($"-{lexicalOwner.Name}/{lexicalOwner.Arity}-anonymous-{value}-")
            : null;
    }

    private readonly Dictionary<FunctionDefinition, int[]?> residualClosureOrdinals =
        new(ReferenceEqualityComparer.Instance);

    // cerl_inline removes the id annotation on residual functions. In
    // beam_core_to_ssa, translate_fc_args reserves names on the first
    // traversal, before uexpr lifts any anonymous definitions. A partial
    // lambda consumes a number even when the error needs no separate stub.
    private int[]? ResidualClosureOrdinals(FunctionDefinition function)
    {
        if (residualClosureOrdinals.TryGetValue(function, out int[]? cached))
        {
            return cached;
        }

        int failures = 0;
        int definitions = 0;
        foreach (Expr node in LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk))
        {
            if (node is Expr.Fun { SelfName: null } lambda)
            {
                definitions++;
                if (!HasUnconditionalExit(lambda))
                {
                    failures++;
                }
            }
            else if (node is Expr.Fun or Expr.ListComprehension or Expr.MapComprehension
                or Expr.BinaryComprehension or Expr.Receive or Expr.FunctionReference)
            {
                return residualClosureOrdinals[function] = null;
            }
        }

        // Multiple clauses can reorder definitions during match compilation.
        // Preserve the existing planner when the Core order is ambiguous.
        if (failures == 0 || definitions > 1 && function.Clauses.Count != 1)
        {
            return residualClosureOrdinals[function] = null;
        }

        if (definitions == 1)
        {
            return residualClosureOrdinals[function] = [failures];
        }

        // v3_core:safe_list numbers sibling operands right to left. The
        // SSA traversal follows evaluation order. Require a bijection so
        // nested lambdas and eliminated definitions cannot alias a sibling.
        var core = OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Core).ToArray();
        var ssa = OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Ssa).ToArray();
        if (core.Length != definitions || ssa.Length != definitions)
        {
            return residualClosureOrdinals[function] = null;
        }

        var positions = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < definitions; i++)
        {
            if (ssa[i] is not Expr.Fun || !positions.TryAdd(ssa[i], failures + i))
            {
                return residualClosureOrdinals[function] = null;
            }
        }

        var ordinals = new int[definitions];
        for (int i = 0; i < definitions; i++)
        {
            if (!positions.Remove(core[i], out ordinals[i]))
            {
                return residualClosureOrdinals[function] = null;
            }
        }

        return residualClosureOrdinals[function] = ordinals;
    }

    private readonly Dictionary<FunctionDefinition, bool> onlyAnonymousDefinitions =
        new(ReferenceEqualityComparer.Instance);

    private bool HasOnlyAnonymousDefinitions(FunctionDefinition function)
    {
        if (onlyAnonymousDefinitions.TryGetValue(function, out bool known))
        {
            return known;
        }

        bool found = false;
        foreach (var node in LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk))
        {
            if (node is Expr.Fun callback && IsExhaustiveAnonymousClosure(callback))
            {
                found = true;
            }
            else if (node is Expr.Fun or Expr.ListComprehension or Expr.MapComprehension
                or Expr.BinaryComprehension or Expr.Receive or Expr.FunctionReference)
            {
                found = false;
                break;
            }
        }

        onlyAnonymousDefinitions[function] = found;

        return found;
    }

    private int? ReadPredicateValueClosureOrdinal(FunctionDefinition owner, Expr.Fun closure)
    {
        if (!predicateClosureOrder.TryGetValue(owner, out var order))
        {
            if (owner.Clauses is not [{ Guard: null, Body: Expr.Call or Expr.Case } entry]
                || entry.Patterns.SelectMany(LocalFunctionEntries.PatternExpressions).Any())
            {
                return null;
            }

            var predicates = new List<Expr.Fun>();
            order = ReadPredicateValueOrder(entry.Body, predicates) ? predicates : [];
            predicateClosureOrder.Add(owner, order);
        }

        for (int index = 0; index < order.Count; index++)
        {
            if (ReferenceEquals(order[index], closure))
            {
                return index;
            }
        }

        return null;
    }

    private bool ReadPredicateValueOrder(Expr expression, List<Expr.Fun> order)
    {
        if (expression is Expr.Case
            {
                Value: Expr.Call selector,
                Clauses: [var first, var second]
            }
            && first is { Guard: null, Patterns: [Pattern.Literal { Value: Atom firstKey }] }
            && second is { Guard: null, Patterns: [Pattern.Literal { Value: Atom secondKey }] }
            && firstKey.Name is ErlangBooleanAtoms.True or ErlangBooleanAtoms.False
            && secondKey.Name is ErlangBooleanAtoms.True or ErlangBooleanAtoms.False
            && !firstKey.Equals(secondKey)
            && ReadPredicateValueOrder(selector, order))
        {
            // Core and SSA process the selector first. Only one body can
            // introduce functions, so constructor grouping cannot reorder them.
            return first.Body is Expr.Literal ? ReadPredicateValueOrder(second.Body, order)
                : second.Body is Expr.Literal && ReadPredicateValueOrder(first.Body, order);
        }

        if (expression is Expr.Literal)
        {
            return true;
        }

        if (expression is not Expr.Call
            {
                DynamicRemote: false,
                Function: "any" or "all",
                Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable]
            } call
            || (call.Module ?? sourceModule?.CallBindings.ImportedModule(call.Function, call.Arguments.Count)) != "lists"
            || !IsClosedListPredicate(callback))
        {
            return false;
        }

        // An opaque predicate call visits the closure argument for value.
        // The closure body has no other identity or synthetic failure to reserve.
        order.Add(callback);

        return true;
    }

    private static bool IsClosedListPredicate(Expr.Fun callback) =>
        callback.Clauses is [{ Guard: null, Patterns: [Pattern.Variable], Body: var body }]
            && (IsBooleanPredicateLiteral(body)
                || body is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual,
                    Left: Expr.Variable or Expr.Literal,
                    Right: Expr.Variable or Expr.Literal
                })
        || callback.Clauses is
        [
        {
            Guard: null,
            Patterns:
                [
                    Pattern.Literal { Value: Atom }
                    or Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable] }
                ],
            Body: var matched
        },
        { Guard: null, Patterns: [Pattern.Variable], Body: var fallback }
        ] && IsBooleanPredicateLiteral(matched) && IsBooleanPredicateLiteral(fallback);

    private static bool IsBooleanPredicateLiteral(Expr expression) =>
        expression is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } };

    private bool UsesIndependentSsaClosureIdentity(FunctionDefinition lexicalOwner, Expr.Fun closure, int coreOrdinal)
    {
        if (!automaticCoreInlining || coreOrdinal != 0 || sourceModule is null || !IsExhaustiveAnonymousClosure(closure))
        {
            return false;
        }

        var signature = (lexicalOwner.Name, lexicalOwner.Arity);
        if (!automaticClosureIdentities.TryGetValue(signature, out bool result))
        {
            automaticClosureSourceFunctions ??= sourceModule.DeclaredFunctions
                .ToDictionary(function => (function.Name, function.Arity));
            result = CanAssignFirstSsaAnonymousName(signature, automaticClosureSourceFunctions, sourceModule)
                || !inlineListFunctions && CanAssignSoleOpaqueSsaClosureName(
                    signature,
                    automaticClosureSourceFunctions,
                    sourceModule
                );
            automaticClosureIdentities.Add(signature, result);
        }

        return result;
    }

    private static bool CanAssignSoleOpaqueSsaClosureName(
        (string Name, int Arity) signature,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> functions,
        ModuleDefinition module
    )
    {
        if (!functions.TryGetValue(signature, out var source))
        {
            return false;
        }

        var sourceExpressions = LocalFunctionEntries.ClauseExpressions(source.Clauses)
            .SelectMany(LocalFunctionEntries.Walk).ToArray();
        if (sourceExpressions.OfType<Expr.Fun>().ToArray() is not [var callback]
            || !IsExhaustiveAnonymousClosure(callback))
        {
            return false;
        }

        Expr.Try? protection = ReadProtectedOpaqueCallback(
            source,
            callback,
            sourceExpressions,
            module
        );
        if (protection is null && !sourceExpressions.OfType<Expr.Call>().Any(call =>
            IsOpaqueCallbackConsumer(call, module)
            && call.Arguments.Any(argument => ReferenceEquals(argument, callback))))
        {
            return false;
        }

        // cerl_inline removes the Core id of a fun kept as a value. This
        // traversal proves that there is no earlier definition to allocate
        // an SSA ordinal, including definitions reachable through local calls.
        var pending = new Queue<FunctionDefinition>();
        var seen = new HashSet<(string Name, int Arity)> { signature };
        pending.Enqueue(source);
        while (pending.TryDequeue(out var function))
        {
            var formalApplications = function.Clauses.SelectMany(ReadFormalCallbackApplications)
                .ToHashSet<Expr.Apply>(ReferenceEqualityComparer.Instance);
            foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(function.Clauses)
                .SelectMany(LocalFunctionEntries.Walk))
            {
                if (expression is Expr.Fun retained && !ReferenceEquals(retained, callback)
                    || expression is Expr.Apply application && !formalApplications.Contains(application)
                    || expression is Expr.Try attempt && !ReferenceEquals(attempt, protection)
                    || expression is Expr.FunctionReference or Expr.Catch or Expr.Receive or Expr.Maybe
                    or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension
                    or Expr.Call { DynamicRemote: true })
                {
                    return false;
                }

                if (expression is not Expr.Call call
                    || call.Module is { } explicitModule && explicitModule != module.Name)
                {
                    continue;
                }

                var target = (call.Function, call.Arguments.Count);
                if (!functions.TryGetValue(target, out var callee) || !seen.Add(target))
                {
                    continue;
                }

                if (callee.Clauses.LastOrDefault() is not { Guard: null } exhaustive
                    || !HasUnconditionalParameters(exhaustive))
                {
                    return false;
                }

                pending.Enqueue(callee);
            }
        }

        return true;
    }

    private static Expr.Try? ReadProtectedOpaqueCallback(
        FunctionDefinition source,
        Expr.Fun callback,
        IReadOnlyList<Expr> sourceExpressions,
        ModuleDefinition module
    )
    {
        foreach (Clause clause in source.Clauses)
        {
            Expr first = clause.Body is Expr.Sequence { Items.Count: > 0 } sequence
                ? sequence.Items[0]
                : clause.Body;
            if (first is Expr.Match { Pattern: Pattern.Variable, Value: Expr.Try boundProtection })
            {
                first = boundProtection;
            }

            if (clause.Guard is not null || first is not Expr.Try
                {
                    Clauses.Count: 0, Catches.Count: > 0, After: null,
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match { Pattern: Pattern.Variable alias, Value: Expr.Fun value },
                            Expr.Call consumer
                        ]
                    }
                } protection
                || !ReferenceEquals(value, callback)
                || alias.Name == VariableScopeNames.Wildcard
                || clause.Patterns.SelectMany(Semantics.Variables).Contains(alias.Name)
                || !IsOpaqueCallbackConsumer(consumer, module)
                || !consumer.Arguments.OfType<Expr.Variable>().Any(argument => argument.Name == alias.Name)
                || sourceExpressions.OfType<Expr.Variable>().Count(variable => variable.Name == alias.Name) != 1)
            {
                continue;
            }

            // A try without an after body owns one evaluation of the callback.
            // Its fresh alias is used only as a value by the opaque call.
            return protection;
        }

        return null;
    }

    private static bool IsOpaqueCallbackConsumer(Expr.Call call, ModuleDefinition module) =>
        !call.DynamicRemote
        && (call.Module ?? module.CallBindings.ImportedModule(call.Function, call.Arguments.Count)) is { } target
        && target != module.Name && target != ErlangModuleNames.Module;

    private static bool IsExhaustiveAnonymousClosure(Expr.Fun closure) => closure.SelfName is null
        && closure.Clauses.LastOrDefault() is { Guard: null } clause && HasUnconditionalParameters(clause);

    private static bool CanAssignFirstSsaAnonymousName(
        (string Name, int Arity) signature,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> functions,
        ModuleDefinition module
    )
    {
        if (!functions.TryGetValue(signature, out var source)
            || source.Clauses.Count != 1 && !HasAtomEntryBeforeCatchAll(source.Clauses))
        {
            return false;
        }

        if (RetainsNamedCallbackListFold(source, functions, module))
        {
            return true;
        }

        // The automatic inliner drops the Core name. An inlined local callee must
        // not introduce another closure, synthetic loop or helper before this one.
        bool retainsFoldCallback = RetainsOpaqueFoldCallback(source, module);
        bool found = false;
        HashSet<Expr.Apply>? formalApplications = null;
        var seen = new HashSet<(string Name, int Arity)> { signature };
        var pending = new Queue<FunctionDefinition>();
        pending.Enqueue(source);
        while (pending.TryDequeue(out var function))
        {
            HashSet<Expr.Apply>? calleeFormalApplications = null;
            foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk))
            {
                if (expression is Expr.Fun candidate)
                {
                    if (!ReferenceEquals(function, source) || found || !IsTotalAnonymousClosure(candidate))
                    {
                        return false;
                    }

                    found = true;
                    formalApplications = ReadFormalCallbackApplications(candidate.Clauses[0]);
                }
                else if (expression is Expr.Apply application)
                {
                    if (ReferenceEquals(function, source))
                    {
                        if (formalApplications?.Contains(application) != true)
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (!retainsFoldCallback)
                        {
                            return false;
                        }

                        // The only source lambda goes to an external fold and
                        // cannot enter the local callees as a known fun value.
                        calleeFormalApplications ??= function.Clauses.SelectMany(ReadFormalCallbackApplications)
                            .ToHashSet<Expr.Apply>(ReferenceEqualityComparer.Instance);
                        if (!calleeFormalApplications.Contains(application))
                        {
                            return false;
                        }
                    }
                }
                else if (expression is Expr.FunctionReference or Expr.Try or Expr.Catch or Expr.Receive
                    or Expr.Maybe or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension
                    || expression is Expr.Call { DynamicRemote: true })
                {
                    return false;
                }
                else if (expression is Expr.Call { Module: null } call)
                {
                    var target = (call.Function, call.Arguments.Count);
                    if (target == signature)
                    {
                        return false;
                    }

                    if (functions.TryGetValue(target, out var callee) && seen.Add(target))
                    {
                        pending.Enqueue(callee);
                    }
                }
            }
        }

        return found;
    }

    private static bool RetainsNamedCallbackListFold(
        FunctionDefinition function,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> functions,
        ModuleDefinition module
    )
    {
        if (function.Clauses is not [
            {
                Guard: null,
                Body: Expr.Sequence
                {
                    Items: [
                            Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } callbacks,
                        Value: Expr.List { Items.Count: > 0, Tail: null } references
                    },
                            Expr.Call
                    {
                        DynamicRemote: false,
                        Function: "foldl",
                        Arguments: [
                                    Expr.Fun
                        {
                            SelfName: null,
                            Clauses: [
                                {
                                    Guard: null,
                                    Patterns: [
                                                    Pattern.Variable { Name: not VariableScopeNames.Wildcard } handler,
                                                    Pattern.Variable { Name: not VariableScopeNames.Wildcard } accumulator
                                                ],
                                    Body: Expr.Apply
                                    {
                                        Function: Expr.Variable applied,
                                        Arguments: [Expr.Variable argument]
                                    }
                                }
                                        ]
                        },
                                    Expr.Variable seed,
                                    Expr.Variable input
                                ]
                    } fold
                        ]
                }
            } clause
            ] || !HasUnconditionalParameters(clause) || handler.Name == accumulator.Name
            || applied.Name != handler.Name || argument.Name != accumulator.Name
            || input.Name != callbacks.Name || callbacks.Name == seed.Name
            || clause.Patterns.Cast<Pattern.Variable>().Any(formal => formal.Name == callbacks.Name)
            || !clause.Patterns.Cast<Pattern.Variable>().Any(formal => formal.Name == seed.Name)
            || !references.Items.All(reference => reference is Expr.FunctionReference { Arity: 1 } local
                && functions.ContainsKey((local.Name, local.Arity))))
        {
            return false;
        }

        // The proper list holds existing local names. The opaque fold visits
        // its only lambda for value, and the lambda applies an unknown formal.
        return (fold.Module ?? module.CallBindings.ImportedModule(fold.Function, fold.Arguments.Count)) == "lists";
    }

    private static bool RetainsOpaqueFoldCallback(FunctionDefinition function, ModuleDefinition module)
    {
        if (function.Clauses is not
        [
        {
            Body: Expr.Call { DynamicRemote: false, Arguments: [Expr.Fun callback, _, _] } call
        }
        ]
        || !IsTotalAnonymousClosure(callback))
        {
            return false;
        }

        string? target = call.Module ?? module.CallBindings.ImportedModule(call.Function, call.Arguments.Count);
        int arity = callback.Clauses[0].Patterns.Count;

        return (target, call.Function, arity) is
            ("lists", "foldl" or "foldr" or "mapfoldl" or "mapfoldr", 2)
            or ("maps", "fold", 3);
    }

    private static HashSet<Expr.Apply> ReadFormalCallbackApplications(Clause clause)
    {
        var formals = clause.Patterns.OfType<Pattern.Variable>()
            .Where(pattern => pattern.Name != VariableScopeNames.Wildcard)
            .Select(pattern => pattern.Name).ToHashSet(StringComparer.Ordinal);

        // A callback parameter has no Core value to substitute or inline.
        return LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Apply>()
            .Where(application => application.Function is Expr.Variable target && formals.Contains(target.Name))
            .ToHashSet<Expr.Apply>(ReferenceEqualityComparer.Instance);
    }

    private static bool HasAtomEntryBeforeCatchAll(IReadOnlyList<Clause> clauses)
    {
        if (clauses is not [{ Guard: null } first, { Guard: null } last] || !HasUnconditionalParameters(last))
        {
            return false;
        }

        Pattern[] head = first.Patterns.ToArray();
        int selector = Array.FindIndex(head, pattern => pattern is Pattern.Literal { Value: Atom });
        if (selector < 0)
        {
            return false;
        }

        // Exhaustive source function heads retain the original MFA and do not
        // reserve a synthetic name for the caller's function-clause failure.
        head[selector] = new Pattern.Variable(VariableScopeNames.Wildcard);

        return HasUnconditionalParameters(first with
        {
            Patterns = head
        });
    }

    private static bool IsTotalAnonymousClosure(Expr.Fun closure) => closure.SelfName is null
        && closure.Clauses is [{ Guard: null } clause] && HasUnconditionalParameters(clause);

    private int? ReadListPredicateOrdinal(FunctionDefinition lexicalOwner, Expr.Fun closure)
    {
        if (inlineListFunctions || lexicalOwner.Arity != 2)
        {
            return null;
        }

        var sites = new List<(int Width, int Clause, Expr.Fun Predicate, bool CanFail)>();
        for (int index = 0; index < lexicalOwner.Clauses.Count; index++)
        {
            var clause = lexicalOwner.Clauses[index];
            if (clause.Guard is not null || clause.Patterns is not [Pattern.Variable, var argument]
                || argument is not (Pattern.Tuple or Pattern.Variable))
            {
                return null;
            }

            var expressions = LocalFunctionEntries.Walk(clause.Body).ToArray();
            var functions = expressions.OfType<Expr.Fun>().ToArray();
            if (functions.Length == 0)
            {
                continue;
            }
            if (functions is not [Expr.Fun
                {
                    SelfName: null, Clauses: [{ Guard: null, Patterns: [Pattern.Variable or Pattern.Tuple] } row]
                } fun]
                || !expressions.OfType<Expr.Call>().Any(call => call is
                {
                    DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Any or ListModuleNames.All,
                    Arguments: [Expr.Fun predicate, _]
                } && ReferenceEquals(predicate, fun))
                || expressions.Any(value => value is Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension))
            {
                return null;
            }

            int width = argument is Pattern.Tuple record ? record.Items.Count : 0;
            sites.Add((width, index, fun, row.Patterns[0] is Pattern.Tuple));
        }

        // The failure function reserves its name before the anonymized lifted
        // functions. Restrict to the case where there is no tie between failures.
        int ordinal = sites.Count(site => site.CanFail);
        if (ordinal > 1 || sites.Count > 1 && sites.Any(site => site.Width == 0))
        {
            return null;
        }

        foreach (var site in sites.OrderByDescending(site => site.Width).ThenByDescending(site => site.Clause))
        {
            if (ReferenceEquals(site.Predicate, closure))
            {
                return ordinal;
            }

            ordinal++;
        }

        return null;
    }
}
