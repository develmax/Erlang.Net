using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractLookupProjection(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || OnLoadFunction is not null
            || function.Clauses is not [
            {
                Guard: null, Body: Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Tuple tuple, Value: Expr.Call { Module: null, DynamicRemote: false } },
                .., Expr.Case decision]
                }
            } clause]
            || !HasUnconditionalParameters(clause) || tuple.Items.Any(p => p is not Pattern.Variable))
        {
            return null;
        }

        var scope = clause.Patterns.Concat(tuple.Items.Reverse()).Cast<Pattern.Variable>().ToArray();
        var definitions = LocalFunctionEntries.Walk(clause.Body)
            .Where(e => e is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension).ToArray();
        if (!DistinctBindings(scope) || definitions is not [.., Expr.ListComprehension
            {
                Items: [Expr.Variable output], Qualifiers: [ComprehensionQualifier.Generator
                { Pattern: Pattern.Tuple row, Strict: false, Source: Expr.Variable source, GeneratorLine: > 0 } generator,
                    ComprehensionQualifier.Filter, ..]
            } query]
            || !decision.Clauses.Any(arm => ReferenceEquals(arm.Body, query) || LocalFunctionEntries.Walk(arm.Body).Any(x => ReferenceEquals(x, query)))
            || !TryReadRecursiveListFilter(query.Qualifiers, out var filter) || filter is null || !IsRecursiveListPattern(row)
            || definitions.Length > 2 || definitions.Length == 2 && (definitions[0] is not Expr.Fun { SelfName: null } fun
                || !fun.Clauses.Any(c => c.Guard is null && HasUnconditionalParameters(c))
                || decision.Value is not Expr.Call invocation || !invocation.Arguments.Any(arg => ReferenceEquals(arg, fun))))
        {
            return null;
        }

        var local = Semantics.Variables(row).ToHashSet(StringComparer.Ordinal);
        var free = new HashSet<string>(StringComparer.Ordinal);
        if (!local.Contains(output.Name) || scope.Any(v => local.Contains(v.Name)))
        {
            return null;
        }

        foreach (var qualifier in query.Qualifiers.Skip(1))
        {
            if (qualifier is not ComprehensionQualifier.Filter
                {
                    Expression: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual, Left: Expr.Variable left,
                        Right: Expr.Variable right
                    }
                } || !local.Contains(left.Name))
            {
                return null;
            }

            if (left.Name != right.Name)
            {
                free.Add(right.Name);
            }
        }

        var captures = scope.Where(v => free.Contains(v.Name)).ToArray();
        if (captures.Length == 0 || captures.Length != free.Count || captures.Length + 5 >= FirstReservedXRegister)
        {
            return null;
        }

        int ordinal = definitions.Length - 1;
        string name = MappingName(
            function.Name,
            function.Arity,
            ordinal,
            0
        );
        int arity = captures.Length + 1;
        if (declared.Contains((name, arity)))
        {
            return null;
        }

        var at = new BeamSourceLocation(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
        bool proper = HasProperListBinding(clause, query, source.Name);
        var helper = BuildRecursiveMapping(
            name,
            row,
            output,
            captures,
            properInput: proper,
            filter: (filter, true)
        ) with
        {
            IsRecursiveListMapper = true,
            HasProperListResult = !proper,
            RecursiveGenerator = query
        };
        Expr.Call call = new(null, name, [source, .. captures.Select(v => new Expr.Variable(v.Name))])
        {
            SourceLine = at.Line,
            PreprocessorFile = at.File
        };
        declared.Add((name, arity));
        recursiveDefinitionOrder.Add((function.Name, function.Arity), ordinal == 0
            ? [(name, arity)] : [(AnonymousClosureName(function, 0), null), (name, arity)]);
        hasMixedRecursiveDefinitions |= ordinal != 0;
        var parent = function with
        {
            Clauses = [clause with { Body = BeamTargetedInlining.Rewrite(
                clause.Body,
                expr => expr,
                rewriteScope: expr => ReferenceEquals(expr, query) ? call
                    : ordinal != 0 && ReferenceEquals(expr, definitions[0]) ? ((Expr.Fun)expr) with { CoreOrdinal = 0 } : null
            ) }]
        };

        return (parent, [(helper, at)]);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitLookupProjection(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper || function.Arity + 4 >= FirstReservedXRegister
                || function.RecursiveGenerator is not
                {
                    Items: [Expr.Variable output],
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Tuple row },
                        ComprehensionQualifier.Filter, ..] qualifiers
                }
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || function.Clauses[0] is not
                {
                    Patterns: [_, ..] parameters, Guard: not null,
                    Body: Expr.List { Items: [Expr.Variable retained], Tail: Expr.Call }
                }
                || output.Name != retained.Name || function.Clauses.Count is not (3 or 4)
                || function.Clauses[^1].Body is not (Expr.Call or Expr.Variable) || function.Clauses[1].Body is not Expr.Call)
            {
                return false;
            }

            var captured = parameters.Skip(1).OfType<Pattern.Variable>().ToArray();
            if (captured.Length + 1 != function.Arity || !DistinctBindings(captured))
            {
                return false;
            }

            Atom? tag = null;
            Pattern.Tuple key = row;
            Pattern.Variable? payload = null;
            if (row.Items is [Pattern.Literal { Value: Atom record }, Pattern.Tuple nested, Pattern.Variable data])
            {
                key = nested;
                tag = record;
                payload = data;
            }
            else if (row.Items is [Pattern.Tuple tuple, ..] && IndependentVariables(row.Items.Skip(1)))
            {
                key = tuple;
            }
            if (key.Items.Count < 2 || !IndependentVariables(key.Items)
                || !IndependentVariables(row.Items.Where(p => p is Pattern.Variable && !ReferenceEquals(key, row))
                    .Concat(key.Items), captured))
            {
                return false;
            }

            bool projectKey = key.Items[0] is Pattern.Variable first && first.Name == output.Name;
            if (output.Name == VariableScopeNames.Wildcard || !projectKey && output.Name != payload?.Name || qualifiers.Count != key.Items.Count + (projectKey ? 0 : 1))
            {
                return false;
            }

            var comparisons = new List<(byte Opcode, int Argument)>();
            int start = projectKey ? 1 : 0;
            for (int i = start; i < key.Items.Count; i++)
            {
                if (qualifiers[i - start + 1] is not ComprehensionQualifier.Filter
                    {
                        Expression: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual, Left: Expr.Variable left,
                            Right: Expr.Variable right
                        } test
                    }
                    || key.Items[i] is not Pattern.Variable field || IsWildcard(field) || field.Name != left.Name)
                {
                    return false;
                }

                int argument = Array.FindIndex(captured, p => p.Name == right.Name) + 1;
                if (argument == 0 && right.Name != left.Name)
                {
                    return false;
                }

                comparisons.Add((test.Operator == ErlangOperators.NumericEqual ? NumericEqualTest : ExactEqualTest, argument));
            }

            int skip = Label();
            int empty = Label();
            int arity = function.Arity;
            int keyReg = projectKey ? arity : arity + 1;
            int value = projectKey ? arity + 1 : arity;
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                arity,
                XRegisterTag,
                0
            );
            if (!ReferenceEquals(row, key))
            {
                if (tag is not null)
                {
                    owner.EmitRecordTest(
                        skip,
                        XRegisterTag,
                        arity,
                        tag,
                        row.Items.Count
                    );
                    owner.EmitTuplePart(arity, 1, keyReg);
                    if (!projectKey)
                    {
                        owner.frameEntryTupleReads.Add((entry, arity, 2, value));
                        owner.EmitTuplePart(arity, 2, value);
                    }
                }
                else
                {
                    EmitTupleArityGuard(arity, row.Items.Count, skip);
                    owner.EmitTuplePart(arity, 0, keyReg);
                }
            }
            EmitTupleArityGuard(keyReg, key.Items.Count, skip);
            if (projectKey)
            {
                owner.EmitTuplePart(keyReg, 0, value);
            }
            for (int i = 0; i < comparisons.Count; i++)
            {
                var test = comparisons[i];
                int current = i == comparisons.Count - 1 ? keyReg : arity + 2;
                owner.EmitTuplePart(keyReg, i + start, current);
                owner.Op(test.Opcode, LabelTag, skip);
                owner.Operand(XRegisterTag, current);
                owner.Operand(XRegisterTag, test.Argument == 0 ? current : test.Argument);
            }

            EmitFrameAllocation(value + 1, 1);
            SaveOutgoingX(value, 0);
            owner.EmitFieldCall(arity, entry);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(skip);
            EmitTailLocal(entry, arity, null);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }
    }
}
