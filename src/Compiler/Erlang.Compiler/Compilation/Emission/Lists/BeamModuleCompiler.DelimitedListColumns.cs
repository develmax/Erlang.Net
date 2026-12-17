using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ListStopColumn(
            Integer Selector,
            Term Delimiter,
            Term Tag,
            Term Key
        );

        private ListStopColumn? ReadListStopColumn(Clause row)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Literal { Value: Integer selector },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal delimiter], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable accumulator
                    ],
                    Body: Expr.Tuple
                    {
                        Items: [
                        Expr.Tuple { Items: [Expr.Literal tag, var lookup, Expr.Variable value] },
                        Expr.Variable remainder
                    ]
                    }
                }
                || !DistinctBindings(tail, accumulator) || remainder.Name != tail.Name || value.Name != accumulator.Name
                || ReadDictionaryConstantKey(lookup) is not { } key)
            {
                return null;
            }

            return new(
                selector,
                delimiter.Value,
                tag.Value,
                key
            );
        }

        // Only two recursive edges forward the selector unchanged. Seed
        // range facts exclusively from the other, literal, incoming edges.
        private (long Lower, long Upper)? ReadForwardedSelectorRange(FunctionDefinition function, Expr.Call step, Expr.Call refill)
        {
            long low = long.MaxValue;
            long high = long.MinValue;
            bool known = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (ReferenceEquals(call, step) || ReferenceEquals(call, refill))
                {
                    return true;
                }
                if (call.Arguments[0] is not Expr.Literal { Value: Integer key }
                    || key.Value < long.MinValue || key.Value > long.MaxValue
                    || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }
                low = Math.Min(low, (long)key.Value);
                high = Math.Max(high, (long)key.Value);

                return true;
            }
            );

            return known && low <= high ? (low, high) : null;
        }

        private bool TryEmitDelimitedListColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                _, _, ..,
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Variable selector,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable accumulator
                    ],
                    Body: Expr.Call { Arguments: [Expr.Variable nextKey, Expr.Variable nextList, var push] } step
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable current, var end, Erlang.Pattern.Variable previous],
                    Body: Expr.Call { Arguments: [Expr.Variable same, Expr.Call { Arguments.Count: 0 } fetch, Expr.Variable saved] } refill
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Literal { Value: Atom stop }, Erlang.Pattern.Variable source],
                    Body: var rejection
                }
            ]
                || !DistinctBindings(
                    selector,
                    head,
                    rest,
                    accumulator
                ) || !DistinctBindings(current, previous) || !DistinctBindings(prefix, source)
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name
                || nextKey.Name != selector.Name || nextList.Name != rest.Name || !RebuildsListCell(push, head, accumulator)
                || !IsEmptyListPattern(end) || !HasOrdinaryClosedTryTarget(refill) || refill.Function != function.Name
                || same.Name != current.Name || saved.Name != previous.Name || !TryResolveOrdinaryCallTarget(fetch, out var target)
                || ReadProjectedDiagnostic(rejection, source, prefix) is not { } diagnostic
                || ReadForwardedSelectorRange(function, step, refill) is not { } range)
            {
                return false;
            }

            var keys = new HashSet<Term>();
            var columns = new List<ListStopColumn>();
            foreach (var row in function.Clauses.Take(function.Clauses.Count - 3))
            {
                if (ReadListStopColumn(row) is not { } column || !keys.Add(column.Selector))
                {
                    return false;
                }
                columns.Add(column);
            }

            var arms = columns.OrderByDescending(c => c.Selector.Value).Select(c => (Column: c, Target: Label())).ToArray();
            int advance = Label();
            int terminal = Label();
            int nil = Label();
            owner.EmitMembershipSelect(
                0,
                advance,
                arms.Reverse().Select(a => ((Term)a.Column.Selector, a.Target)),
                IntegerTypeBits,
                range
            );
            foreach (var (column, label) in arms)
            {
                Mark(label);
                owner.EmitNonemptyList(1, terminal);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    4
                );
                owner.Op(ExactEqualTest, LabelTag, advance);
                owner.Operand(XRegisterTag, 3);
                owner.LiteralOperand(column.Delimiter);
                EmitOwnedRecordHeap(7, 5);
                EmitDictionaryConstantKey(column.Key, XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(column.Tag);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 4);
                owner.instructions.WriteByte(Return);
            }

            Mark(advance);
            owner.EmitNonemptyList(1, terminal);
            EmitOwnedRecordHeap(2, 3);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitRegisterTailTarget(step, 3);

            Mark(terminal);
            owner.Op(IsAtom, LabelTag, nil);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.EmitTypedRegister(1, AtomTypeBits);
            owner.LiteralOperand(stop);
            EmitProjectedDiagnostic(diagnostic, location);

            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(fetch with { Module = target }, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                refill,
                null,
                [],
                []
            ), at, 2);

            return true;
        }
    }
}
