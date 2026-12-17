using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DepthComparison(Term Result, SortedSet<long>[] Positions, Integer Lower);

        private static bool IsFreeCons(Erlang.Pattern pattern) =>
            pattern is Erlang.Pattern.List { Items: [var head], Tail: { } tail } && IndependentVariables([head, tail]);

        private static DepthComparison? ReadDepthComparison(
            Clause[] clauses,
            Clause rest,
            Term result,
            bool left
        )
        {
            // Rows with the same strict comparison and result commute. Group
            // them by the finite length of the column being discriminated.
            var sets = new Dictionary<int, SortedSet<long>>();
            foreach (var clause in clauses)
            {
                if (clause is not { Guard: Expr.Binary comparison, Patterns: [_, _, Erlang.Pattern.Literal { Value: Integer position }] }
                    || !Check(clause, comparison, out int length) || TermOrderLowerBound(position) is not { } depth)
                {
                    return null;
                }

                if (!sets.TryGetValue(length, out var group))
                {
                    sets.Add(length, group = []);
                }
                group.Add(depth);
            }

            if (sets.Count < 2 || sets.Keys.Max() != sets.Count || rest is not
                {
                    Patterns: [Erlang.Pattern.List first, Erlang.Pattern.List second, Erlang.Pattern.Variable depthName],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Binary order,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable actual,
                            Right: Expr.Literal { Value: Integer limit }
                        }
                    }
                } || !Check(rest, order, out int finalLength) || finalLength != 1
                || IsWildcard(depthName) || depthName.Name != actual.Name
                || !IndependentVariables(first.Items.Concat(second.Items).Append((left ? second : first).Tail!), depthName))
            {
                return null;
            }

            return new(result, Enumerable.Range(1, sets.Count).Select(i => sets[i]).ToArray(), limit);

            bool Check(Clause row, Expr.Binary guard, out int length)
            {
                length = 0;
                if (row.Patterns is not [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a, ..] } xs,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable b, ..] } ys, _]
                    || guard is not { Left: Expr.Variable x, Right: Expr.Variable y }
                    || guard.Operator != (left ? ErlangOperators.Less : ErlangOperators.Greater)
                    || IsWildcard(a) || IsWildcard(b) || x.Name != a.Name || y.Name != b.Name
                    || row.Body is not Expr.Literal literal || !literal.Value.Equals(result))
                {
                    return false;
                }

                var closed = left ? xs : ys;
                var open = left ? ys : xs;
                length = closed.Items.Count;

                return closed.Tail is null && open.Items.Count == 1 && open.Tail is { } remaining
                    && IndependentVariables(closed.Items.Concat(open.Items).Append(remaining));
            }
        }

        private bool TryEmitDepthComparison(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a], Tail: Erlang.Pattern.Variable xs },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable b], Tail: Erlang.Pattern.Variable ys },
                        Erlang.Pattern.Variable count],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable x, Expr.Variable y,
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable counter,
                            Right: Expr.Literal { Value: Integer step }
                        } increment]
                    } recur
                },
                { Guard: null, Patterns: [var nilA, var nilB, Erlang.Pattern.Variable], Body: Expr.Literal same },
                { Guard: null, Patterns: [var nilC, var rhs, var rhsCount], Body: Expr.Literal less },
                { Guard: null, Patterns: [var lhs, var nilD, var lhsCount], Body: Expr.Literal greater },
                    .., var endA, var endB, { Guard: null, Body: Expr.Literal fallback } last]
                || !DistinctBindings(
                    a,
                    xs,
                    ys,
                    count
                ) || a.Name != b.Name || x.Name != xs.Name || y.Name != ys.Name
                || counter.Name != count.Name || step.Value <= 0 || recur.Function != function.Name
                || !IsEmptyListPattern(nilA) || !IsEmptyListPattern(nilB) || !IsEmptyListPattern(nilC) || !IsEmptyListPattern(nilD)
                || !IsFreeCons(lhs) || !IsFreeCons(rhs) || !HasUnconditionalParameters(last)
                || !IndependentVariables([((Erlang.Pattern.List)lhs).Items[0], ((Erlang.Pattern.List)lhs).Tail!, lhsCount])
                || !IndependentVariables([((Erlang.Pattern.List)rhs).Items[0], ((Erlang.Pattern.List)rhs).Tail!, rhsCount]))
            {
                return false;
            }

            var middle = function.Clauses.Skip(4).SkipLast(3).ToArray();
            int split = Array.FindIndex(middle, row => row.Guard is Expr.Binary { Operator: ErlangOperators.Greater });
            if (split <= 0 || ReadDepthComparison(
                middle[..split],
                endA,
                less.Value,
                true
            ) is not { } left
                || ReadDepthComparison(
                    middle[split..],
                    endB,
                    greater.Value,
                    false
                ) is not { } right)
            {
                return false;
            }

            long? seed = null;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (_, call) =>
            {
                if (ReferenceEquals(call, recur))
                {
                    return true;
                }

                if (call.Arguments[2] is not Expr.Literal { Value: Integer start } || TermOrderLowerBound(start) is not { } lower)
                {
                    return false;
                }

                seed = Math.Min(seed ?? lower, lower);

                return true;
            }
            ) || seed is not { } minimum)
            {
                return false;
            }

            EmitDepthComparison(
                recur,
                increment,
                step,
                minimum,
                left,
                right,
                same.Value,
                fallback.Value
            );

            return true;
        }

        private void EmitDepthComparison(
            Expr.Call recur,
            Expr.Binary increment,
            Integer step,
            long minimum,
            DepthComparison left,
            DepthComparison right,
            Term equal,
            Term fallback
        )
        {
            int testNil = Label();
            int different = Label();
            int[] leftRows = left.Positions.Select(_ => Label()).ToArray();
            int second = Label();
            int[] rightRows = right.Positions.Select(_ => Label()).ToArray();
            int deeper = Label();
            int lt = Label();
            int testGreater = Label();
            int gt = Label();
            int empty = Label();
            int both = Label();
            int reject = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitNonemptyList(1, testNil);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.Op(ExactEqualTest, LabelTag, different);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 3);
            var at = location;
            owner.EmitArithmeticLine(increment.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 6);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
            Depth();
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            EmitPreparedTail(recur, at);
            Mark(testNil);
            owner.Op(ExactNotEqualTest, LabelTag, gt);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(Nil.Value);
            Mark(different);
            Column(
                0,
                left,
                leftRows,
                second,
                lt
            );
            Mark(second);
            owner.EmitNonemptyList(1, reject);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            Column(
                1,
                right,
                rightRows,
                deeper,
                gt
            );
            Mark(deeper);
            FinalRow(
                0,
                left,
                testGreater,
                lt
            );
            Mark(testGreater);
            FinalRow(
                1,
                right,
                reject,
                gt
            );
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, reject);
            owner.EmitNonemptyList(1, both);
            owner.EmitLiteralReturn(left.Result);
            Mark(both);
            owner.EmitNilTest(XRegisterTag, 1, reject);
            owner.EmitLiteralReturn(equal);
            Mark(reject);
            owner.EmitLiteralReturn(fallback);

            void Depth() => owner.EmitTypedRegister(2, IntegerTypeBits, lower: minimum);

            void Column(
                int side,
                DepthComparison table,
                int[] rows,
                int next,
                int success
            )
            {
                int cursor = side + 4;
                int compare = rows[^1];
                for (int i = 0; i < rows.Length - 1; i++)
                {
                    int current = i == 0 ? side : cursor;
                    owner.EmitNonemptyList(current, rows[rows.Length - i - 2]);
                    owner.Op(GetTail, XRegisterTag, current);
                    owner.Operand(XRegisterTag, cursor);
                }

                for (int length = rows.Length; length >= 1; length--)
                {
                    if (length < rows.Length)
                    {
                        Mark(rows[rows.Length - length - 1]);
                    }
                    owner.EmitNilTest(XRegisterTag, length == 1 ? side : cursor, next);
                    if (side == 0)
                    {
                        owner.EmitNonemptyList(1, reject);
                        owner.Op(GetHead, XRegisterTag, 1);
                        owner.Operand(XRegisterTag, 4);
                    }

                    var keys = table.Positions[length - 1];
                    if (keys.Count == 1)
                    {
                        owner.Op(ExactEqualTest, LabelTag, next);
                        Depth();
                        owner.LiteralOperand(Term.I(keys.Min));
                        if (length != 1)
                        {
                            JumpTo(compare);
                        }
                    }
                    else
                    {
                        owner.instructions.WriteByte(SelectValue);
                        Depth();
                        owner.Operand(LabelTag, next);
                        owner.instructions.WriteByte(ExtendedListOperand);
                        owner.Operand(BeamWire.UnsignedTag, 2 * keys.Count);
                        foreach (long key in keys)
                        {
                            owner.LiteralOperand(Term.I(key));
                            owner.Operand(LabelTag, compare);
                        }
                    }
                }

                Mark(compare);
                owner.Op(IsGreaterOrEqual, LabelTag, success);
                owner.Operand(XRegisterTag, side + 3);
                owner.Operand(XRegisterTag, 4 - side);
            }

            void FinalRow(
                int side,
                DepthComparison table,
                int next,
                int success
            )
            {
                owner.EmitNilTest(XRegisterTag, side, next);
                owner.Op(IsLess, LabelTag, next);
                owner.Operand(XRegisterTag, 3 + side);
                owner.Operand(XRegisterTag, 4 - side);
                owner.Op(IsGreaterOrEqual, LabelTag, reject);
                Depth();
                owner.LiteralOperand(table.Lower);
                Mark(success);
                owner.EmitLiteralReturn(table.Result);
            }
        }
    }
}
