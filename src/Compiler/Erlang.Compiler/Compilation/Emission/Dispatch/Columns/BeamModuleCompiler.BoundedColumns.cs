using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitBoundedColumns(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 2)
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: null },
                    Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal a, Erlang.Pattern.Variable x] },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal b, Erlang.Pattern.Variable y] }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second, Expr.Variable third, Expr.Literal suffix] }
                }]
                && DistinctBindings(key, x, y) && IndependentVariables(
                    [tail],
                    key,
                    x,
                    y
                )
                && first.Name == key.Name && second.Name == x.Name && third.Name == y.Name)
            {
                owner.EmitNonemptyList(0, failure);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.EmitNilTest(XRegisterTag, 3, failure);
                owner.EmitNonemptyList(1, failure);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    4
                );
                MatchKey(3, a.Value);
                owner.EmitNonemptyList(4, failure);
                owner.Op(GetHead, XRegisterTag, 4);
                owner.Operand(XRegisterTag, 4);
                MatchKey(4, b.Value);
                EmitOwnedRecordHeap(5, 5);
                owner.EmitTuplePart(4, 1, 0);
                owner.EmitTuplePart(3, 1, 1);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(suffix.Value);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is not [var low, var high, { Guard: null } regular,
                { Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null }, Erlang.Pattern.Variable], Body: var done }]
                || !AttributeLiteral.TryNormalizeConstant(done, out var empty) || empty is not Nil
                || ReadColumn(low) is not { } lower || ReadColumn(high) is not { } upper || ReadColumn(regular) is not { } current
                || low.Guard is not Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable l, Right: Expr.Literal { Value: Integer min } }
                || high.Guard is not Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable h, Right: Expr.Literal { Value: Integer max } }
                || l.Name != lower.Key.Name || h.Name != upper.Key.Name || min.Value > max.Value
                || min.Value < long.MinValue || max.Value > long.MaxValue
                || upper.Head is not Expr.Literal exhausted
                || Extract(lower) is not { Index: Expr.Literal fixedKey, Second: var readValue } fixedPair
                || !fixedKey.Value.Equals(min) || readValue.Arguments[0] is not Expr.Literal alias || !alias.Value.Equals(min)
                || Extract(current) is not { Index: Expr.Variable varying, Second: var readColumn } standard
                || varying.Name != current.Key.Name || readColumn.Arguments[0] is not Expr.Variable selected || selected.Name != current.Key.Name)
            {
                return false;
            }

            int checkUpper = Label();
            int middle = Label();
            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.Op(IsLess, LabelTag, checkUpper);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(min);
            EmitColumns(fixedPair, lower.Next, true);
            Mark(checkUpper);
            owner.Op(IsLess, LabelTag, middle);
            owner.LiteralOperand(max);
            owner.EmitTypedRegister(2, AnyTypeBits, lower: (long)min.Value);
            EmitFrameAllocation(2, 0);
            EmitBranchCall(upper.Next, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.LiteralOperand(exhausted.Value), 0, 0);
            owner.EmitFrameReturn();
            Mark(middle);
            EmitColumns(standard, current.Next, false);
            Mark(finish);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;

            void MatchKey(int register, Term expected)
            {
                owner.EmitTupleCheck(register, 2, failure);
                owner.EmitTuplePart(register, 0, 5);
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 5);
                owner.LiteralOperand(expected);
            }

            (Erlang.Pattern.Variable Key, string Row, Expr Head, Expr.Call Next)? ReadColumn(Clause clause) =>
                clause is
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable index],
                        Tail: Erlang.Pattern.Variable cursor
                    }, Erlang.Pattern.Variable row],
                    Body: Expr.List { Items: [var head], Tail: Expr.Call next }
                }
                && DistinctBindings(index, cursor, row) && MatchesVariables(next.Arguments, cursor, row)
                && TryResolveOrdinaryCallTarget(next, out _) ? (index, row.Name, head, next) : null;

            (Expr Index, Expr.Call First, Expr.Call Second)? Extract((Erlang.Pattern.Variable Key, string Row, Expr Head, Expr.Call Next) branch) =>
                branch.Head is Expr.Tuple
                {
                    Items: [Expr.List
                    {
                        Tail: null, Items: [var index, Expr.Call
                        {
                            Function: AutoImportNames.Element, Arguments: [Expr.Literal, Expr.Variable source]
                        } one]
                    },
                    Expr.Call { Function: AutoImportNames.Element, Arguments: [_, Expr.Variable target] } two]
                }
                && source.Name == branch.Row && target.Name == branch.Row && owner.ResolvesErlangBif(one) && owner.ResolvesErlangBif(two)
                    ? (index, one, two) : null;

            void EmitColumns((Expr Index, Expr.Call First, Expr.Call Second) pair, Expr.Call next, bool constant)
            {
                int slots = constant ? 2 : 3;
                owner.EmitCallLine(pair.First, location);
                EmitElementInstruction(0);
                owner.LiteralOperand(((Expr.Literal)pair.First.Arguments[0]).Value);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, slots);
                var line = CallLocation(pair.First, location);
                owner.EmitCallLine(pair.Second, line);
                EmitElementInstruction(0);
                if (constant)
                {
                    owner.LiteralOperand(min);
                }
                else
                {
                    owner.EmitTypedRegister(
                        2,
                        NumberTypeBits,
                        (long)min.Value,
                        (long)max.Value
                    );
                }
                owner.EmitTypedRegister(1, TupleTypeBits);
                owner.Operand(XRegisterTag, slots + 1);
                EmitFrameAllocation(slots + 2, slots);
                for (int i = 0; i < slots; i++)
                {
                    SaveOutgoingX(i + 2, i);
                }
                EmitBranchCall(next, CallLocation(pair.Second, line));
                EmitOwnedRecordHeap(3 * ConsHeapWords + 3, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, slots - 2), null, 1);
                if (constant)
                {
                    EmitBranchCons(() => owner.LiteralOperand(min), 1, 1);
                }
                else
                {
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 1, 1);
                }
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(YRegisterTag, slots - 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
