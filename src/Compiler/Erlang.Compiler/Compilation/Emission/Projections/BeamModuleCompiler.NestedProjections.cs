using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitFilteredTupleCallback(FunctionDefinition function)
        {
            if (!(owner.layoutProbeSource ?? owner).filteredTupleClosureTargets.TryGetValue((function.Name, function.Arity), out int target)
                || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || function.Clauses[0] is not
                {
                    Guard: { } guard,
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable value]
                        }]
                    }, Erlang.Pattern.Variable closure],
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Variable left,
                        Expr.Apply { Function: Expr.Variable fn, Arguments: [Expr.Variable right] }]
                        }]
                    }
                }
                || !DistinctBindings(key, value, closure) || left.Name != key.Name || right.Name != value.Name || fn.Name != closure.Name)
                return false;

            var excluded = new SortedSet<Atom>(MapKeyOrder);
            foreach (var test in FoldConjuncts(guard))
            {
                if (test is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable input,
                        Right: Expr.Literal { Value: Atom skip }
                    } || input.Name != key.Name)
                    return false;

                excluded.Add(skip);
            }

            if (excluded.Count < 2)
                return false;

            int accept = Label();
            int reject = Label();
            int empty = Label();
            EmitProjectList(
                0,
                2,
                0,
                empty
            );
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                2,
                reject
            );
            owner.EmitTuplePart(2, 0, 3);
            EmitAtomMatrixSelection(3, accept, excluded.Select(atom => (atom, reject)));
            Mark(accept);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(2, 1, 0);
            owner.EmitFieldCall(1, target);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 2);
            owner.EmitFieldCall(function.Arity, entry);
            EmitDelayedPairCons();
            Mark(reject);
            EmitNestedTail(function.Arity, entry);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitNestedTupleProjection(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper || function.HasProvenRecursiveTupleInput
                || !entries.TryGetValue((function.Name, 1), out int entry)
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple input] }],
                    Body: Expr.List { Items: [Expr.Tuple result] }
                }
                || !IndependentVariables(input.Items) || !result.Items.Any(item => item is Expr.Tuple))
                return false;

            var fields = input.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            var selected = new List<int>();
            var allocations = new List<(int Destination, int[] Elements)>();

            int Reserve(Expr value)
            {
                if (value is Expr.Variable read)
                {
                    int field = Array.FindIndex(fields, item => item.Name == read.Name && !IsWildcard(item));
                    if (field < 0 || selected.Count > 0 && field <= selected[^1])
                        return -1;

                    selected.Add(field);

                    return selected.Count;
                }

                if (value is not Expr.Tuple tuple || tuple.Items.Count == 0)
                    return -1;

                int[] items = tuple.Items.Select(Reserve).ToArray();
                if (items.Any(item => item < 0))
                    return -1;

                allocations.Add((items[0], items));

                return items[0];
            }

            if (Reserve(result) != 1 || selected.Count >= FirstReservedXRegister)
                return false;

            // Strictly increasing, unique projections let each tuple overwrite
            // its first input after all descendant tuples have been built.
            int skip = Label();
            int empty = Label();
            EmitProjectList(
                0,
                1,
                0,
                empty
            );
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                fields.Length,
                skip
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(ConsHeapWords + allocations.Sum(item => item.Elements.Length + 1), 1);
            for (int i = 0; i < selected.Count; i++)
                owner.EmitTuplePart(
                    0,
                    selected[i],
                    i + 1,
                    YRegisterTag
                );

            foreach (var allocation in allocations)
            {
                owner.EmitTupleHeader(XRegisterTag, allocation.Elements.Length, allocation.Destination);
                foreach (int inputRegister in allocation.Elements)
                    owner.Operand(XRegisterTag, inputRegister);
            }

            EmitDigitCons(XRegisterTag, 1);
            owner.EmitFrameReturn(1);
            Mark(skip);
            EmitNestedTail(1, entry);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }
    }
}
