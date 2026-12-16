using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecordKeyColumn(
            Integer Head,
            Integer Next,
            Term Suffix,
            int Projection,
            Atom? Output
        )
        {
            public int Entry { get; set; }
        }

        private bool TryEmitRecordKeyColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 6
                || function.Clauses[^1] is not { Guard: null } fallback || !HasUnconditionalParameters(fallback)
                || !TryFoldSourceConstant(fallback.Body, out var constant))
            {
                return false;
            }

            var columns = new List<RecordKeyColumn>();
            var pairs = new List<Clause>();
            Atom? common = null;
            int size = 0;
            int key = -1;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple, var input] }
                    || !HasTupleTag(tuple, out Atom tag)
                    || common is not null && (common.Name != tag.Name || size != tuple.Items.Count))
                {
                    return false;
                }

                common = tag;
                size = tuple.Items.Count;
                int selected = -1;
                int field = -1;
                for (int i = 1; i < size; i++)
                {
                    var element = tuple.Items[i];
                    if (IsEffectWildcard(element))
                    {
                        continue;
                    }

                    if (element is Erlang.Pattern.Variable && field < 0)
                    {
                        field = i;
                    }
                    else if (element is not Erlang.Pattern.Variable && selected < 0)
                    {
                        selected = i;
                    }
                    else
                    {
                        return false;
                    }
                }

                if (selected < 0 || key >= 0 && key != selected
                    || ReadClosedListTree(tuple.Items[selected]) is not Cons
                    {
                        Head: Integer leading,
                        Tail: Cons { Head: Integer next, Tail: Cons suffix }
                    }
                    || !Proper(suffix))
                {
                    return false;
                }

                key = selected;
                if (field < 0 && input is Erlang.Pattern.Tuple)
                {
                    pairs.Add(row);
                    columns.Add(new(
                        leading,
                        next,
                        suffix,
                        -1,
                        null
                    ));
                }
                else if (field > 0 && IsEffectWildcard(input) && tuple.Items[field] is Erlang.Pattern.Variable value
                    && row.Body is Expr.List { Items: [var expression], Tail: null }
                    && ReadColumnPair(expression, value) is { } result)
                {
                    columns.Add(new(
                        leading,
                        next,
                        suffix,
                        field,
                        result
                    ));
                }
                else
                {
                    return false;
                }
            }

            if (pairs is not [
                {
                    Patterns: [_, Erlang.Pattern.Tuple { Items: [var leftNil, Erlang.Pattern.Variable right] }],
                    Body: Expr.List { Items: [var rightExpr], Tail: null }
                },
                {
                    Patterns: [_, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, var rightNil] }],
                    Body: Expr.List { Items: [var leftExpr], Tail: null }
                },
                {
                    Patterns: [_, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                    Body: Expr.List { Items: [var rightBoth, var leftBoth], Tail: null }
                }]
                || !IsEmptyListPattern(leftNil) || !IsEmptyListPattern(rightNil) || !DistinctBindings(a, b)
                || ReadColumnPair(rightExpr, right) is not { } second || ReadColumnPair(leftExpr, left) is not { } first
                || ReadColumnPair(rightBoth, b)?.Name != second.Name || ReadColumnPair(leftBoth, a)?.Name != first.Name)
            {
                return false;
            }

            var pivot = columns.First(item => item.Projection == -1);
            var simple = columns.Where(item => item.Projection >= 0).ToArray();
            if (simple.Length < 2 || columns.Where(item => item.Projection == -1).Any(item =>
                    item.Head.Value != pivot.Head.Value || item.Next.Value != pivot.Next.Value
                    || TermOrder.Compare(item.Suffix, pivot.Suffix, exact: true) != 0)
                || simple.Any(item => item.Head.Value == pivot.Head.Value)
                || simple.GroupBy(item => item.Head.Value).Any(group => group.Count() < 2
                    || group.Select(item => item.Next.Value).Distinct().Count() != group.Count()
                    || group.Select(item => (item.Projection, item.Output!.Name)).Distinct().Count() != 1))
            {
                return false;
            }

            var paths = simple.GroupBy(item => item.Head.Value)
                .Select(group => group.OrderByDescending(item => item.Next.Value).ToArray())
                .Append([pivot]).OrderByDescending(group => group[0].Head.Value).ToArray();
            var labels = new List<(RecordKeyColumn[] Arms, int Entry, int Success, int Join)>();
            foreach (var arms in paths)
            {
                int start = Label();
                if (arms[0] != pivot)
                {
                    foreach (var arm in arms)
                    {
                        arm.Entry = Label();
                    }
                }

                labels.Add((arms, start, Label(), arms[0] == pivot ? Label() : 0));
            }

            int reject = Label();
            owner.EmitRecordTest(
                reject,
                XRegisterTag,
                0,
                common!,
                size
            );
            owner.EmitTuplePart(0, key, 2);
            Split(3);
            owner.EmitMembershipSelect(3, reject, labels.AsEnumerable().Reverse().Select(path => ((Term)path.Arms[0].Head, path.Entry)));
            foreach (var (arms, start, success, join) in labels)
            {
                Mark(start);
                if (arms[0] != pivot)
                {
                    owner.EmitNonemptyList(2, reject);
                    owner.EmitTuplePart(0, arms[0].Projection, 0);
                    owner.EmitListParts(
                        2,
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.EmitMembershipSelect(1, reject, arms.Reverse().Select(path => ((Term)path.Next, path.Entry)));
                    foreach (var arm in arms)
                    {
                        Mark(arm.Entry);
                        Match(2, arm.Suffix);
                        if (arm != arms[^1])
                        {
                            JumpTo(success);
                        }
                    }

                    Mark(success);
                    Single(arms[0].Output!, 0);
                    continue;
                }

                Split(0);
                Match(0, pivot.Next);
                Term rest = pivot.Suffix;
                while (rest is Cons cell)
                {
                    Split(0);
                    Match(0, cell.Head);
                    rest = cell.Tail;
                }

                owner.EmitNilTest(XRegisterTag, 2, reject);
                owner.EmitTupleCheck(1, 2, reject);
                owner.EmitTuplePart(1, 0, 0);
                owner.EmitTuplePart(1, 1, 1);
                owner.EmitNilTest(XRegisterTag, 0, success);
                Single(second, 1);
                Mark(success);
                owner.EmitNilTest(XRegisterTag, 1, join);
                Single(first, 0);
                Mark(join);
                EmitOwnedRecordHeap(2 * (3 + ConsHeapWords), 2);
                EmitWrappingPair(first, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(second);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.instructions.WriteByte(Return);
            }

            Mark(reject);
            owner.EmitLiteralReturn(constant);

            return true;

            static bool Proper(Term rest)
            {
                while (rest is Cons cons)
                {
                    rest = cons.Tail;
                }

                return rest is Nil;
            }

            static Atom? ReadColumnPair(Expr expression, Erlang.Pattern.Variable input) =>
                expression is Expr.Tuple { Items: [Expr.Literal { Value: Atom name }, Expr.Variable value] }
                    && !IsWildcard(input) && value.Name == input.Name ? name : null;

            void Split(int head)
            {
                owner.EmitNonemptyList(2, reject);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    2
                );
            }

            void Match(int input, Term term)
            {
                owner.Op(ExactEqualTest, LabelTag, reject);
                owner.Operand(XRegisterTag, input);
                owner.LiteralOperand(term);
            }

            void Single(Atom tag, int source)
            {
                EmitOwnedRecordHeap(3 + ConsHeapWords, source + 1);
                EmitWrappingPair(tag, source);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
