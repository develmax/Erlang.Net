using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProductScope(
            HashSet<string> Bound,
            string Carrier,
            string Record,
            int Width,
            string? Anchor = null,
            string? Selector = null
        );

        private sealed record ProductExit(
            Atom Key,
            Expr.Call Operation,
            Term[] Prefix,
            int? Field,
            Expr.Call? Effect,
            Expr.Binary? Guard,
            Term? Argument,
            Expr.Call[] Actions,
            Term? Suffix
        );

        private bool IsProductOperation(Expr.Call call) =>
            TryResolveOrdinaryCallTarget(call, out var module) && module == call.Module;

        private static Term[]? ReadProductConstants(IEnumerable<Expr> items)
        {
            var result = new List<Term>();
            foreach (var item in items)
            {
                if (!TryFoldSourceConstant(item, out var constant))
                {
                    return null;
                }
                result.Add(constant);
            }

            return result.ToArray();
        }

        private ProductExit? ReadProductExit(
            ProductScope scope,
            Erlang.Pattern pattern,
            Expr? guard,
            IReadOnlyList<Expr> body
        )
        {
            if (pattern is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom key }, var subject,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }]
                }
                || body is not [.., Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call operation },
                    Expr.Tuple result] || !IsProductOperation(operation))
            {
                return null;
            }

            var bound = new HashSet<string>(scope.Bound);
            if (!BindOnce(
                bound,
                first,
                second,
                value
            ))
            {
                return null;
            }

            bool ReadSubject(Erlang.Pattern.Variable input) => scope.Anchor is null
                ? BindOnce(bound, input) : input.Name == scope.Anchor;

            if (operation.Arguments is [
                    Expr.Variable a, Expr.Variable b, Expr.Variable actor, var extra, Expr.Variable last]
                && a.Name == first.Name && b.Name == second.Name && last.Name == scope.Carrier
                && guard is null && body.Count == 2 && subject is Erlang.Pattern.Variable identity
                && actor.Name == identity.Name && ReadSubject(identity)
                && result.Items is [.., Expr.Variable returned, Expr.List { Tail: null, Items: var actions }]
                && returned.Name == value.Name && result.Items.Count >= 3
                && ReadProductConstants(result.Items.SkipLast(2)) is { } prefix
                && actions.Count >= 2 && actions[0] is Expr.Call)
            {
                Term? constant = null;
                if (scope.Selector is null ? !TryFoldSourceConstant(extra, out constant)
                    : extra is not Expr.Variable source || source.Name != scope.Selector)
                {
                    return null;
                }

                var calls = actions.TakeWhile(action => action is Expr.Call).Cast<Expr.Call>().ToArray();
                if (calls.Length > 2 || calls.Any(call => !IsProductOperation(call)
                    || call.Arguments is not [Expr.Variable input] || input.Name != value.Name)
                    || ReadProductConstants(actions.Skip(calls.Length)) is not { } tail)
                {
                    return null;
                }

                return new(
                    key,
                    operation,
                    prefix,
                    null,
                    null,
                    null,
                    constant,
                    calls,
                    Cons.From(tail)
                );
            }

            if (operation.Arguments is not [Expr.Variable argument,
                    Expr.RecordUpdate { Value: Expr.Variable carrier, Fields: [{ Value: Expr.Variable field } change] } update]
                || argument.Name != first.Name || field.Name != second.Name || carrier.Name != scope.Carrier
                || update.Name != scope.Record || update.Arity != scope.Width || change.Index <= 0 || change.Index >= scope.Width
                || result.Items is not [.., Expr.Variable output] || output.Name != value.Name || result.Items.Count < 2
                || ReadProductConstants(result.Items.SkipLast(1)) is not { } tag)
            {
                return null;
            }

            if (body.Count == 2 && guard is null && (IsEffectWildcard(subject)
                || subject is Erlang.Pattern.Variable ignored && BindOnce(bound, ignored)))
            {
                return new(
                    key,
                    operation,
                    tag,
                    change.Index,
                    null,
                    null,
                    null,
                    [],
                    null
                );
            }

            if (body is not [Expr.Call { Arguments: [Expr.Variable left, Expr.Variable right, Expr.Variable state] } effect, _, _]
                || subject is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable id, Erlang.Pattern.Variable reason] }
                || !ReadSubject(id) || !BindOnce(bound, reason) || left.Name != id.Name || right.Name != reason.Name
                || state.Name != scope.Carrier || !IsProductOperation(effect)
                || guard is not null && (guard is not Expr.Binary
                {
                    Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                    Left: Expr.Variable tested,
                    Right: Expr.Literal
                } || tested.Name != scope.Selector))
            {
                return null;
            }

            return new(
                key,
                operation,
                tag,
                change.Index,
                effect,
                guard as Expr.Binary,
                null,
                [],
                null
            );
        }

        private Action<BeamSourceLocation, List<Action>>? PlanProductCases(ProductScope scope, Expr.Case decision)
        {
            var rows = new List<ProductExit>();
            foreach (var clause in decision.Clauses)
            {
                if (clause.Patterns is not [var pattern] || clause.Body is not Expr.Sequence sequence
                    || ReadProductExit(
                        scope,
                        pattern,
                        clause.Guard,
                        sequence.Items
                    ) is not { } row)
                {
                    return null;
                }
                rows.Add(row);
            }

            var groups = rows.GroupBy(row => row.Key).OrderBy(group => group.Key, AtomDispatchOrder).ToArray();
            if (groups.Length < 2 || groups.Any(group => group.Last().Guard is not null
                || group.SkipLast(1).Any(row => row.Guard is null || group.Last().Effect is null)))
            {
                return null;
            }

            return (previous, failures) =>
            {
                int bad = Label();
                bool saved = scope.Anchor is null;
                bool share = saved || rows.Any(row => row.Effect is not null);
                int pair = share ? 3 : 2;
                EmitTupleArityGuard(0, 3, bad);
                owner.EmitTuplePart(0, 0, 1);
                if (share)
                {
                    owner.EmitTuplePart(0, 1, 2);
                }
                if (saved)
                {
                    EmitSavedTupleField(
                        XRegisterTag,
                        0,
                        2,
                        0
                    );
                }
                else
                {
                    owner.EmitTuplePart(0, 2, pair);
                }
                var choices = groups.Select(group => (group.Key, Target: Label(), Rows: group.ToArray())).ToArray();
                EmitAtomMatrixSelection(1, bad, choices.Select(choice => (choice.Key, choice.Target)));
                foreach (var choice in choices.Reverse())
                {
                    Mark(choice.Target);
                    var exit = choice.Rows[0];
                    if (exit.Effect is not null)
                    {
                        EmitTupleArityGuard(2, 2, bad);
                    }
                    if (saved)
                    {
                        owner.Op(IsTuple, LabelTag, bad);
                        owner.Operand(YRegisterTag, 0);
                        owner.Op(TestArity, LabelTag, bad);
                        owner.Operand(YRegisterTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, 2);
                    }
                    else
                    {
                        EmitTupleArityGuard(pair, 2, bad);
                        if (exit.Effect is not null || exit.Field is null)
                        {
                            if (!share || exit.Effect is not null)
                            {
                                owner.EmitTuplePart(share ? 2 : 0, share ? 0 : 1, 1);
                            }
                            owner.Op(ExactEqualTest, LabelTag, bad);
                            owner.Operand(XRegisterTag, share && exit.Effect is null ? 2 : 1);
                            owner.Operand(YRegisterTag, 3);
                        }
                    }

                    if (exit.Field is null)
                    {
                        owner.EmitTuplePart(
                            saved ? 0 : pair,
                            0,
                            0,
                            saved ? YRegisterTag : XRegisterTag
                        );
                        owner.EmitTuplePart(
                            saved ? 0 : pair,
                            1,
                            1,
                            saved ? YRegisterTag : XRegisterTag
                        );
                        if (saved)
                        {
                            ReloadOutgoingY(1, 4);
                            owner.EmitConstant(exit.Argument!, 3);
                            EmitFrameInitialization(0, 2);
                        }
                        else
                        {
                            ReloadOutgoingY(0, 3);
                            ReloadOutgoingY(2, 4);
                            ReloadOutgoingY(3, 2);
                            owner.EmitSlotKills([3]);
                            EmitRangeTrim(3, 2);
                        }
                        EmitProductActions(exit, previous);
                        continue;
                    }

                    if (!saved && exit.Effect is not null)
                    {
                        EmitSavedTupleField(
                            XRegisterTag,
                            pair,
                            0,
                            4
                        );
                        EmitSavedTupleField(
                            XRegisterTag,
                            pair,
                            1,
                            1
                        );
                        owner.EmitTuplePart(2, 1, 0);
                    }
                    foreach (var arm in choice.Rows)
                    {
                        int next = 0;
                        if (arm.Guard is { Right: Expr.Literal operand } guard)
                        {
                            next = Label();
                            owner.Op(guard.Operator == ErlangOperators.NumericEqual ? NumericEqualTest : ExactEqualTest, LabelTag, next);
                            owner.Operand(YRegisterTag, 0);
                            owner.LiteralOperand(operand.Value);
                        }
                        EmitProductUpdate(
                            scope,
                            arm,
                            pair,
                            previous
                        );
                        if (next != 0)
                        {
                            Mark(next);
                        }
                    }
                }
                failures.Add(() => EmitBooleanCaseFailure(bad, CaseSourceLocation(decision)));
            };
        }

        private void EmitProductUpdate(
            ProductScope scope,
            ProductExit arm,
            int pair,
            BeamSourceLocation previous
        )
        {
            bool saved = scope.Anchor is null;
            int frame = saved ? 2 : 5;
            int slot = saved ? 1 : 2;
            if (arm.Effect is { } effect)
            {
                if (saved)
                {
                    owner.EmitTuplePart(2, 0, 0);
                    owner.EmitTuplePart(2, 1, 1);
                    ReloadOutgoingY(1, 2);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(2, 2);
                    ReloadOutgoingY(3, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        1,
                        YRegisterTag,
                        3
                    );
                    EmitRangeTrim(2, 3);
                    frame = 3;
                    slot = 0;
                }
                previous = EmitBranchCall(effect, previous);
            }

            bool split = !saved && arm.Effect is not null;
            EmitOwnedRecordHeap(scope.Width + 1, saved || split ? 0 : pair + 1);
            if (!split)
            {
                owner.EmitTuplePart(
                    saved ? 0 : pair,
                    1,
                    0,
                    saved ? YRegisterTag : XRegisterTag
                );
            }
            EmitOwnedRecordUpdate(
                scope.Width,
                YRegisterTag,
                slot,
                1,
                [(arm.Field!.Value, split ? YRegisterTag : XRegisterTag, split ? 1 : 0, null)],
                forceCopy: scope.Width >= RecordUpdateArityLimit
            );
            if (split)
            {
                ReloadOutgoingY(2, 0);
            }
            else
            {
                owner.EmitTuplePart(
                    saved ? 0 : pair,
                    0,
                    0,
                    saved ? YRegisterTag : XRegisterTag
                );
            }
            EmitRangeTrim(frame, 0);
            EmitBranchCall(arm.Operation, previous);
            EmitOwnedRecordHeap(arm.Prefix.Length + 2, 1);
            owner.EmitTupleHeader(XRegisterTag, arm.Prefix.Length + 1);
            foreach (var literal in arm.Prefix)
            {
                owner.LiteralOperand(literal);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();
        }

        private void EmitProductActions(ProductExit exit, BeamSourceLocation previous)
        {
            var at = EmitBranchCall(exit.Operation, previous);
            SaveOutgoingX(0, 1);
            at = EmitBranchCall(exit.Actions[0], at);
            if (exit.Actions.Length > 1)
            {
                SaveOutgoingX(0, 0);
                ReloadOutgoingY(1, 0);
                EmitBranchCall(exit.Actions[1], at);
            }

            EmitOwnedRecordHeap(exit.Prefix.Length + 3 + exit.Actions.Length * 2, 1);
            owner.instructions.WriteByte(PutList);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(exit.Suffix!);
            owner.Operand(XRegisterTag, 0);
            if (exit.Actions.Length > 1)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            }
            owner.EmitTupleHeader(XRegisterTag, exit.Prefix.Length + 2);
            foreach (var literal in exit.Prefix)
            {
                owner.LiteralOperand(literal);
            }
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
        }
    }
}
