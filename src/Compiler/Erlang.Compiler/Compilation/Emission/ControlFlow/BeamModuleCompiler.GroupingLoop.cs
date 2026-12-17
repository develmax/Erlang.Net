using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record GroupedInput(
            Erlang.Pattern.Variable Key,
            Erlang.Pattern.Variable Label,
            Erlang.Pattern.Variable Value,
            Erlang.Pattern.Variable Position,
            Erlang.Pattern.Variable Tail
        )
        {
            public bool Projects(Expr expression) => expression is Expr.Tuple tuple && MatchesVariables(
                tuple.Items,
                Label,
                Value,
                Position
            );
        }

        private static GroupedInput? ReadGroupedInput(Pattern pattern, params Erlang.Pattern.Variable[] bindings)
        {
            return pattern is Erlang.Pattern.List
            {
                Items: [Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable label] }, Erlang.Pattern.Variable value, Erlang.Pattern.Variable index]
                }],
                Tail: Erlang.Pattern.Variable rest
            } && DistinctBindings([key, label, value, index, rest, .. bindings])
                ? new(
                    key,
                    label,
                    value,
                    index,
                    rest
                )
                : null;
        }

        private void EmitGroupedInput(int list, int failure)
        {
            int item = list == 0 ? 1 : 5;
            int key = item + 2;
            owner.EmitListParts(
                list,
                XRegisterTag,
                item,
                XRegisterTag,
                item + 1
            );
            EmitTupleArityGuard(item, 3, failure);
            owner.EmitTuplePart(item, 0, key);
            EmitTupleArityGuard(key, 2, failure);
            if (list == 0)
            {
                EmitOwnedRecordHeap(4 + 2 * ConsHeapWords, 4);
            }

            int first = list == 0 ? 0 : 1;
            owner.EmitTuplePart(item, 1, first);
            owner.EmitTuplePart(item, 2, first + 1);
            if (list == 0)
            {
                owner.EmitTuplePart(key, 1, 4);
            }
            else
            {
                owner.EmitTuplePart(key, 0, item);
                owner.EmitTuplePart(key, 1, key);
            }
        }

        private void EmitGroupedItem(int first, int tag, int key)
        {
            owner.EmitTupleHeader(XRegisterTag, 3, first);
            owner.Operand(tag, key);
            owner.Operand(tag, tag == XRegisterTag ? first : key + 1);
            owner.Operand(tag, tag == XRegisterTag ? first + 1 : key + 2);
        }

        private void EmitWithSavedTail(int head, int tail, int output)
        {
            owner.Op(PutList, XRegisterTag, head);
            owner.Operand(YRegisterTag, tail);
            owner.Operand(XRegisterTag, output);
        }

        private void EmitClosedGroup(int key, int groups)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, key);
            owner.Operand(XRegisterTag, 0);
            EmitWithSavedTail(0, groups, 0);
        }

        private bool TryEmitGroupingLoop(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Patterns: [var input], Guard: null, Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                    Expr.Variable starting, Expr.List { Items: [Expr.List { Items: [var single], Tail: null }], Tail: null },
                    Expr.Variable suffix]
                    } seed
                },
                { Patterns: [var empty], Guard: null, Body: var nil }]
                && ReadGroupedInput(input) is { } first && first.Projects(single)
                && starting.Name == first.Key.Name && suffix.Name == first.Tail.Name && IsEmptyListPattern(empty)
                && IsNilExpression(nil) && entries.ContainsKey((seed.Function, 3)))
            {
                int stop = Label();
                owner.EmitNonemptyList(0, stop);
                EmitGroupedInput(0, failure);
                EmitGroupedItem(0, XRegisterTag, 4);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
                owner.EmitTuplePart(3, 0, 0);
                EmitPreparedTail(seed, location);
                Mark(stop);
                EmitListTerminator(0, failure);

                return true;
            }

            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable row], Tail: Erlang.Pattern.Variable rows }, var same],
                    Guard: null, Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable kept,
                        Expr.List { Items: [Expr.List { Items: [var item], Tail: Expr.Variable current }], Tail: Expr.Variable done },
                        Expr.Variable rest]
                    } repeat
                },
                {
                    Patterns: [Erlang.Pattern.Variable old, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }, var diff],
                    Guard: null, Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable next,
                        Expr.List
                        {
                            Items: [Expr.List { Items: [var added], Tail: null },
                            Expr.Tuple { Items: [Expr.Variable previous, Expr.Call close] }], Tail: Expr.Variable already
                        },
                        Expr.Variable more]
                    } advance
                },
                {
                    Patterns: [Erlang.Pattern.Variable last, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable t }, var end],
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Tuple { Items: [Expr.Variable final, Expr.Call finish] } },
                        Expr.Call { Arguments: [Expr.List { Items: [Expr.Variable joined], Tail: Expr.Variable complete }] } assemble]
                    }
                }]
                || ReadGroupedInput(same, row, rows) is not { } common || key.Name != common.Key.Name || kept.Name != key.Name
                || !common.Projects(item) || current.Name != row.Name || done.Name != rows.Name || rest.Name != common.Tail.Name
                || ReadGroupedInput(
                    diff,
                    old,
                    head,
                    tail
                ) is not { } changed || next.Name != changed.Key.Name || !changed.Projects(added)
                || previous.Name != old.Name || !MatchesVariables(close.Arguments, head) || already.Name != tail.Name || more.Name != changed.Tail.Name
                || !DistinctBindings(
                    last,
                    h,
                    t,
                    result
                ) || !IsEmptyListPattern(end) || final.Name != last.Name || !MatchesVariables(finish.Arguments, h)
                || joined.Name != result.Name || complete.Name != t.Name || repeat.Function != function.Name || advance.Function != function.Name
                || !TryResolveOrdinaryCallTarget(close, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !TryResolveOrdinaryCallTarget(assemble, out _) || !entries.TryGetValue((function.Name, 3), out int entry)
                || !HasOnlyLocalCalls(function, 3, (_, call) => call.Arguments[1] is Expr.List { Items.Count: > 0 }))
            {
                return false;
            }

            int split = Label();
            int finishAll = Label();
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.EmitNonemptyList(2, finishAll);
            EmitGroupedInput(2, failure);
            owner.Op(ExactEqualTest, LabelTag, split);
            owner.Operand(XRegisterTag, 5);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(4 + 2 * ConsHeapWords, 8);
            EmitGroupedItem(1, XRegisterTag, 7);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 4, 1);
            owner.MoveRegister(
                XRegisterTag,
                6,
                XRegisterTag,
                2
            );
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, null);
            Mark(split);
            EmitFrameAllocation(8, 7);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(7, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(6, 4);
            SaveOutgoingX(4, 5);
            SaveOutgoingX(0, 6);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(close, location);
            EmitOwnedRecordHeap(4 + 3 + 3 * ConsHeapWords, 1);
            EmitGroupedItem(1, YRegisterTag, 1);
            EmitClosedGroup(6, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 7);
            Mark(finishAll);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(5, 2);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(finish, location);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            EmitClosedGroup(1, 0);
            EmitBranchTail(assemble, 2, at);

            return true;
        }
    }
}
