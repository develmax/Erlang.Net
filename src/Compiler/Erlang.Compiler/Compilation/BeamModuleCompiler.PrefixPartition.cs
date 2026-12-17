using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Like group_value(cg_cons), factor a common spine before splitting
        // the integer column. A terminal prefix may not subsume another row.
        private sealed class PrefixColumn
        {
            internal SortedDictionary<System.Numerics.BigInteger, PrefixColumn> Edges { get; } = new();
            internal Action<int>? Accept
            {
                get; set;
            }

            internal bool Insert(IEnumerable<Integer> keys, Action<int> accept)
            {
                var node = this;
                foreach (var key in keys)
                {
                    if (node.Accept != null)
                    {
                        return false;
                    }

                    if (!node.Edges.TryGetValue(key.Value, out var child))
                    {
                        child = new PrefixColumn();
                        node.Edges.Add(key.Value, child);
                    }

                    node = child;
                }

                if (node.Accept != null || node.Edges.Count != 0)
                {
                    return false;
                }

                node.Accept = accept;

                return true;
            }
        }

        private void EmitPrefixColumn(PrefixColumn root, int original, int failure)
        {
            int head = original + 1;
            int tail = head + 1;
            var work = new Stack<(PrefixColumn Node, int? Entry)>();
            work.Push((root, null));
            while (work.TryPop(out var block))
            {
                if (block.Entry is int label)
                {
                    Mark(label);
                }

                var node = block.Node;
                if (node.Accept is { } emit)
                {
                    emit(failure);
                    continue;
                }

                int source = node == root ? original : tail;
                owner.EmitNonemptyList(source, failure);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    tail
                );
                if (node.Edges.Count == 1)
                {
                    var edge = node.Edges.First();
                    EmitExactInput(head, new Integer(edge.Key), failure);
                    work.Push((edge.Value, null));
                    continue;
                }

                var table = new List<(Term, int)>();
                foreach (var edge in node.Edges)
                {
                    int entry = Label();
                    table.Add((new Integer(edge.Key), entry));
                    work.Push((edge.Value, entry));
                }

                owner.EmitMembershipSelect(head, failure, table);
            }
        }

        private bool TryEmitPrefixPartition(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 4
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [var nil, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Tuple { Items: [Expr.Call first, Expr.Call second] }
                }
                || !IsEmptyListPattern(nil) || !DistinctBindings(left, right)
                || !MatchesVariables(first.Arguments, right) || !MatchesVariables(second.Arguments, left)
                || !BindColumnCall(ref first) || !BindColumnCall(ref second)
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest },
                    Erlang.Pattern.Variable outList, Erlang.Pattern.Variable others],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable next,
                        Expr.List { Items: [Expr.Variable previous], Tail: null },
                        Expr.List { Items: [Expr.Variable other], Tail: Expr.Variable saved }]
                    } skip
                }
                || !DistinctBindings(
                    item,
                    rest,
                    outList,
                    others
                ) || !HasOrdinaryClosedTryTarget(skip)
                || next.Name != rest.Name || previous.Name != outList.Name || other.Name != item.Name || saved.Name != others.Name)
            {
                return false;
            }

            var root = new PrefixColumn();
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [var test], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable acc, Erlang.Pattern.Variable rejected],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable suffix,
                        Expr.List { Items: [var product], Tail: Expr.Variable prior }, Expr.Variable same]
                        } call
                    }
                    || !DistinctBindings(tail, acc, rejected) || !HasOrdinaryClosedTryTarget(call)
                    || suffix.Name != tail.Name || prior.Name != acc.Name || same.Name != rejected.Name)
                {
                    return false;
                }

                if (ReadRetainedPrefix(test) is { } prefix && prefix.Prefix.All(key => key is Integer)
                    && DistinctBindings(
                        tail,
                        acc,
                        rejected,
                        prefix.Tail
                    )
                    && product is Expr.Tuple { Items: [var key, Expr.Variable value] }
                    && prefix.Tail.Name == value.Name && TryFoldSourceConstant(key, out var tag))
                {
                    if (!root.Insert(
                        prefix.Prefix.Cast<Integer>(),
                        _ =>
                    {
                        EmitOwnedRecordHeap(3 + ConsHeapWords, 6);
                        owner.EmitTupleHeader(XRegisterTag, 2, 3);
                        owner.LiteralOperand(tag);
                        owner.Operand(XRegisterTag, 5);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 1);
                        EmitPreparedTail(call, location);
                    }
                    ))
                    {
                        return false;
                    }
                }
                else if (ReadClosedTuplePatternLiteral(test) is Cons { Head: Integer start, Tail: var remainder }
                    && TryFoldSourceConstant(product, out var literal))
                {
                    if (!root.Insert(
                        [start],
                        reject =>
                    {
                        EmitExactInput(5, remainder, reject);
                        EmitOwnedRecordHeap(ConsHeapWords, 3);
                        EmitBranchCons(() => owner.LiteralOperand(literal), 1, 1);
                        EmitPreparedTail(call, location);
                    }
                    ))
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            int miss = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            EmitPrefixColumn(root, 3, miss);
            Mark(miss);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitPreparedTail(skip, location);

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(first, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(second, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
