using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // The generator's source stays in the caller. A normal return from
    // append guarantees that the left spine was traversable. The tail
    // still needs an independent proof from the dominating binding.
    private bool HasProjectedAppendGenerator(
        Clause clause,
        Expr.ListComprehension comprehension,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> functions
    )
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || OnLoadFunction is not null
            || SourceModule?.DeclaredNifs is { Count: > 0 }
            || comprehension is not
            {
                Items: [Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable use] }],
                Qualifiers: [ComprehensionQualifier.Generator
                {
                    Strict: false, Pattern: Erlang.Pattern.Variable item, Source: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable, Right: Expr.Variable tail
                    }
                }]
            }
            || item.Name == VariableScopeNames.Wildcard || item.Name != use.Name
            || ReadDominatingComprehensionValue(clause, comprehension, tail.Name) is not
                Expr.Call { Module: null, DynamicRemote: false } producer)
        {
            return false;
        }

        var key = (producer.Function, producer.Arguments.Count);

        return functions.TryGetValue(key, out var definition) && !IsDeclaredNative(key)
            && definition.Clauses.All(row => IsClosedSpine(row.Body));

        static bool IsClosedSpine(Expr expression) => expression switch
        {
            Expr.Sequence { Items: [.., var final] } => IsClosedSpine(final),
            Expr.Block block => IsClosedSpine(block.Body),
            Expr.List { Tail: null or Expr.Literal { Value: Nil } } or Expr.Literal { Value: Nil } => true,
            Expr.Case choice => choice.Clauses.All(row => IsClosedSpine(row.Body)),
            Expr.If choice => choice.Clauses.All(row => IsClosedSpine(row.Body)),
            _ => false
        };
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRetainedLookupProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call prepare },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field
                            ]
                                },
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                                    Arguments: [Expr.Literal key, Expr.Literal { Value: Integer index }, Expr.Variable source]
                                } find
                            } lookup,
                        Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.Call first },
                        Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: Expr.Call second },
                        Expr.Match { Pattern: Erlang.Pattern.Variable prefix, Value: Expr.Call pair },
                        Expr.Match { Pattern: Erlang.Pattern.Variable suffix, Value: Expr.Call project },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable mapped,
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable before, Right: Expr.Variable after
                                    } append]
                                } collect
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call summary },
                        Expr.List { Items: [var row], Tail: Expr.Variable tail }
                    ]
                        }
                    }]
                || !DistinctBindings(
                    input,
                    data,
                    field,
                    left,
                    right,
                    prefix,
                    suffix,
                    mapped,
                    result
                )
                || !MatchesVariables(prepare.Arguments, input) || !MatchesVariables(first.Arguments, data)
                || !MatchesVariables(second.Arguments, data) || !MatchesVariables(pair.Arguments, left, right)
                || !MatchesVariables(project.Arguments, field) || !MatchesVariables(summary.Arguments, mapped)
                || !index.Value.IsOne || !tag.Equals(key.Value) || source.Name != data.Name
                || before.Name != prefix.Name || after.Name != suffix.Name || tail.Name != mapped.Name
                || !HasOrdinaryClosedTryTarget(prepare) || !HasOrdinaryClosedTryTarget(first)
                || !HasOrdinaryClosedTryTarget(second) || !HasOrdinaryClosedTryTarget(pair)
                || !HasOrdinaryClosedTryTarget(project) || !HasOrdinaryClosedTryTarget(collect)
                || !HasOrdinaryClosedTryTarget(summary)
                || row is Expr.Sequence || ReadValueLayers(row, result) is not { Length: > 0 } layers)
            {
                return false;
            }

            int invalid = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(prepare, location);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(index, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(tag, 0);
            at = EmitBranchCall(find, at);
            SaveOutgoingX(0, 0);

            // keyfind/3 may return false or a tuple of a different
            // width. The key equality itself is exact for an atom.
            owner.EmitTupleCheck(0, 2, invalid);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(first, at);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(second, at);
            ReloadPair(1);
            at = EmitBranchCall(pair, at);

            // Project the saved lookup after consuming the last other
            // input. The resulting hole can be trimmed before the call.
            EmitSavedTuplePart(
                0,
                1,
                XRegisterTag,
                1
            );
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(project, at);
            ReloadPair(0);
            at = EmitBranchCall(FoldAppendCall(append) with
            {
                PreprocessorFile = append.PreprocessorFile
            }, at);
            at = EmitBranchCall(collect, at);
            SaveOutgoingX(0, 0);
            EmitBranchCall(summary, at);
            EmitOwnedRecordHeap(layers.Sum(layer => layer.Words) + ConsHeapWords, 1);
            EmitValueLayers(layers, 0, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            EmitColumnMatchFailure(
                invalid,
                lookup,
                XRegisterTag,
                0
            );

            return true;

            void ReloadPair(int slot)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(slot, 0);
                owner.InitStackSlot(slot);
            }
        }
    }
}
