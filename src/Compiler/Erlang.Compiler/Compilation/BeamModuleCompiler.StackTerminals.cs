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

        // A single decision column can contain shifts, identity transfers,
        // constant pushes and checked reductions. Plan all rows before emitting
        // the selector. Unknown spines keep the general failure-aware lowering.
        private bool TryEmitMixedStackTable(FunctionDefinition function)
        {
            if (function.Arity != ReductionArgumentCount || function.Clauses.Count < 3
                || recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Clauses[^1].Patterns[1] is not Erlang.Pattern.Variable)
            {
                return false;
            }

            var signature = (function.Name, function.Arity);
            var facts = owner.layoutProbeSource ?? owner;
            if (!facts.HasNonemptyListEntryFact(signature, 2) || !facts.HasNonemptyListEntryFact(signature, 3))
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            bool hasReduction = false;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns[1] is not Erlang.Pattern.Literal { Value: Atom key }
                    || Read(row, key) is not { } emit || !rows.TryAdd(key, emit))
                {
                    return false;
                }
            }

            if (!hasReduction || Read(function.Clauses[^1], null) is not { } fallback)
            {
                return false;
            }

            var labels = rows.Keys.Reverse().ToDictionary(atom => atom, _ => Label());
            int other = Label();
            owner.EmitMembershipSelect(1, other, rows.Keys.Select(atom => ((Term)atom, labels[atom])));
            foreach (var (atom, emit) in rows.Reverse())
            {
                Mark(labels[atom]);
                emit();
            }

            Mark(other);
            fallback();

            return true;

            Action? Read(Clause row, Atom? key)
            {
                if (row.Guard is not null)
                {
                    return null;
                }

                if (ReadStackReduction(row) is { Values.Length: 1 } plan
                    && PlanStackAction(plan, true, true) is { } reduce)
                {
                    hasReduction = true;

                    return () => reduce(0);
                }

                if (ReadStackPush(row) is { } push)
                {
                    hasReduction = true;

                    return push;
                }

                if (row.Body is not Expr.Call { Arguments.Count: ReductionArgumentCount } call
                    || !HasOrdinaryClosedTryTarget(call))
                {
                    return null;
                }

                if (key is not null && ForwardsOtherColumns(row, 1, call)
                    && call.Arguments[1] is Expr.Literal { Value: Integer state })
                {
                    return () =>
                    {
                        owner.EmitConstant(state, 1);
                        EmitPreparedTail(call, location);
                    };
                }

                if (row.Patterns[2] is not Erlang.Pattern.Variable cursor
                    || call.Arguments[0] is not Expr.Call head || !IsUnaryBif(head, AutoImportNames.Hd, cursor)
                    || !IndependentVariables(row.Patterns.Where((_, i) => i != 1))
                    || !MatchesVariables(call.Arguments.Skip(2).ToArray(), row.Patterns.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray())
                    || !ForwardsStackKey(row, call.Arguments[1]))
                {
                    return null;
                }

                hasReduction = true;

                return () =>
                {
                    EmitStackHead(
                        head,
                        2,
                        true,
                        false
                    );
                    if (key is not null)
                    {
                        owner.EmitConstant(key, 1);
                    }

                    EmitPreparedTail(call, location);
                };
            }
        }

        private static bool ForwardsStackKey(Clause row, Expr value) => row.Patterns[1] switch
        {
            Erlang.Pattern.Variable column => value is Expr.Variable name && name.Name == column.Name
                && !IsWildcard(column) && IndependentVariables(row.Patterns),
            Erlang.Pattern.Literal { Value: Atom key } => value is Expr.Literal literal && key.Equals(literal.Value),
            _ => false
        };

        private bool TryEmitStackPush(FunctionDefinition function)
        {
            if (function.Arity != ReductionArgumentCount || function.Clauses[^1].Patterns[1] is not Erlang.Pattern.Variable
                || ReadStackPush(function.Clauses[^1]) is not { } push
                || ReadForwardedShiftPrefix(function) is not { } prefix)
            {
                return false;
            }

            prefix();
            push();

            return true;
        }

        private Action? ReadStackPush(Clause row)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable incoming, _, Erlang.Pattern.Variable states, Erlang.Pattern.Variable values,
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
                            Arguments: [var state, var tag, Expr.List { Items: [var saved], Tail: Expr.Variable cursor },
                        Expr.Variable current, Expr.Variable a, Expr.Variable b, Expr.Variable c]
                        } call
                ]
                    }
                }
                || !IndependentVariables(row.Patterns.Where((_, index) => index != 1)) || IsWildcard(fresh) || row.Patterns.OfType<Erlang.Pattern.Variable>().Any(x => x.Name == fresh.Name)
                || !ForwardsStackKey(row, tag) || cursor.Name != states.Name || stack.Name != values.Name || fresh.Name != current.Name
                || token.Name != a.Name || b.Name != stream.Name || c.Name != context.Name
                || !HasOrdinaryClosedTryTarget(call) || !TryFoldSourceConstant(body, out var constant)
                || !TryFoldSourceConstant(saved, out var prior))
            {
                return null;
            }

            // The outgoing state can be the unchanged caller argument. Both
            // stack pushes have disjoint destinations, leaving X0 available.
            Term? next = null;
            if (state is Expr.Variable forwarded)
            {
                if (IsWildcard(incoming) || forwarded.Name != incoming.Name)
                {
                    return null;
                }
            }
            else if (TryFoldSourceConstant(state, out var literal))
            {
                next = literal;
            }
            else
            {
                return null;
            }

            return () =>
            {
                EmitOwnedRecordHeap(ConsHeapWords * 2, call.Arguments.Count);
                Push(3, constant);
                Push(2, prior);
                if (row.Patterns[1] is Erlang.Pattern.Literal key)
                {
                    owner.EmitConstant(key.Value, 1);
                }

                if (next is not null)
                {
                    owner.EmitConstant(next, 0);
                }

                EmitPreparedTail(call, location);
            };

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
