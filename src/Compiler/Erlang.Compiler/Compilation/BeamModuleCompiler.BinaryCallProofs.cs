namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasBinaryLocalArgument(
            FunctionDefinition function,
            Expr.Call? binaryRecursion,
            bool trackBinaryPairResults = false,
            (int Arity, int Element)? projectedBinaryTuple = null,
            bool materializedBitstringOnly = false,
            bool trackGuardedBinaryInputs = false,
            bool trackBinaryConstructors = false,
            int inputIndex = 0,
            bool trackTaggedResults = false,
            bool trackRemainders = false
        )
        {
            if (owner.ModuleOptimizationDisabled)
            {
                return false;
            }

            return Prove(function, inputIndex, []);

            bool Prove(FunctionDefinition target, int argument, HashSet<(string Name, int Arity, int Argument)> active)
            {
                var signature = (target.Name, target.Arity);
                var key = (target.Name, target.Arity, argument);
                if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature) || !active.Add(key))
                {
                    return false;
                }

                int calls = 0;
                bool proved = localFunctions.Values.All(caller => caller.Clauses.All(clause =>
                {
                    var binaries = new HashSet<string>(StringComparer.Ordinal);
                    if (materializedBitstringOnly)
                    {
                        foreach (Pattern pattern in clause.Patterns)
                        {
                            AddMaterializedCaptures(pattern, binaries);
                        }
                    }
                    else
                    {
                        foreach (BitPattern pattern in clause.Patterns.OfType<BitPattern>())
                        {
                            AddCaptures(pattern, binaries);
                        }
                    }

                    return VisitClause(
                        clause,
                        [],
                        binaries,
                        caller,
                        clause
                    );
                }));

                active.Remove(key);

                return proved && calls != 0;

                bool VisitClause(
                    Clause clause,
                    HashSet<string> beforeMatch,
                    HashSet<string> afterMatch,
                    FunctionDefinition caller,
                    Clause? entry
                )
                {
                    int patternExpressions = clause.Guard is null ? 1 : 2;

                    var bodyFacts = afterMatch;
                    if ((materializedBitstringOnly || trackGuardedBinaryInputs) && clause.Guard is { } guarded)
                    {
                        bodyFacts = new HashSet<string>(afterMatch, StringComparer.Ordinal);
                        foreach (Expr.Call proof in PredicateConjuncts(guarded).OfType<Expr.Call>())
                        {
                            if (proof is
                                {
                                    DynamicRemote: false,
                                    Function: AutoImportNames.IsBinary or AutoImportNames.IsBitstring,
                                    Arguments: [Expr.Variable variable]
                                } && (proof.Function == AutoImportNames.IsBinary || materializedBitstringOnly)
                                    && owner.ResolvesErlangBif(proof))
                            {
                                bodyFacts.Add(variable.Name);
                            }
                        }
                    }

                    return LocalFunctionEntries.ClauseExpressions([clause]).SkipLast(patternExpressions)
                        .All(expression => Visit(
                            expression,
                            beforeMatch,
                            caller,
                            entry
                        ))
                        && (clause.Guard is null || Visit(
                            clause.Guard,
                            afterMatch,
                            caller,
                            entry
                        ))
                        && Visit(
                            clause.Body,
                            bodyFacts,
                            caller,
                            entry
                        );
                }

                bool Visit(
                    Expr expression,
                    HashSet<string> binaries,
                    FunctionDefinition caller,
                    Clause? entry
                )
                {
                    if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                    {
                        return false;
                    }

                    if (expression is Expr.Call { Module: null, DynamicRemote: false } call
                        && (call.Function, call.Arguments.Count) == signature
                        && !ReferenceEquals(call, binaryRecursion))
                    {
                        calls++;
                        Expr value = call.Arguments[argument];
                        if (!IsBinaryValue(value, binaries)
                            && (materializedBitstringOnly || value is not Expr.Variable variable
                                || entry is null
                                || Array.FindIndex(entry.Patterns.ToArray(), pattern => pattern is Pattern.Variable binding
                                    && binding.Name == variable.Name) is not (>= 0 and var parameter)
                                || !Prove(caller, parameter, active)))
                        {
                            return false;
                        }
                    }

                    switch (expression)
                    {
                        case Expr.Sequence sequence:
                            var scope = new HashSet<string>(binaries, StringComparer.Ordinal);
                            foreach (Expr item in sequence.Items)
                            {
                                if (!Visit(
                                    item,
                                    scope,
                                    caller,
                                    entry
                                ))
                                {
                                    return false;
                                }

                                if (materializedBitstringOnly && item is Expr.Match materialized)
                                {
                                    AddMaterializedCaptures(materialized.Pattern, scope);
                                    if (materialized.Pattern is Pattern.Variable binding
                                        && IsMaterializedResult(materialized.Value, scope))
                                    {
                                        scope.Add(binding.Name);
                                    }
                                }
                                else if (item is Expr.Match { Pattern: BitPattern pattern })
                                {
                                    AddCaptures(pattern, scope);
                                }
                                else if (trackBinaryPairResults && item is Expr.Match
                                {
                                    Pattern: Pattern.Tuple
                                    {
                                        Items: [_, Pattern.Variable { Name: not VariableScopeNames.Wildcard } tail]
                                    },
                                    Value: Expr.Call { Module: null, DynamicRemote: false } pair
                                }
                                    && ReturnsBinaryPair(pair, []))
                                {
                                    scope.Add(tail.Name);
                                }
                                else if (projectedBinaryTuple is { } projection && item is Expr.Match match
                                    && ReadBinaryTupleProjection(match.Value, match.Pattern, projection) is { } projected)
                                {
                                    scope.Add(projected);
                                }
                            }

                            return true;
                        case Expr.Case decision:
                            return Visit(
                                decision.Value,
                                binaries,
                                caller,
                                entry
                            )
                                && decision.Clauses.All(branch =>
                                {
                                    var branchScope = new HashSet<string>(binaries, StringComparer.Ordinal);
                                    if (materializedBitstringOnly)
                                    {
                                        foreach (Pattern pattern in branch.Patterns)
                                        {
                                            AddMaterializedCaptures(pattern, branchScope);
                                        }
                                    }
                                    else if (branch.Patterns is [BitPattern pattern])
                                    {
                                        AddCaptures(pattern, branchScope);
                                    }
                                    else if (projectedBinaryTuple is { } projection && branch.Patterns is [var tuple]
                                        && ReadBinaryTupleProjection(decision.Value, tuple, projection) is { } projected)
                                    {
                                        branchScope.Add(projected);
                                    }

                                    if (trackRemainders && branch.Patterns is [Pattern.Variable candidate]
                                        && !IsWildcard(candidate) && HasBinaryRemainder(decision, branch, entry))
                                    {
                                        branchScope.Add(candidate.Name);
                                    }

                                    if (trackTaggedResults && branch.Patterns is [var expected])
                                    {
                                        AddBinaryResultFields(decision.Value, expected, branchScope);
                                    }

                                    return VisitClause(
                                        branch,
                                        binaries,
                                        branchScope,
                                        caller,
                                        entry
                                    );
                                });
                        case Expr.ListComprehension list when list.Qualifiers.FirstOrDefault() is ComprehensionQualifier.Generator generator:
                            return Visit(
                                generator.Source,
                                binaries,
                                caller,
                                entry
                            )
                                && LocalFunctionEntries.QualifierExpressions([generator with { Source = new Expr.Literal(Nil.Value) }])
                                    .Concat(LocalFunctionEntries.QualifierExpressions(list.Qualifiers.Skip(1)))
                                    .Concat(list.Items).All(item => Visit(
                                        item,
                                        [],
                                        caller,
                                        null
                                    ));
                        case Expr.Try attempted when trackGuardedBinaryInputs:
                            // The try body starts in the caller's scope. Bindings in
                            // of/catch/after do not participate in the entry proof.
                            return Visit(
                                attempted.Body,
                                binaries,
                                caller,
                                entry
                            )
                                && LocalFunctionEntries.Children(attempted).Where(item => !ReferenceEquals(item, attempted.Body))
                                    .All(item => Visit(
                                        item,
                                        [],
                                        caller,
                                        null
                                    ));
                        case Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension
                            or Expr.Try or Expr.Receive or Expr.Maybe:
                            return LocalFunctionEntries.Children(expression).All(item => Visit(
                                item,
                                [],
                                caller,
                                null
                            ));
                        default:
                            return LocalFunctionEntries.Children(expression).All(item => Visit(
                                item,
                                binaries,
                                caller,
                                entry
                            ));
                    }
                }
            }

            bool IsBinaryValue(Expr value, HashSet<string> binaries) =>
                materializedBitstringOnly ? IsMaterializedResult(value, binaries)
                    : value is Expr.Variable variable && binaries.Contains(variable.Name)
                    || value is Expr.Literal { Value: BitString { IsBinary: true } }
                    || trackBinaryConstructors && value is Expr.Call { Module: null, DynamicRemote: false } producer
                        && HasOrdinaryClosedTryTarget(producer)
                        && localFunctions[(producer.Function, producer.Arguments.Count)].Clauses.All(row =>
                            row.Body is (Expr.Bits or Expr.Literal) && IsBinaryValue(row.Body, []))
                    || value is Expr.Bits bits && bits.Segments.All(segment => segment.Unit % BitSyntaxDefaults.BinaryUnit == 0
                        || FixedSize(segment) is int size && size * segment.Unit % BitSyntaxDefaults.BinaryUnit == 0);

            bool IsMaterializedResult(Expr value, HashSet<string> raw)
            {
                if (value is Expr.Bits or Expr.Literal { Value: BitString }
                    || value is Expr.Variable variable && raw.Contains(variable.Name))
                {
                    return true;
                }

                if (value is not Expr.Case decision)
                {
                    return false;
                }

                bool hasResult = false;
                foreach (Clause branch in decision.Clauses)
                {
                    if (branch.Body is Expr.Call
                        {
                            Function: AutoImportNames.Throw, Arguments.Count: 1, DynamicRemote: false
                        } terminal && owner.ResolvesErlangBif(terminal))
                    {
                        continue;
                    }

                    var captures = new HashSet<string>(raw, StringComparer.Ordinal);
                    foreach (Pattern pattern in branch.Patterns)
                    {
                        AddMaterializedCaptures(pattern, captures);
                    }

                    if (!IsMaterializedResult(branch.Body, captures))
                    {
                        return false;
                    }

                    hasResult = true;
                }

                return hasResult;
            }

            static void AddMaterializedCaptures(Pattern pattern, HashSet<string> raw)
            {
                switch (pattern)
                {
                    case AliasPattern alias:
                        AddMaterializedCaptures(alias.Left, raw);
                        AddMaterializedCaptures(alias.Right, raw);
                        break;
                    case Pattern.Tuple tuple:
                        foreach (Pattern member in tuple.Items)
                        {
                            AddMaterializedCaptures(member, raw);
                        }

                        break;
                    case BitPattern bits:
                        foreach (BitPatternSegment segment in bits.Segments)
                        {
                            // An open suffix can be carried as a match context.
                            // A finite field is an extracted, materialized value.
                            if (segment is
                                {
                                    Value: Pattern.Variable { Name: not VariableScopeNames.Wildcard } capture,
                                    Specification: { Type: BitSegmentTypes.Binary, Size: not null } field
                                } && FixedSize(field) is not null)
                            {
                                raw.Add(capture.Name);
                            }
                        }

                        break;
                }
            }

            bool ReturnsBinaryPair(Expr.Call call, HashSet<(string Name, int Arity)> active)
            {
                var signature = (call.Function, call.Arguments.Count);
                if (owner.IsDeclaredNative(signature) || !localFunctions.TryGetValue(signature, out var target))
                {
                    return false;
                }

                // Recursive calls only count when they are the final expression of a checked clause.
                if (!active.Add(signature))
                {
                    return true;
                }

                bool known = target.Clauses.All(clause =>
                {
                    var captures = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var pattern in clause.Patterns.OfType<BitPattern>())
                    {
                        AddCaptures(pattern, captures);
                    }

                    Expr result = clause.Body;
                    if (result is Expr.Sequence { Items: [.., var last] })
                    {
                        result = last;
                    }

                    return result switch
                    {
                        Expr.Tuple { Items: [_, var side] } => IsBinaryValue(side, captures),
                        Expr.Call { Module: null, DynamicRemote: false } forwarded => ReturnsBinaryPair(forwarded, active),
                        _ => false
                    };
                });
                active.Remove(signature);

                return known;
            }
        }

        private static void AddCaptures(BitPattern pattern, HashSet<string> binaries)
        {
            foreach (BitPatternSegment segment in pattern.Segments)
            {
                if (segment.Specification is { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit }
                    && segment.Value is Pattern.Variable { Name: not VariableScopeNames.Wildcard } capture)
                {
                    binaries.Add(capture.Name);
                }
            }
        }

        // Once an unguarded tag test has consumed all non-binary
        // alternatives of a producer, later arms inherit the binary fact.
        // Catch results participate in the same join as normal returns.
        private bool HasBinaryRemainder(Expr.Case decision, Clause branch, Clause? entry)
        {
            if (entry is null || decision.Value is not Expr.Call call || !HasOrdinaryClosedTryTarget(call)
                || call.Arguments.Any(arg => arg is not (Expr.Variable or Expr.Literal)))
            {
                return false;
            }

            var excluded = new HashSet<(string Tag, int Arity)>();
            foreach (Clause previous in decision.Clauses.TakeWhile(row => !ReferenceEquals(row, branch)))
            {
                if (previous.Guard is not null || previous.Patterns is not [var pattern])
                {
                    continue;
                }

                if (pattern is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var name, out var shape)
                        || !FreshAlias(name.Name))
                    {
                        continue;
                    }

                    pattern = shape;
                }

                if (pattern is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple
                    && tuple.Items.Skip(1).All(IsWildcard))
                {
                    excluded.Add((tag.Name, tuple.Items.Count));
                }
            }

            return excluded.Count != 0 && localFunctions[(call.Function, call.Arguments.Count)].Clauses.All(CheckBranch);

            bool FreshAlias(string name)
            {
                if (entry.Patterns.Any(pattern => Semantics.Variables(pattern).Contains(name)))
                {
                    return false;
                }

                if (ReferenceEquals(entry.Body, decision))
                {
                    return true;
                }

                return entry.Body is Expr.Sequence { Items: [.., var final] } sequence
                    && ReferenceEquals(final, decision)
                    && sequence.Items.SkipLast(1).All(item => item is Expr.Match { Pattern: Pattern.Variable variable } binding
                        && variable.Name != name && !LocalFunctionEntries.Walk(binding.Value).OfType<Expr.Match>()
                            .Any(nested => Semantics.Variables(nested.Pattern).Contains(name)));
            }

            bool CheckBranch(Clause row)
            {
                if (row.Guard is not null && row.Body is Expr.Variable returned
                    && PredicateConjuncts(row.Guard).OfType<Expr.Call>()
                        .Any(test => IsDirectStateBif(test, AutoImportNames.IsBinary, returned.Name)))
                {
                    return true;
                }

                return CheckResult(row.Body);
            }

            bool CheckResult(Expr result)
            {
                switch (result)
                {
                    case Expr.Sequence { Items: [.., var last] }:
                        return CheckResult(last);
                    case Expr.Try attempt:
                        return (attempt.Clauses.Count == 0 ? CheckResult(attempt.Body) : attempt.Clauses.All(CheckBranch))
                            && attempt.Catches.All(CheckBranch);
                    case Expr.Case selection:
                        return selection.Clauses.All(CheckBranch);
                    case Expr.RecordConstruction record:
                        return CheckResult(RecordExpressions.Create(record));
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple:
                        return excluded.Contains((tag.Name, tuple.Items.Count));
                    case Expr.Literal { Value: TupleTerm { Items: [Atom name, ..] } literal }:
                        return excluded.Contains((name.Name, literal.Items.Count));
                    case Expr.Literal { Value: BitString { IsBinary: true } }:
                        return true;
                    default:
                        return false;
                }
            }
        }

        // Follow a tagged result only through branches that can actually
        // match it. A recursive tail edge contributes no new result shape.
        private void AddBinaryResultFields(Expr value, Pattern tuplePattern, HashSet<string> facts)
        {
            if (value is Expr.Match { Pattern: Erlang.Pattern.Variable } alias)
            {
                value = alias.Value;
            }

            if (value is not Expr.Call producer || !HasOrdinaryClosedTryTarget(producer)
                || tuplePattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple)
            {
                return;
            }

            var provider = localFunctions[(producer.Function, producer.Arguments.Count)];
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is not Pattern.Variable binding || IsWildcard(binding))
                {
                    continue;
                }

                bool found = false;
                if (provider.Clauses.All(row => ReturnsField(row, [])) && found)
                {
                    facts.Add(binding.Name);
                }

                bool ReturnsField(Clause clause, HashSet<string> inherited)
                {
                    var captures = new HashSet<string>(inherited, StringComparer.Ordinal);
                    foreach (var bits in clause.Patterns.OfType<BitPattern>())
                    {
                        AddCaptures(bits, captures);
                    }

                    Expr result = clause.Body;
                    while (result is Expr.Sequence { Items: [.., var last] })
                    {
                        result = last;
                    }

                    if (result is Expr.Case decision)
                    {
                        return decision.Clauses.All(arm => ReturnsField(arm, captures));
                    }

                    if (result is Expr.Call { Module: null, DynamicRemote: false } tail)
                    {
                        return tail.Function == provider.Name && tail.Arguments.Count == provider.Arity;
                    }

                    if (result is Expr.RecordConstruction record)
                    {
                        result = RecordExpressions.Create(record);
                    }

                    if (result is not Expr.Tuple fields)
                    {
                        return false;
                    }

                    if (fields.Items.Count != tuple.Items.Count
                        || fields.Items[0] is Expr.Literal discriminator && !tag.Equals(discriminator.Value))
                    {
                        return true;
                    }

                    found = true;

                    return fields.Items[index] is Expr.Variable field && captures.Contains(field.Name)
                        || fields.Items[index] is Expr.Literal { Value: BitString { IsBinary: true } };
                }
            }
        }
    }
}
