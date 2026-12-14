using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitStackFinish(FunctionDefinition function)
        {
            if (function.Arity != ReductionArgumentCount || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.Literal { Value: Atom key }, _, Erlang.Pattern.Variable stack, _, _, _],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Call head] }
                } yes,
                { Guard: null, Patterns: [_, _, _, _, Erlang.Pattern.Variable input, _, _], Body: Expr.Call tail } no]
                || !IndependentVariables(yes.Patterns.Where((_, i) => i != 1 && i != 3), stack)
                || !HasUnconditionalParameters(no)
                || !MatchesVariables(tail.Arguments, input) || !HasOrdinaryClosedTryTarget(tail)
                || !IsUnaryBif(head, AutoImportNames.Hd, stack) || !(owner.layoutProbeSource ?? owner).HasNonemptyListEntryFact((function.Name, function.Arity), 3))
            {
                return false;
            }

            int miss = Label();
            owner.EmitAtomTest(1, key.Name, miss);
            EmitOwnedRecordHeap(3, 4);
            EmitStackHead(
                head,
                3,
                true,
                false
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(miss);
            owner.MoveToX0(XRegisterTag, 4);
            EmitPreparedTail(tail, location);

            return true;
        }

        private bool TryEmitStackPush(FunctionDefinition function)
        {
            if (function.Arity != ReductionArgumentCount || function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable incoming, Erlang.Pattern.Variable category, Erlang.Pattern.Variable states, Erlang.Pattern.Variable values,
                    Erlang.Pattern.Variable token, Erlang.Pattern.Variable stream, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable fresh, Value: Expr.List
                            {
                                Items: [Expr.Block { Body: var body }], Tail: Expr.Variable stack
                            }
                        },
                    Expr.Call
                        {
                            Arguments: [var state, Expr.Variable tag, Expr.List { Items: [var saved], Tail: Expr.Variable cursor },
                        Expr.Variable current, Expr.Variable a, Expr.Variable b, Expr.Variable c]
                        } call
                ]
                    }
                } row
                || !HasUnconditionalParameters(row) || IsWildcard(fresh) || row.Patterns.OfType<Erlang.Pattern.Variable>().Any(x => x.Name == fresh.Name)
                || tag.Name != category.Name || cursor.Name != states.Name || stack.Name != values.Name || fresh.Name != current.Name
                || token.Name != a.Name || b.Name != stream.Name || c.Name != context.Name
                || !HasOrdinaryClosedTryTarget(call) || !TryFoldSourceConstant(body, out var constant)
                || !TryFoldSourceConstant(saved, out var prior)
                || ReadForwardedShiftPrefix(function) is not { } prefix)
            {
                return false;
            }

            // The outgoing state can be the unchanged caller argument. Both
            // stack pushes have disjoint destinations, leaving X0 available.
            Term? next = null;
            if (state is Expr.Variable forwarded)
            {
                if (IsWildcard(incoming) || forwarded.Name != incoming.Name)
                {
                    return false;
                }
            }
            else if (TryFoldSourceConstant(state, out var literal))
            {
                next = literal;
            }
            else
            {
                return false;
            }

            prefix();
            EmitOwnedRecordHeap(ConsHeapWords * 2, function.Arity);
            Push(3, constant);
            Push(2, prior);
            if (next is not null)
            {
                owner.EmitConstant(next, 0);
            }

            EmitPreparedTail(call, location);

            return true;

            void Push(int slot, Term value)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(value);
                owner.Operand(XRegisterTag, slot);
                owner.Operand(XRegisterTag, slot);
            }
        }
    }
}
