using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitConvertedRecordCapture(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 3 || function.Arity + 1 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable source, Value: Expr.Call initial },
                                Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call read },
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable part,
                            Value: Expr.Call { Arguments: [Expr.Variable reference, var key, ..] } load
                        },
                                Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call combine },
                                Expr.Match { Pattern: Erlang.Pattern.Variable element, Value: var constructor },
                                Expr.Match { Pattern: Erlang.Pattern.Tuple tested, Value: Expr.Variable selected } check,
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable revised,
                            Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable old, Fields: [
                                { Value: Expr.List { Items: [Expr.Variable inserted], Tail: Expr.Variable rest } } field]
                            } update
                        },
                                Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun { SelfName: null } closure },
                                Expr.Match { Pattern: Erlang.Pattern.Variable text, Value: Expr.Call invoke },
                                Expr.Match { Pattern: Erlang.Pattern.Variable extra, Value: Expr.List options },
                                Expr.Call { Arguments: [Expr.Variable computed, Expr.Variable path, .., Expr.Variable suffix] } tail]
                    }
                } row]
                || !HasUnconditionalParameters(row) || row.Patterns.Any(IsWildcard)
                || selected.Name != value.Name || old.Name != value.Name || inserted.Name != element.Name
                || !ReadOnlyField(tested, out int column, out var tag)
                || tested.Items[column] is not Erlang.Pattern.Variable prior || rest.Name != prior.Name
                || update.Name != tag.Name || update.Arity != tested.Items.Count || field.Index != column
                || constructor is Expr.RecordConstruction record
                    && (record.Wildcard is not null || record.Fields.Select(item => item.Name).Distinct().Count() != record.Fields.Count
                        || record.Fields.Any(item => !record.Definition.Fields.Any(fieldInfo => fieldInfo.Name == item.Name)))
                || ReadProviderTuple(constructor) is not { } tuple
                || tuple.Items.OfType<Expr.Call>().ToArray() is not [var conversion]
                || !MatchesVariables(conversion.Arguments, data)
                || ResolveProtectedPair(conversion, AutoImportNames.AtomToList) is not { } convert
                || ReadTupleWithCallResult(tuple, conversion, null) is not { } product
                || reference.Name != source.Name || !TryFoldSourceConstant(key, out var literal)
                || !BindColumnCall(ref load) || !BindColumnCall(ref combine)
                || !BindColumnCall(ref invoke) || !BindColumnCall(ref tail)
                || tail.Arguments.Count >= FirstReservedXRegister || computed.Name != text.Name || suffix.Name != extra.Name)
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var inputs = parameters.Select(input => input.Name).ToArray();
            var context = parameters[^1];
            var names = new HashSet<string>(inputs, StringComparer.Ordinal);
            var carried = parameters.Skip(2).ToArray();
            if (!BindOnce(
                names,
                source,
                data,
                part,
                value,
                element,
                prior,
                revised,
                callback,
                text,
                extra
            )
                || path.Name != inputs[0] || !MatchesVariables(load.Arguments.Skip(2).ToArray(), carried)
                || !MatchesVariables(combine.Arguments, [parameters[1], part, .. carried])
                || !MatchesVariables(invoke.Arguments, callback, context)
                || closure.Clauses is not [
                    { Guard: null, Patterns: [Erlang.Pattern.Variable receiver], Body: Expr.Call apply }]
                || !DistinctBindings(receiver, revised, context)
                || ReadFixedApply(apply) is not { Module: Expr.Variable module, Function: Expr.Literal } fixedCall
                || module.Name != receiver.Name || !MatchesVariables(fixedCall.Arguments, revised, context)
                || ReadEntryCallChain(initial, inputs) is not
                {
                    First: { ConstructedArgument: null } first,
                    Continuation: [{ Call: var outer, ListDestination: null }]
                }
                || ReadEntryCall(read, [source.Name]) is not { } readPlan
                || ReadEntryCall(combine, [part.Name], [data.Name, .. inputs.Reverse()]) is not { } merge
                || ReadCallArgumentConstructions(
                    [.. tail.Arguments.SkipLast(1), options],
                    -1,
                    new Dictionary<string, int> { [data.Name] = 0, [path.Name] = 1 },
                    inputs: new Dictionary<string, int> { [text.Name] = 0 }
                ) is not { } finish)
            {
                return false;
            }

            int count = parameters.Length;
            int reused = count - 1;
            int fail = Label();
            EmitBranchFrame(count, 1);
            EmitEntryCall(first);
            var at = CallLocation(first.Call, location);
            owner.EmitOrderedTailMoves(outer.Moves, outer.Constants,
                outer.SavedInputs?.Select(move => (move.Destination, count - move.Source)).ToList());
            at = EmitBranchCall(initial with
            {
                Module = outer.Module
            }, at);
            SaveOutgoingX(0, 0);
            EmitEntryCall(readPlan, at);
            at = CallLocation(read, at);

            // The new result crosses two calls. Consume the old binding
            // before reusing its slot, leaving the last register free
            // for the input which crosses both calls and the callback.
            ReloadOutgoingY(0, 1);
            for (int index = 2; index < count - 1; index++)
            {
                ReloadOutgoingY(count - index, index);
            }

            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, count - 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(literal, 1);
            at = EmitBranchCall(load, at);
            owner.EmitOrderedTailMoves(
                merge.Moves,
                merge.Constants,
                merge.SavedInputs,
                Enumerable.Range(2, count - 2).ToArray()
            );
            at = EmitBranchCall(combine, at);
            SaveOutgoingX(0, reused);
            ReloadOutgoingY(0, 0);

            // A conversion can raise before the match. No record proof
            // is available from the untrusted producer.
            at = EmitBranchCall(convert, at);
            EmitOwnedRecordHeap(product.Length + 1, 1);
            owner.EmitTupleWithCallResult(product, XRegisterTag);
            owner.EmitRecordTest(
                fail,
                YRegisterTag,
                reused,
                tag,
                tested.Items.Count
            );
            var captures = new (string Name, int Tag, int Index)[]
            {
                (context.Name, YRegisterTag, 1),
                (revised.Name, XRegisterTag, 0)
            };
            owner.EmitClosureAllocation(tested.Items.Count + 1 + ConsHeapWords + captures.Length, 1, 1);
            EmitSavedRecordField(reused, column, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitStackRecordUpdateTo(
                tested.Items.Count,
                reused,
                0,
                false,
                (column, XRegisterTag, 0, ConsTypeBits)
            );
            EmitProjectedEnvironment(closure, captures);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                reused
            );
            EmitRangeTrim(reused, 2);
            at = EmitBranchCall(invoke, at);
            EmitCallArgumentConstructions(finish, -1);
            EmitProtectedProjectionTail(tail, 2, at);
            EmitColumnMatchFailure(
                fail,
                check,
                YRegisterTag,
                reused
            );

            return true;
        }
    }
}
