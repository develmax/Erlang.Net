using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Split a literal switch into independent list columns. A fallback
        // without bindings lets us reuse the selector for the first head.
        private bool TryEmitListResultColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                .., { Guard: null, Patterns: [var a, var b, var c], Body: var body }]
                || !IsWildcard(a) || !IsWildcard(b) || !IsWildcard(c)
                || !TryFoldSourceConstant(body, out var fallback))
            {
                return false;
            }

            var columns = new SortedDictionary<Atom, List<Clause>>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, _, _] })
                {
                    return false;
                }

                if (!columns.TryGetValue(key, out var rows))
                {
                    rows = [];
                    columns.Add(key, rows);
                }

                rows.Add(row);
            }

            if (columns.Count < 2)
            {
                return false;
            }

            var actions = new Dictionary<Atom, Action<int>>();
            var shared = new Dictionary<Term, Action<int>>();
            foreach (var (key, rows) in columns)
            {
                if (rows is [
                    {
                        Patterns: [_, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable], Tail: null }, var third],
                        Body: var constant
                    }] && IsWildcard(third) && TryFoldSourceConstant(constant, out var answer))
                {
                    if (!shared.TryGetValue(answer, out var block))
                    {
                        block = miss =>
                        {
                            EmitColumnTail(1, 0, miss);
                            EmitProjectionTest(IsNil, 0, miss);
                            owner.EmitLiteralReturn(answer);
                        };
                        shared.Add(answer, block);
                    }

                    actions.Add(key, block);
                }
                else if (PlanResultColumn(rows) is { } plan)
                {
                    actions.Add(key, plan);
                }
                else
                {
                    return false;
                }
            }

            int absent = Label();
            var targets = actions.Values.Distinct().ToDictionary(action => action, _ => Label());
            owner.EmitMembershipSelect(0, absent, columns.Keys.Select(key => ((Term)key, targets[actions[key]])));
            foreach (var (emit, label) in targets.Reverse())
            {
                Mark(label);
                emit(absent);
            }

            Mark(absent);
            owner.EmitLiteralReturn(fallback);

            return true;
        }

        private void EmitColumnTail(int input, int output, int miss)
        {
            EmitProjectionTest(IsNonemptyList, input, miss);
            owner.Op(GetTail, XRegisterTag, input);
            owner.Operand(XRegisterTag, output);
        }

        private Action<int>? PlanResultColumn(List<Clause> rows)
        {
            if (rows is not [
                {
                    Patterns: [_, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first, ..] items } list, var context],
                    Body: var body
                }] || !IndependentVariables(items) || IsWildcard(first))
            {
                return PlanTaggedListColumn(rows);
            }

            if (items.Count == 1 && IsWildcard(context) && (list.Tail is null || IsWildcard(list.Tail))
                && body is Expr.List { Tail: null, Items: [Expr.Call call] }
                && HasOrdinaryClosedTryTarget(call) && MatchesVariables(call.Arguments, first))
            {
                return miss =>
                {
                    if (list.Tail is null)
                    {
                        EmitProjectList(
                            1,
                            0,
                            1,
                            miss
                        );
                        EmitProjectionTest(IsNil, 1, miss);
                        EmitFrameAllocation(1, 0);
                    }
                    else
                    {
                        EmitProjectionTest(IsNonemptyList, 1, miss);
                        EmitFrameAllocation(2, 0);
                        owner.Op(GetHead, XRegisterTag, 1);
                        owner.Operand(XRegisterTag, 0);
                    }

                    EmitBranchCall(call, location);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    owner.EmitFrameReturn(0);
                };
            }

            if (list.Tail is not null || items is not [_, Erlang.Pattern.Variable second])
            {
                return null;
            }

            if (IsWildcard(context) && !IsWildcard(second)
                && body is Expr.List { Tail: null, Items: [Expr.Call left, Expr.Call right] }
                && HasOrdinaryClosedTryTarget(left) && MatchesVariables(left.Arguments, first)
                && HasOrdinaryClosedTryTarget(right) && MatchesVariables(right.Arguments, second))
            {
                return miss =>
                {
                    EmitProjectList(
                        1,
                        0,
                        1,
                        miss
                    );
                    EmitProjectList(
                        1,
                        2,
                        1,
                        miss
                    );
                    EmitProjectionTest(IsNil, 1, miss);
                    EmitFrameAllocation(3, 1);
                    SaveOutgoingX(2, 0);
                    var at = EmitBranchCall(left, location);
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    EmitBranchCall(right, at);
                    EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                    owner.EmitFrameReturn(1);
                };
            }

            if (context is not Erlang.Pattern.Variable selector || !IndependentVariables(items, selector)
                || IsWildcard(selector) || body is not Expr.Case
                {
                    Value: Expr.Variable input, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var yes },
                    { Guard: null, Patterns: [var other], Body: var no }]
                }
                || selector.Name != input.Name || !IsWildcard(other)
                || Arm(yes) is not { } hit || Arm(no) is not { } fallback)
            {
                return null;
            }

            return miss =>
            {
                EmitProjectList(
                    1,
                    0,
                    1,
                    miss
                );
                EmitColumnTail(1, 1, miss);
                EmitProjectionTest(IsNil, 1, miss);
                int skip = Label();
                owner.EmitAtomTest(2, key.Name, skip);
                hit();
                Mark(skip);
                fallback();
            };

            Action? Arm(Expr expression)
            {
                if (expression is not Expr.List { Items: [Expr.Call { Arguments: [Expr.Variable source, var arg] } target, ..] } cell
                    || source.Name != first.Name || !HasOrdinaryClosedTryTarget(target)
                    || !TryFoldSourceConstant(arg, out var value)
                    || !TryFoldSourceConstant(cell with
                    {
                        Items = cell.Items.Skip(1).ToArray()
                    }, out var tail))
                {
                    return null;
                }

                return () =>
                {
                    EmitFrameAllocation(1, 0);
                    owner.EmitConstant(value, 1);
                    EmitBranchCall(target, location);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    EmitClosedListCell(tail);
                    owner.EmitFrameReturn(0);
                };
            }
        }

        private Action<int>? PlanTaggedListColumn(List<Clause> rows)
        {
            if (rows is not [
                {
                    Patterns: [_, var skip, Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable field]
                    }],
                    Body: Expr.List
                    {
                        Tail: null, Items: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom tag }, Expr.Call call]
                        }]
                    }
                },
                {
                    Patterns: [_, Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable] }, var unused],
                    Body: var one
                },
                {
                    Patterns: [_, Erlang.Pattern.List { Tail: null, Items: [_, _] items }, Erlang.Pattern.Variable key],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable input, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom test }], Body: var hit },
                        { Guard: null, Patterns: [var any], Body: var miss }]
                    }
                }]
                || !IsWildcard(skip) || IsWildcard(field) || !MatchesVariables(call.Arguments, field)
                || !HasOrdinaryClosedTryTarget(call) || !IsWildcard(unused)
                || IsWildcard(key) || !IndependentVariables(items, key) || key.Name != input.Name || !IsWildcard(any)
                || !TryFoldSourceConstant(one, out var answer) || !TryFoldSourceConstant(hit, out var value)
                || !TryFoldSourceConstant(miss, out var fallback) || !answer.Equals(fallback))
            {
                return null;
            }

            return absent =>
            {
                const int PairHeapWords = 3;
                int next = Label();
                int single = Label();
                int common = Label();
                EmitDetailRecordTest(
                    2,
                    2,
                    kind,
                    next
                );
                EmitFrameAllocation(3, 0);
                owner.EmitTuplePart(2, 1, 0);
                EmitBranchCall(call, location);
                EmitOwnedRecordHeap(PairHeapWords + ConsHeapWords, 1);
                EmitMatchedPair(tag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                owner.EmitFrameReturn(0);
                Mark(next);
                EmitColumnTail(1, 0, absent);
                EmitColumnTail(0, 0, single);
                EmitProjectionTest(IsNil, 0, absent);
                owner.EmitAtomTest(2, test.Name, common);
                owner.EmitLiteralReturn(value);
                Mark(single);
                EmitProjectionTest(IsNil, 0, absent);
                Mark(common);
                owner.EmitLiteralReturn(answer);
            };
        }
    }
}
