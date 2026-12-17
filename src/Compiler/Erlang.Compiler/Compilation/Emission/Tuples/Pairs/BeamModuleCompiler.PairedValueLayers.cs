using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful mapper with no appended tail constructs a proper
        // list. Follow direct, dominating bindings and forwarded parameters,
        // refusing unseeded recursion, aliases and escaping functions.
        private bool ReceivesMappedSpine(FunctionDefinition function, int column, bool tupleCells = false)
        {
            if (!CanEmitClosedTryTuple(function) || owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            {
                return false;
            }

            var active = new HashSet<(string, int, int)>();

            return Check(function, column);

            bool Check(FunctionDefinition input, int index)
            {
                var key = (input.Name, input.Arity, index);
                if (!active.Add(key))
                {
                    return false;
                }

                bool seed = false;
                bool valid = HasOnlyLocalCalls(
                    input,
                    input.Arity,
                    (caller, site) =>
                {
                    if (caller.Name == input.Name && caller.Arity == input.Arity)
                    {
                        return input.IsRecursiveListMapper && input.RecursiveGenerator is not null && input.Arity == 1;
                    }

                    seed = true;
                    var row = caller.Clauses.FirstOrDefault(c => HasUnshadowedInvocation(c, site));
                    if (row is null)
                    {
                        return false;
                    }

                    Expr argument = site.Arguments[index];
                    if (row.Body is Expr.Sequence sequence)
                    {
                        bool found = false;
                        foreach (var step in sequence.Items)
                        {
                            var value = step is Expr.Match m ? m.Value : step;
                            if (ReferenceEquals(value, site))
                            {
                                found = true;
                                break;
                            }

                            if (argument is Expr.Variable v && step is Expr.Match { Pattern: Erlang.Pattern.Variable name }
                                && name.Name == v.Name)
                            {
                                argument = value;
                            }
                        }

                        if (!found)
                        {
                            return false;
                        }
                    }
                    else if (!ReferenceEquals(site, row.Body))
                    {
                        return false;
                    }

                    if (argument is Expr.Variable forwarded)
                    {
                        int source = Array.FindIndex(row.Patterns.ToArray(),
                            p => p is Erlang.Pattern.Variable parameter && parameter.Name == forwarded.Name);

                        return source >= 0 && Check(caller, source);
                    }

                    return argument is Expr.Call producer && HasOrdinaryClosedTryTarget(producer)
                        && localFunctions[(producer.Function, producer.Arguments.Count)] is
                        { IsRecursiveListMapper: true, RecursiveGenerator: { Items: [var mapped] } }
                        && (!tupleCells || mapped is Expr.Tuple);
                }
                );
                active.Remove(key);

                return valid && seed;
            }
        }

        private sealed record PairedLayers(ValueLayer[] Left, ValueLayer[] Right, ValueLayer[] Outer)
        {
            internal int Words => Left.Concat(Right).Concat(Outer).Sum(item => item.Words) + 2 * ConsHeapWords;
        }

        private static PairedLayers? ReadPairedLayers(
            Expr expression,
            Erlang.Pattern.Variable first,
            Erlang.Pattern.Variable second
        )
        {
            // The two independent values meet in a two-element list.
            // Delay only immutable constructors, never a call or a match.
            var outer = new List<ValueLayer>();
            while (true)
            {
                if (expression is Expr.List { Items: [var a, var b], Tail: null }
                    && a is not Expr.Sequence && b is not Expr.Sequence
                    && ReadValueLayers(a, first) is { } left && ReadValueLayers(b, second) is { } right)
                {
                    outer.Reverse();

                    return new PairedLayers(left, right, outer.ToArray());
                }

                if (expression is Expr.List { Items: [var child], Tail: null })
                {
                    outer.Add(new ValueLayer(null));
                    expression = child;
                    continue;
                }

                if (expression is not Expr.Tuple tuple)
                {
                    return null;
                }

                var fields = new Term?[tuple.Items.Count];
                Expr? nested = null;
                for (int i = 0; i < fields.Length; i++)
                {
                    if (TryFoldSourceConstant(tuple.Items[i], out var value))
                    {
                        fields[i] = value;
                    }
                    else if (nested is null)
                    {
                        nested = tuple.Items[i];
                    }
                    else
                    {
                        return null;
                    }
                }

                if (nested is null)
                {
                    return null;
                }

                outer.Add(new ValueLayer(fields));
                expression = nested;
            }
        }

        private void EmitPairedLayers(
            PairedLayers plan,
            int left,
            int right,
            int output,
            int skip = 0
        )
        {
            for (int i = skip; i < plan.Right.Length; i++)
            {
                EmitValueLayers([plan.Right[i]], right, right);
            }

            EmitFormatCons(
                XRegisterTag,
                right,
                null,
                0,
                right
            );
            for (int i = skip; i < plan.Left.Length; i++)
            {
                EmitValueLayers([plan.Left[i]], left, left);
            }

            EmitFormatCons(
                XRegisterTag,
                left,
                XRegisterTag,
                right,
                output
            );
            foreach (var layer in plan.Outer)
            {
                EmitValueLayers([layer], output, output);
            }
        }

        private bool TryEmitPairedConstructors(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (function.Arity == 2)
            {
                return TryEmitSplitPairResult(function);
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: var literal },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                        Tail: Erlang.Pattern.Variable rest
                    }],
                    Body: Expr.Tuple { Items: [.., var item, Expr.Call next] } product
                }] || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(literal, out var empty)
                || !DistinctBindings(first, second, rest) || next.Function != function.Name
                || !MatchesVariables(next.Arguments, rest) || !HasOrdinaryClosedTryTarget(next)
                || ReadPairedLayers(item, first, second) is not { } plan)
            {
                return false;
            }

            var prefix = new List<Term>();
            foreach (var field in product.Items.SkipLast(2))
            {
                if (!TryFoldSourceConstant(field, out var value))
                {
                    return false;
                }

                prefix.Add(value);
            }

            // Keep one GC root for the tuple. Project its fields only
            // after the recursive call, when both will be consumed.
            int end = Label();
            EmitProjectList(
                0,
                1,
                2,
                end
            );
            owner.EmitTupleCheck(1, 2, failure);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(next, location);
            EmitOwnedRecordHeap(plan.Words + product.Items.Count + 1, 1);
            EmitSavedTuplePart(
                0,
                0,
                XRegisterTag,
                1
            );
            EmitSavedTuplePart(
                0,
                1,
                XRegisterTag,
                2
            );
            EmitPairedLayers(
                plan,
                1,
                2,
                1
            );
            owner.EmitTupleHeader(XRegisterTag, product.Items.Count);
            foreach (var constant in prefix)
            {
                owner.LiteralOperand(constant);
            }

            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(end);
            EmitProjectionTest(IsNil, 0, failure);
            owner.EmitLiteralReturn(empty);

            return true;
        }

        private bool TryEmitSplitPairResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable], Body: var nil },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable other],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable intermediate, Value: Expr.Call prepare },
                        Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call left },
                        Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call right },
                        var collection
                    ]
                    }
                }]
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil)
                || !DistinctBindings(
                    input,
                    other,
                    intermediate,
                    first,
                    second
                )
                || !MatchesVariables(prepare.Arguments, input) || !MatchesVariables(left.Arguments, intermediate)
                || !MatchesVariables(right.Arguments, other) || !HasOrdinaryClosedTryTarget(prepare)
                || !HasOrdinaryClosedTryTarget(left) || !HasOrdinaryClosedTryTarget(right)
                || ReadPairedLayers(collection, first, second) is not
                { Left: [{ Tuple: null }, ..], Right: [{ Tuple: null }, ..] } plan
                || !ReceivesMappedSpine(function, 0))
            {
                return false;
            }

            int nonempty = Label();
            owner.Op(IsNil, LabelTag, nonempty);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.instructions.WriteByte(Return);
            Mark(nonempty);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(prepare, location);
            at = EmitBranchCall(left, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(right, at);
            EmitOwnedRecordHeap(plan.Words, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                1
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitPairedLayers(
                plan,
                1,
                0,
                0,
                skip: 1
            );
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
