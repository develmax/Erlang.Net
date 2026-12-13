using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTupleLastMap(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.Arity != 1
                || function.Clauses.Count < 2 || function.IsInlineFailure)
            {
                return false;
            }

            var arms = new SortedDictionary<int, Expr.Call>();
            foreach (var clause in function.Clauses)
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Tuple result }
                    || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister || result.Items.Count != tuple.Items.Count
                    || !IndependentVariables(tuple.Items) || tuple.Items.Any(IsEffectWildcard)
                    || result.Items[^1] is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _)
                    || !MatchesVariables(result.Items.SkipLast(1).Concat(call.Arguments).ToArray(), tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                    || !arms.TryAdd(tuple.Items.Count, call))
                {
                    return false;
                }
            }

            if (!HasTupleColumnInput(function))
            {
                return false;
            }

            var schedule = arms.Reverse().Select(pair => (Size: pair.Key, Call: pair.Value, Target: Label())).ToArray();
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2 * schedule.Length);
            foreach (var arm in schedule.Reverse())
            {
                owner.Operand(BeamWire.UnsignedTag, arm.Size);
                owner.Operand(LabelTag, arm.Target);
            }

            foreach (var arm in schedule)
            {
                Mark(arm.Target);
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitTuplePart(0, arm.Size - 1, 0);
                EmitBranchCall(arm.Call, location);
                EmitOwnedRecordHeap(arm.Size + 1, 1);
                for (int i = 0; i < arm.Size - 1; i++)
                {
                    owner.EmitTuplePart(
                        0,
                        i,
                        i + 1,
                        YRegisterTag
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, arm.Size);
                for (int i = 1; i < arm.Size; i++)
                {
                    owner.Operand(XRegisterTag, i);
                }
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }

            return true;
        }

        // Inspect lexical producers before comprehensions are lifted. A projection
        // of a tuple of tuples stays a tuple, even when the projected arity varies.
        private bool HasTupleColumnInput(FunctionDefinition function)
        {
            var compiler = owner.layoutProbeSource ?? owner;
            if (compiler.SourceModule is not { } module || compiler.OnLoadFunction is not null)
            {
                return false;
            }

            var definitions = new Dictionary<(string Name, int Arity), FunctionDefinition>();
            foreach (var item in module.Functions)
            {
                if (!definitions.TryAdd((item.Name, item.Arity), item))
                {
                    return false;
                }
            }
            var accepted = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (var caller in definitions.Values)
            {
                foreach (var node in LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk))
                {
                    if (node is Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: Expr.Call producer }, Expr.ListComprehension query] })
                    {
                        Accept(query, local, producer);
                    }
                    else if (node is Expr.Case
                    {
                        Value: Expr.Call source, Clauses: [_,
                        {
                            Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple shape], Tail: Erlang.Pattern.Variable tail }],
                            Body: Expr.List { Items: [Expr.Call head], Tail: Expr.ListComprehension more }
                        }]
                    }
                        && IndependentVariables(shape.Items, tail) && Columns(source, shape.Items.Count))
                    {
                        if (IsField(head, shape))
                        {
                            accepted.Add(head);
                        }
                        Accept(more, tail, source);
                    }
                }
            }

            return HasOnlyLocalCalls(
                function,
                1,
                compiler.exportedFunctions,
                definitions,
                (_, site) => accepted.Contains(site)
            );

            void Accept(Expr.ListComprehension query, Erlang.Pattern.Variable stream, Expr.Call producer)
            {
                if (query is
                    {
                        Items: [Expr.Call map], Qualifiers: [ComprehensionQualifier.Generator
                        {
                            Pattern: Erlang.Pattern.Tuple tuple, Source: Expr.Variable input
                        }]
                    } && !IsWildcard(stream) && input.Name == stream.Name
                    && IndependentVariables(tuple.Items) && IsField(map, tuple) && Columns(producer, tuple.Items.Count))
                {
                    accepted.Add(map);
                }
            }

            static bool IsField(Expr.Call call, Erlang.Pattern.Tuple shape) => call.Arguments is [Expr.Variable input]
                && shape.Items.OfType<Erlang.Pattern.Variable>().Any(field => !IsWildcard(field) && field.Name == input.Name);

            bool Columns(Expr.Call producer, int size)
            {
                if (!compiler.HasTupleAccumulatorResult(producer, size, definitions))
                {
                    return false;
                }

                var collector = definitions[(producer.Function, producer.Arguments.Count)];
                foreach (var row in collector.Clauses)
                {
                    if (row.Body is Expr.Case decision && !IsProduct(decision.Value))
                    {
                        return false;
                    }

                    foreach (var call in LocalFunctionEntries.Walk(row.Body).OfType<Expr.Call>())
                    {
                        if (call.Module is null && call.Function == collector.Name && call.Arguments.Count == collector.Arity
                            && call.Arguments[^1] is Expr.List list && list.Items.Any(item => item is not Expr.Variable && !IsProduct(item)))
                        {
                            return false;
                        }
                    }
                }

                return true;

                bool IsProduct(Expr value) => value is Expr.Call map && ReturnsTupleColumns(map, size);
            }
        }
    }
}
