using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // Prove the invariant at this particular call site. Other callers can
    // seed the same function with arbitrary terms. A successful recursive
    // edge must preserve the accumulator or prepend only proven tuples.
    private bool HasTupleAccumulatorResult(
        Expr.Call seed,
        int width,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> definitions
    )
    {
        if (OnLoadFunction is not null || seed.Arguments.Count == 0 || !IsNilExpression(seed.Arguments[^1])
            || ReadLocal(seed) is not { } collector)
        {
            return false;
        }

        bool returnsList = false;
        foreach (var row in collector.Clauses)
        {
            string? accumulator = row.Patterns[^1] switch
            {
                Pattern.Variable variable => variable.Name,
                AliasPattern { Right: Pattern.Variable binding } => binding.Name,
                AliasPattern { Left: Pattern.Variable binding } => binding.Name,
                _ => null
            };
            if (accumulator == VariableScopeNames.Wildcard || !CheckExit(row.Body, accumulator, null))
            {
                return false;
            }
        }

        return returnsList;

        FunctionDefinition? ReadLocal(Expr.Call call)
        {
            var key = (call.Function, call.Arguments.Count);

            return call is { Module: null, DynamicRemote: false } && !IsDeclaredNative(key)
                && definitions.TryGetValue(key, out var local) && !local.IsInlineFailure ? local : null;
        }

        bool TupleResult(Expr expression) => expression switch
        {
            Expr.Tuple tuple => tuple.Items.Count == width,
            Expr.Call call when ReadLocal(call) is { } local => local.Clauses.All(row =>
                (row.Body is Expr.Sequence sequence ? sequence.Items[^1] : row.Body) is Expr.Tuple result
                && result.Items.Count == width),
            _ => false
        };

        bool CheckExit(Expr expression, string? accumulator, string? known)
        {
            if (expression is Expr.Case decision && TupleResult(decision.Value))
            {
                return decision.Clauses.All(branch => CheckExit(
                    branch.Body,
                    accumulator,
                    branch.Patterns is [Pattern.Variable variable] ? variable.Name : null
                ));
            }

            if (expression is not Expr.Call { DynamicRemote: false } call)
            {
                return false;
            }

            if (call is { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, Arguments: [Expr.Variable output] }
                && output.Name == accumulator)
            {
                returnsList = true;

                return true;
            }

            if (call.Module is not null || call.Function != seed.Function || call.Arguments.Count != seed.Arguments.Count)
            {
                return false;
            }

            return call.Arguments[^1] switch
            {
                Expr.Variable tail => tail.Name == accumulator,
                Expr.List list => (list.Tail is null || IsNilExpression(list.Tail)
                    || list.Tail is Expr.Variable rest && rest.Name == accumulator)
                    && list.Items.All(item => item is Expr.Variable field ? field.Name == known : TupleResult(item)),
                _ => false
            };
        }
    }

    private bool IsCollectedTupleStream(
        Clause clause,
        Expr.ListComprehension query,
        Expr.Variable source,
        int width,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> definitions
    )
    {
        Expr.Call? producer = clause.Body switch
        {
            Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call call }, var tail] }
                when result.Name == source.Name && ReferenceEquals(tail, query) => call,
            Expr.Case
            {
                Value: Expr.Call call, Clauses: [_,
                {
                    Patterns: [Pattern.List
                    { Items.Count: 1, Tail: Pattern.Variable rest }], Body: Expr.List { Tail: var tail }
                }]
            }
                when rest.Name == source.Name && ReferenceEquals(tail, query) => call,
            _ => null
        };

        return producer is not null && HasTupleAccumulatorResult(producer, width, definitions);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCollectedTupleMap(FunctionDefinition function)
        {
            if (!function.HasProvenRecursiveTupleInput || !function.IsRecursiveListMapper
                || function.Arity != 1 || function.RecursiveGenerator is not
                {
                    Items: [Expr.Call { Arguments: [Expr.Variable input] } map],
                    Qualifiers: [ComprehensionQualifier.Generator { Pattern: Pattern.Tuple row }]
                }
                || function.Clauses[0].Body is not Expr.List { Tail: Expr.Call loop }
                || !TryResolveOrdinaryCallTarget(map, out _))
            {
                return false;
            }

            int offset = row.Items.ToList().FindIndex(field => field is Pattern.Variable value && value.Name == input.Name);
            if (offset < 0)
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(0, offset, 0);
            var previous = EmitBranchCall(map, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(loop, previous);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(empty);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
