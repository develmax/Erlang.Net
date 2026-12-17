using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // Eager application erases the closure in Core, but its ordinal was
    // allocated after its body. The surviving letrecs use fresh SSA ordinals.
    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractImmediateCatchMappings(
            FunctionDefinition function,
            BeamSourceLocation location,
            HashSet<(string Name, int Arity)> declared
        )
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || OnLoadFunction is not null
            || function.IsInlineFailure || IsDeclaredNative((function.Name, function.Arity))
            || function.Clauses is not [{ Guard: null } row] || !HasUnconditionalParameters(row))
            return null;

        var all = LocalFunctionEntries.Walk(row.Body).ToArray();
        var groups = all.OfType<Expr.Catch>().Select(caught => caught.Operand)
            .OfType<Expr.Apply>().Where(apply => apply.Function is Expr.Fun { SelfName: null }).ToArray();
        if (groups.Length == 0 || all.OfType<Expr.Fun>().Count() != groups.Length
            || all.Any(node => node is Expr.MapComprehension or Expr.BinaryComprehension or Expr.Receive))
            return null;

        var helpers = new List<(FunctionDefinition Function, BeamSourceLocation Location)>();
        var replacements = new Dictionary<Expr, Expr>(ReferenceEqualityComparer.Instance);
        int ordinal = 0;
        foreach (var apply in groups)
        {
            var closure = (Expr.Fun)apply.Function;
            if (apply.Arguments.Any(value => value is not (Expr.Variable or Expr.Literal))
                || closure.Clauses.Any(arm => arm.Patterns.Count != apply.Arguments.Count)
                || !closure.Clauses.Any(arm => arm.Guard is null && HasUnconditionalParameters(arm)))
                return null;

            var mappings = LocalFunctionEntries.Walk(closure).OfType<Expr.Catch>()
                .Select(caught => caught.Operand).OfType<Expr.ListComprehension>().ToArray();
            if (mappings.Length == 0)
                return null;

            foreach (var query in mappings)
            {
                if (query is not
                    {
                        Items: [Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable value] } map],
                        Qualifiers: [ComprehensionQualifier.Generator
                        {
                            GeneratorLine: > 0, Strict: false, Pattern: Pattern.Variable item, Source: Expr.Variable input
                        } generator]
                    } || item.Name == VariableScopeNames.Wildcard || value.Name != item.Name)
                    return null;

                string name = MappingName(
                    function.Name,
                    function.Arity,
                    ordinal++,
                    helpers.Count
                );
                if (declared.Contains((name, 1)))
                    return null;

                var at = new BeamSourceLocation(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
                var helper = BuildRecursiveMapping(
                    name,
                    item,
                    map,
                    [],
                    properInput: false
                ) with
                {
                    IsRecursiveListMapper = true,
                    HasProperListResult = true,
                    RecursiveGenerator = query
                };
                if (!replacements.TryAdd(query, new Expr.Call(null, name, [input])
                {
                    SourceLine = at.Line,
                    PreprocessorFile = at.File
                }))
                    return null;

                helpers.Add((helper, at));
            }

            ordinal++;
        }

        if (all.OfType<Expr.ListComprehension>().Count() != helpers.Count)
            return null;

        var body = BeamTargetedInlining.Rewrite(row.Body, e => e, rewriteScope: e => replacements.GetValueOrDefault(e));
        foreach (var (helper, _) in helpers)
            declared.Add((helper.Name, helper.Arity));

        recursiveDefinitionOrder.Add((function.Name, function.Arity),
            helpers.Select(pair => (pair.Function.Name, (int?)pair.Function.Arity)).ToArray());

        return (function with { Clauses = [row with { Body = body }] }, helpers);
    }
}
