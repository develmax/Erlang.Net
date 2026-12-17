using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool IsFloatPairLiteral(Term item) => item is TupleTerm { Items: [FloatTerm, FloatTerm] };

        private Term? ReadIncomingFloatSeed(FunctionDefinition function)
        {
            Term? value = null;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
            {
                var input = site.Arguments[^1];
                if (input is Expr.Variable variable)
                {
                    var sequence = LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk)
                        .OfType<Expr.Sequence>().FirstOrDefault(items => items.Items.Any(step =>
                            step is Expr.Match match && ReferenceEquals(match.Value, site)));
                    if (sequence is null)
                        return false;

                    int position = Enumerable.Range(0, sequence.Items.Count).First(i =>
                        sequence.Items[i] is Expr.Match m && ReferenceEquals(m.Value, site));
                    if (position < 1 || sequence.Items[position - 1] is not Expr.Match
                        { Pattern: Erlang.Pattern.Variable bound, Value: var seed } || bound.Name != variable.Name || IsWildcard(bound))
                        return false;

                    input = seed;
                }

                if (!TryFoldSourceConstant(input, out var constant) || !IsFloatPairLiteral(constant)
                    || value is not null && !value.Equals(constant))
                    return false;

                value = constant;

                return true;
            }
            ))
                return null;

            return value;
        }

        private bool TryEmitProjectedFloatFold(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || !(owner.layoutProbeSource ?? owner).UsesAutomaticCoreInlining || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity < 4 || function.Arity + 1 >= FirstReservedXRegister || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable id, var record, .., Erlang.Pattern.Variable collection,
                        AliasPattern pair],
                    Guard: { } guard, Body: Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null } callback,
                        Expr.Variable seed, Expr.Variable input]
                    } fold
                } clause]
                || ReadEventRecord(record) is not { Alias: null } row || row.Fields.Count == 0
                || !HasProvenRecordInput(
                    function,
                    1,
                    row.Tag.Name,
                    row.Count
                ) && !HasCallbackRecordInput(function, 1, row)
                || !TryReadPatternAlias(pair, out var carrier, out var shape) || carrier.Name != seed.Name || IsWildcard(carrier)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] } || collection.Name != input.Name
                || FoldConjuncts(guard).ToArray() is not [var testX, var testY]
                || !IsUnaryEntryTest(testX, AutoImportNames.IsFloat, x) || !IsUnaryEntryTest(testY, AutoImportNames.IsFloat, y)
                || !TryResolveOrdinaryCallTarget(fold, out _) || !IndependentVariables(clause.Patterns.Skip(2).SkipLast(2)))
                return false;

            var parameters = clause.Patterns.Skip(2).SkipLast(2).Cast<Erlang.Pattern.Variable>().ToArray();
            var fields = row.Fields.OrderBy(pair => pair.Value).ToArray();
            Erlang.Pattern.Variable[] captures = [id, .. parameters,
                .. fields.Select(pair => new Erlang.Pattern.Variable(pair.Key))];
            Erlang.Pattern.Variable[] scope = [.. captures, x, y, collection, carrier];
            if (!DistinctBindings(scope) || !HasClosureInputs(callback, scope, captures)
                || function.Arity + fields.Length >= FirstReservedXRegister)
                return false;

            int last = function.Arity - 1;
            var constant = ReadIncomingFloatSeed(function);
            if (constant is null)
            {
                EmitTupleArityGuard(last, 2, failure);
                for (int i = 0; i < 2; i++)
                {
                    owner.EmitTuplePart(last, i, function.Arity);
                    EmitProjectionTest(IsFloat, function.Arity, failure);
                }
            }

            int live = constant is null ? function.Arity : last;
            owner.EmitClosureAllocation(captures.Length, live, 1);
            var registers = new Dictionary<string, int> { [id.Name] = 0 };
            for (int i = 0; i < parameters.Length; i++)
                registers[parameters[i].Name] = i + 2;

            // The final projection replaces its record. Earlier projections
            // occupy registers above the live prefix.
            for (int i = 0; i < fields.Length; i++)
            {
                int destination = i + 1 == fields.Length ? 1 : live + i;
                owner.EmitTuplePart(1, fields[i].Value, destination);
                registers[fields[i].Key] = destination;
            }

            var previous = entryCaptureOrder;
            try
            {
                entryCaptureOrder = captures.Take(parameters.Length + 1).Concat(captures.Skip(parameters.Length + 1).Reverse())
                    .Select((p, i) => (p.Name, Index: i)).ToDictionary(pair => pair.Name, pair => pair.Index);
                EmitGeneralClosure(callback, heapChecked: true, captureRegisters: registers);
            }
            finally
            {
                entryCaptureOrder = previous;
            }

            if (last - 1 != 2)
                owner.MoveRegister(
                    XRegisterTag,
                    last - 1,
                    XRegisterTag,
                    2
                );
            if (constant is null)
                owner.MoveRegister(
                    XRegisterTag,
                    last,
                    XRegisterTag,
                    1
                );
            else
                owner.EmitConstant(constant, 1);

            EmitPreparedTail(fold, location);

            return true;
        }
    }
}
