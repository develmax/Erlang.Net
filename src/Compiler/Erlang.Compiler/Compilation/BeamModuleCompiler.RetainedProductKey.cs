using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRetainedProductKey(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity < 2 || function.Arity >= FirstReservedXRegister - 1 || function.Clauses is not [
                {
                    Guard: { } guard, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable index
                            ]
                            },
                            Value: Expr.Call { Arguments: [var first] } read
                        } match,
                        Expr.Call
                        {
                            Arguments: [
                            var second,
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable old, Right: Expr.Literal delta
                            } change
                        ]
                        } write,
                        Expr.Match { Pattern: Erlang.Pattern.Variable stamp, Value: Expr.Call { Arguments: [] } clock },
                        Expr.Match { Pattern: Erlang.Pattern.Variable row, Value: Expr.Tuple product },
                        Expr.Call
                        {
                            Arguments: [
                            var table, Expr.List { Tail: null, Items: [Expr.Variable key] }, Expr.Variable payload
                        ]
                        } insert,
                        Expr.Call { Arguments: [var property, Expr.Variable now] } store,
                        Expr.Variable returned
                    ]
                    }
                } clause]
                || !IndependentVariables(clause.Patterns) || !BindActionCall(ref read) || !BindActionCall(ref write)
                || !BindActionCall(ref clock) || !BindActionCall(ref insert) || !BindActionCall(ref store)
                || !TryFoldSourceConstant(first, out var source) || !TryFoldSourceConstant(second, out var destination)
                || !TryFoldSourceConstant(table, out var target) || !TryFoldSourceConstant(property, out var context)
                || old.Name != index.Name || key.Name != index.Name || returned.Name != index.Name
                || now.Name != stamp.Name || payload.Name != row.Name)
            {
                return false;
            }

            var args = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. args, index, stamp, row]) || !MatchesVariables(product.Items, [index, .. args, stamp]))
            {
                return false;
            }

            var checks = new List<(byte Test, int Register)>();
            foreach (var test in PredicateConjuncts(guard))
            {
                if (ReadEntryTypeGuard(clause, test) is not { } condition)
                {
                    return false;
                }

                checks.Add((condition.Opcode, condition.Register));
            }

            foreach (var (test, input) in checks)
            {
                EmitProjectionTest(test, input, failure);
            }

            int failed = Label();
            int count = args.Length;
            EmitFrameAllocation(count, count + 1);
            EmitFrameInitialization(0, 1);
            for (int i = count - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, count - i);
            }

            owner.EmitConstant(source, 0);
            var at = EmitBranchCall(read, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                failed
            );
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            EmitCursorArithmetic(change, 0, ref at);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(delta.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(destination, 0);
            at = EmitBranchCall(write, at);
            at = EmitBranchCall(clock, at);

            // The new value is both the last field of the product and
            // a later argument. Build directly from X0 before spilling it.
            EmitOwnedRecordHeap(product.Items.Count + 1 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, product.Items.Count, 1);
            owner.Operand(YRegisterTag, 0);
            for (int slot = count; slot > 0; slot--)
            {
                owner.Operand(YRegisterTag, slot);
            }

            owner.Operand(XRegisterTag, 0);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                2
            );
            SaveOutgoingX(0, count);
            owner.Op(Swap, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                count - 1
            );
            EmitRangeTrim(count - 1, 2);
            owner.EmitConstant(target, 0);
            at = EmitBranchCall(insert, at);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            owner.EmitConstant(context, 0);
            EmitBranchCall(store, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            EmitColumnMatchFailure(
                failed,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
