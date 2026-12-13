using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private readonly HashSet<(string Name, int Arity)> callbackPairSources = [];

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractCallbackGenerators(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || OnLoadFunction is not null || function.IsInlineFailure
            || IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
            {
                Guard: null,
                Body: Expr.Sequence body
            } clause] || !HasUnconditionalParameters(clause))
        {
            return null;
        }

        var definitions = LocalFunctionEntries.Walk(body).Where(node =>
            node is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension).ToArray();
        if (definitions is [Expr.Fun { SelfName: null } callback,
                Expr.ListComprehension
            {
                Items: [Expr.Call
                {
                    DynamicRemote: false, Arguments: [Expr.Tuple
                    {
                        Items: [
                    Expr.Literal, Expr.Variable item]
                    }]
                } effect],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Tuple
                    {
                        Items: [
                        Pattern.Variable field, Pattern.Variable unused]
                    } pair, Source: Expr.Variable input, GeneratorLine: > 0
                } generator]
            } discarded]
            && body.Items is [Expr.Match { Value: Expr.Fun mapped }, Expr.Case dispatch, ..]
            && ReferenceEquals(callback, mapped) && HasUnconditionalExit(callback)
            && dispatch.Clauses.Any(row => row.Body is Expr.Sequence
            {
                Items: [Expr.Match
                {
                    Pattern: Pattern.Variable
                    {
                        Name: VariableScopeNames.Wildcard
                    }, Value: var value
                }, _, ..]
            } && ReferenceEquals(discarded, value))
            && field.Name != VariableScopeNames.Wildcard && field.Name != unused.Name && field.Name == item.Name)
        {
            string id = MappingName(
                function.Name,
                function.Arity,
                1,
                0
            );
            if (!declared.Add((id, 1)))
            {
                return null;
            }

            var at = Source(generator);
            var helper = BuildRecursiveMapping(
                id,
                pair,
                effect,
                [],
                discardResult: true,
                invalidSourceLocation: at
            )
                with
            { IsRecursiveListMapper = true };
            var use = new Expr.Call(null, id, [input]) { SourceLine = at.Line, PreprocessorFile = at.File };
            var owner = Replace(body, node => ReferenceEquals(node, discarded) ? use
                : ReferenceEquals(node, callback) ? callback with { CoreOrdinal = 0 } : null);
            recursiveDefinitionOrder.Add((function.Name, function.Arity), [(AnonymousClosureName(function, 0), null), (id, 1)]);
            hasMixedRecursiveDefinitions = true;

            return (function with { Clauses = [clause with { Body = owner }] }, [(helper, at)]);
        }

        if (definitions is not [Expr.Fun
            {
                SelfName: null, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple],
                        Body: Expr.Sequence lambda
                    }]
            } map,
                Expr.ListComprehension
            {
                Items: [Expr.Tuple { Items: [Expr.Variable kept, Expr.Call] } entry],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Variable element,
                    Source: Expr.Variable source, GeneratorLine: > 0
                } outer]
            } primary,
                Expr.ListComprehension
            {
                Items: [Expr.Call project], Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Pattern.Tuple { Items: [Pattern.Variable k, Pattern.Variable v] } fields,
                    Source: Expr.Variable selected, GeneratorLine: > 0
                } inner]
            } secondary, Expr.Fun { SelfName: null } update]
            || !DistinctBindings(k, v) || !DistinctBindings(element) || kept.Name != element.Name
            || !HasUnconditionalExit(update) || lambda.Items is not [_, Expr.Case decision]
            || body.Items is not [_, Expr.Match { Value: Expr.Call { Arguments: [Expr.Fun first, _] } }, _,
                Expr.Match { Value: Expr.Fun second }, ..] || !ReferenceEquals(first, map) || !ReferenceEquals(second, update)
            || LocalFunctionEntries.Walk(entry).Concat(LocalFunctionEntries.Walk(project)).Any(node =>
                node is not (Expr.Literal or Expr.Variable or Expr.Call or Expr.List or Expr.Tuple or Expr.Binary))
            || LocalFunctionEntries.Walk(project).OfType<Expr.Variable>().Any(x => x.Name != k.Name && x.Name != v.Name))
        {
            return null;
        }

        var operations = decision.Clauses.Select(row => row.Body).OfType<Expr.Sequence>().FirstOrDefault(sequence =>
            sequence.Items.Any(item => item is Expr.Match { Value: Expr.Binary { Left: var left } } && ReferenceEquals(left, primary)));
        if (operations is null)
        {
            return null;
        }
        int firstIndex = Array.FindIndex(operations.Items.ToArray(), item =>
            item is Expr.Match { Value: Expr.Binary { Left: var left } } && ReferenceEquals(left, primary));
        if (firstIndex < 1 || firstIndex + 1 >= operations.Items.Count || operations.Items[firstIndex] is not Expr.Match
            {
                Pattern: Pattern.Variable result, Value: Expr.Binary
                {
                    Operator: ErlangOperators.Append,
                    Right: Expr.List { Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal, Expr.Variable extra] }] } suffix
                } append
            }
            || result.Name != selected.Name || result.Name == VariableScopeNames.Wildcard || extra.Name == element.Name
            || operations.Items[firstIndex + 1] is not Expr.Match { Value: var following }
            || LocalFunctionEntries.Walk(following).OfType<Expr.Binary>().FirstOrDefault(binary => ReferenceEquals(binary.Left, secondary))
                is not { Operator: ErlangOperators.Append, Right: Expr.Literal ending } final)
        {
            return null;
        }

        // The second scan consumes only the first result, whose elements and suffix are all pairs.
        // The right append operand of the first scan is evaluated in the outer scope.
        var captures = LocalFunctionEntries.Walk(entry).OfType<Expr.Variable>().Select(variable => variable.Name)
            .Where(name => name != element.Name).Append(extra.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(name => new Pattern.Variable(name)).ToArray();
        if (captures.Length == 0 || captures.Length + 1 > BeamWire.MaximumArity || !DistinctBindings(captures)
            || captures.Any(capture => capture.Name == result.Name)
            || operations.Items.Take(firstIndex).OfType<Expr.Match>().Any(match => Semantics.Variables(match.Pattern).Contains(result.Name))
            || clause.Patterns.Concat(map.Clauses[0].Patterns).SelectMany(Semantics.Variables).Contains(result.Name)
            || decision.Clauses.SelectMany(row => row.Patterns).SelectMany(Semantics.Variables).Contains(result.Name))
        {
            return null;
        }

        string leftName = MappingName(
            function.Name,
            function.Arity,
            0,
            1
        );
        string rightName = MappingName(
            function.Name,
            function.Arity,
            1,
            2
        );
        if (declared.Contains((leftName, captures.Length + 1)) || declared.Contains((rightName, 1)))
        {
            return null;
        }
        var leftLocation = Source(outer);
        var rightLocation = Source(inner);
        var leftHelper = BuildRecursiveMapping(
            leftName,
            element,
            entry,
            captures,
            appendTail: suffix
        );
        var rows = leftHelper.Clauses.ToArray();
        rows[^2] = rows[^2] with { Patterns = [rows[^2].Patterns[0], .. captures] };
        leftHelper = leftHelper with { Clauses = rows, IsRecursiveListMapper = true };
        var rightHelper = BuildRecursiveMapping(
            rightName,
            fields,
            project,
            [],
            properInput: true,
            appendTail: ending
        )
            with
        { IsRecursiveListMapper = true };
        var leftCall = new Expr.Call(null, leftName, [source, .. captures.Select(p => new Expr.Variable(p.Name))])
        { SourceLine = leftLocation.Line, PreprocessorFile = leftLocation.File };
        var rightCall = new Expr.Call(null, rightName, [selected])
        { SourceLine = rightLocation.Line, PreprocessorFile = rightLocation.File };
        var rewritten = Replace(lambda, node => ReferenceEquals(node, append) ? leftCall : ReferenceEquals(node, final) ? rightCall : null);
        var mapper = map with { CoreOrdinal = 2, Clauses = [map.Clauses[0] with { Body = rewritten }] };
        var parentBody = Replace(body, node => ReferenceEquals(node, map) ? mapper
            : ReferenceEquals(node, update) ? update with { CoreOrdinal = 3 } : null);
        declared.Add((leftName, leftHelper.Arity));
        declared.Add((rightName, rightHelper.Arity));
        callbackPairSources.Add((rightName, 1));
        recursiveClosureFailureOrdinals.Add((function.Name, function.Arity, 2), 0);
        recursiveDefinitionOrder.Add(
            (function.Name, function.Arity),
            [(leftName, leftHelper.Arity), (rightName, rightHelper.Arity),
                (AnonymousClosureName(function, 2), null), (AnonymousClosureName(function, 3), null)]
        );
        hasMixedRecursiveDefinitions = true;

        return (function with { Clauses = [clause with { Body = parentBody }] },
            [(leftHelper, leftLocation), (rightHelper, rightLocation)]);

        BeamSourceLocation Source(ComprehensionQualifier.Generator site) =>
            new(site.GeneratorFile ?? location.File, site.GeneratorLine);

        static Expr Replace(Expr expression, Func<Expr, Expr?> swap) =>
            BeamTargetedInlining.Rewrite(expression, node => node, rewriteScope: node => swap(node));
    }
}
