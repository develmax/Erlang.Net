using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitColumnComparison(
            int register,
            Term value,
            int failure,
            byte test = ExactEqualTest,
            int tag = XRegisterTag
        )
        {
            owner.Op(test, LabelTag, failure);
            owner.Operand(tag, register);
            owner.LiteralOperand(value);
        }

        private void EmitIntegerColumn(int register, int failure, IEnumerable<(Integer Key, int Label)> table)
        {
            owner.Op(SelectValue, XRegisterTag, register);
            owner.EmitMembershipSelectTable(failure, table.OrderBy(pair => pair.Key.Value).Select(pair => ((Term)pair.Key, pair.Label)).ToArray());
        }

        private bool TryEmitListKeyTree(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [_, _, .., { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var fallback }]
                || !TryFoldSourceConstant(fallback, out var other))
            {
                return false;
            }

            var branches = new Dictionary<Term, PrefixDispatch>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause.Guard is not null || ReadClosedListPattern(clause.Patterns[0]) is not Cons key
                    || !TryFoldSourceConstant(clause.Body, out var value)
                    || !branches.TryAdd(key, new(0, _ => owner.EmitLiteralReturn(value))))
                {
                    return false;
                }
            }

            // No arm needs the original argument on failure; reuse X0 for each tail.
            int failure = 0;
            if (PlanPrefixDispatch(
                branches,
                1,
                () => failure,
                root: false,
                tail: 0
            ) is not { } split)
            {
                return false;
            }

            failure = Label();
            split.Emit(0);
            Mark(failure);
            owner.EmitLiteralReturn(other);

            return true;
        }

        private bool TryEmitProjectedIntegerColumn(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple pattern],
                    Body: Expr.List { Tail: null, Items: [var start, Expr.Variable argument] }
                }]
                || !IndependentVariables(pattern.Items) || !TryFoldSourceConstant(start, out var prefix))
            {
                return false;
            }

            int index = Array.FindIndex(pattern.Items.ToArray(), item => item is Erlang.Pattern.Variable input
                && !IsWildcard(input) && input.Name == argument.Name);
            if (index < 0)
            {
                return false;
            }

            var branches = new SortedDictionary<Integer, Term>(Comparer<Integer>.Create((a, b) => a.Value.CompareTo(b.Value)));
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple] } || tuple.Items.Count != pattern.Items.Count
                    || tuple.Items[index] is not Erlang.Pattern.Literal { Value: Integer key }
                    || !IndependentVariables(tuple.Items.Where((_, i) => i != index))
                    || !TryFoldSourceConstant(row.Body, out var value) || !branches.TryAdd(key, value))
                {
                    return false;
                }
            }

            int fallback = Label();
            var labels = branches.Keys.Reverse().ToDictionary(key => key, _ => Label());
            EmitTupleArityGuard(0, pattern.Items.Count, failure);
            owner.EmitTuplePart(0, index, 0);
            EmitIntegerColumn(0, fallback, branches.Keys.Select(key => (key, labels[key])));
            foreach (var (key, result) in branches.Reverse())
            {
                Mark(labels[key]);
                owner.EmitConstant(result, 0);
                owner.instructions.WriteByte(Return);
            }

            Mark(fallback);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitFormattingSingleton(XRegisterTag, 0);
            EmitFormattingCons(() => owner.LiteralOperand(prefix));
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
