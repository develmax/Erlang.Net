using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DecoratedCall(
            Expr.Call Call,
            Expr.Binary Left,
            Term Prefix,
            Expr.Binary Right,
            Term Suffix
        );

        private DecoratedCall? ReadDecoratedCall(Expr expression, Erlang.Pattern.Variable variable)
        {
            if (expression is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: var before, Right: Expr.Binary
                    { Operator: ErlangOperators.Append, Left: Expr.Call call, Right: var after } inner
                } outer
                || !MatchesVariables(call.Arguments, variable) || !TryResolveOrdinaryCallTarget(call, out _)
                || !AttributeLiteral.TryNormalizeConstant(before, out var prefix)
                || !AttributeLiteral.TryNormalizeConstant(after, out var suffix))
            {
                return null;
            }

            return new(
                call,
                outer,
                prefix,
                inner,
                suffix
            );
        }

        private BeamSourceLocation EmitDecoratedCall(DecoratedCall plan, BeamSourceLocation previous)
        {
            var at = EmitBranchCall(plan.Call, previous);
            owner.EmitConstant(plan.Suffix, 1);
            owner.EmitArithmeticLine(plan.Right.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(plan.Prefix, 0);
            owner.EmitArithmeticLine(plan.Left.SourceLine, ref at);
            EmitAppend();

            return at;
        }

        private bool TryEmitDecoratedDelivery(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 3)
            {
                return false;
            }
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable target, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call { Arguments.Count: 0 } init },
                        Expr.Match { Pattern: Erlang.Pattern.Variable payload, Value: Expr.Call build },
                        Expr.Match { Pattern: Erlang.Pattern.Variable measure, Value: Expr.Call size },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable destination, Expr.List
                            {
                                Tail: null, Items: [
                            var prefix, Expr.Variable head, Expr.Variable body]
                            }]
                        } deliver]
                    }
                }]
                || !DistinctBindings(
                    target,
                    a,
                    b,
                    first,
                    payload,
                    measure
                )
                || !MatchesVariables(build.Arguments, a, b) || !MatchesVariables(size.Arguments, payload)
                || destination.Name != target.Name || head.Name != first.Name || body.Name != payload.Name
                || ReadDecoratedCall(prefix, measure) is not { } decoration
                || new[] { init, build, size, deliver }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            EmitBranchFrame(3, 0);
            var at = EmitBranchCall(init, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(build, at);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(size, at);
            at = EmitDecoratedCall(decoration, at);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            ReloadOutgoingY(2, 0);
            EmitBranchTail(deliver, 3, at);

            return true;
        }

        private sealed record DeliveryAction(
            Expr.Call Call,
            Term? Value,
            Expr.Call? Produce,
            Term? Parameter,
            DecoratedCall? Decoration
        );

        private DeliveryAction[]? ReadDeliveryRun(
            Expr body,
            Erlang.Pattern.Variable target,
            Erlang.Pattern.Variable? retained
        )
        {
            if (body is not Expr.Sequence { Items.Count: > 1 } sequence || IsWildcard(target))
            {
                return null;
            }

            bool pending = retained is not null;
            var actions = new List<DeliveryAction>();
            foreach (var step in sequence.Items)
            {
                if (step is not Expr.Call { Arguments: [Expr.Variable destination, var argument] } call
                    || destination.Name != target.Name || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return null;
                }

                if (AttributeLiteral.TryNormalizeConstant(argument, out var literal))
                {
                    actions.Add(new(
                        call,
                        literal,
                        null,
                        null,
                        null
                    ));
                }
                else if (argument is Expr.Call { Arguments.Count: <= 1 } producer && TryResolveOrdinaryCallTarget(producer, out _))
                {
                    Term? parameter = null;
                    if (producer.Arguments is [var input] && !AttributeLiteral.TryNormalizeConstant(input, out parameter))
                    {
                        return null;
                    }
                    actions.Add(new(
                        call,
                        null,
                        producer,
                        parameter,
                        null
                    ));
                }
                else if (pending && retained is not null && ReadDecoratedCall(argument, retained) is { } decoration)
                {
                    pending = false;
                    actions.Add(new(
                        call,
                        null,
                        null,
                        null,
                        decoration
                    ));
                }
                else
                {
                    return null;
                }
            }

            return pending || actions[0].Value is null ? null : actions.ToArray();
        }

        private void EmitDeliveryRun(DeliveryAction[] actions, bool projected)
        {
            int slot = projected ? 1 : 0;
            EmitFrameAllocation(projected ? 3 : 1, slot + 1);
            if (projected)
            {
                SaveOutgoingX(2, 0);
            }
            SaveOutgoingX(0, slot);
            var at = location;
            for (int i = 0; i < actions.Length; i++)
            {
                var action = actions[i];
                if (action.Value is { } literal)
                {
                    owner.EmitConstant(literal, 1);
                }
                else
                {
                    if (action.Decoration is { } decoration)
                    {
                        owner.EmitTuplePart(
                            0,
                            1,
                            0,
                            YRegisterTag
                        );
                        EmitRangeTrim(1, 1);
                        slot = 0;
                        at = EmitDecoratedCall(decoration, at);
                    }
                    else
                    {
                        if (action.Parameter is { } argument)
                        {
                            owner.EmitConstant(argument, 0);
                        }
                        at = EmitBranchCall(action.Produce!, at);
                    }
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                if (i > 0)
                {
                    ReloadOutgoingY(slot, 0);
                }
                if (i + 1 == actions.Length)
                {
                    EmitBranchTail(action.Call, slot + 1, at);
                }
                else
                {
                    at = EmitBranchCall(action.Call, at);
                }
            }
        }

        private bool TryEmitDeliveryAlternatives(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 3 || function.Clauses is not [
                    var start, var transition, var terminal, var absent,
                { Guard: null, Patterns: var parameters, Body: Expr.Call { Arguments: [Expr.Literal reason] } stop }]
                || !IndependentVariables(parameters) || !TryResolveOrdinaryCallTarget(stop, out _, allowControlTransfer: true)
                || ReadEnvelope(start) is not { Pattern.Items.Count: 2 } initial
                || !AttributeLiteral.TryNormalizeConstant(start.Body, out var constant)
                || ReadEnvelope(transition) is not
                {
                    Pattern.Items: [_, _, Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable input]
                    }]
                } update
                || !IndependentVariables(update.Extra, input) || IsWildcard(input)
                || transition.Body is not Expr.Tuple
                {
                    Items: [Expr.Literal outer, Expr.Tuple
                    {
                        Items: [
                    Expr.Literal inner, Expr.Binary
                        {
                            Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                            Left: Expr.Variable current, Right: Expr.Literal { Value: Integer delta }
                        } step]
                    }]
                }
                || current.Name != input.Name
                || ReadEnvelope(terminal) is not
                {
                    Pattern.Items: [_, _, Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable retained]
                    }]
                } chosen
                || !IndependentVariables(chosen.Extra, retained) || IsWildcard(retained)
                || ReadEnvelope(absent) is not { Pattern.Items: [_, _, Erlang.Pattern.Literal { Value: Atom missing }] } empty
                || tag.Name != marker.Name || empty.Key.Name != chosen.Key.Name || update.Key.Name == chosen.Key.Name
                || ReadDeliveryRun(terminal.Body, chosen.Target, retained) is not { } actions
                || ReadDeliveryRun(absent.Body, empty.Target, null) is not { } plain)
            {
                return false;
            }

            int triple = Label();
            bool first = CompareAtoms(chosen.Key, update.Key) > 0;
            int advance = first ? owner.nextLabel + 2 : owner.nextLabel;
            int finish = first ? owner.nextLabel : owner.nextLabel + 1;
            int scalar = finish + 1;
            int pair = owner.nextLabel + 3;
            int unsupported = pair + 1;
            owner.EmitTupleArityDispatch(unsupported, [(2, pair), (3, triple)], 2);
            Mark(triple);
            owner.EmitTuplePart(2, 0, 1);
            owner.EmitTuplePart(2, 2, 2);
            owner.EmitMembershipSelect(
                1,
                unsupported,
                first
                ? [((Term)update.Key, advance), ((Term)chosen.Key, finish)]
                : [((Term)chosen.Key, finish), ((Term)update.Key, advance)]
            );
            if (!first)
            {
                Advance();
            }
            Mark(Label());
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsTaggedTuple, LabelTag, unsupported);
            owner.EmitTypedRegister(2, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(marker);
            EmitDeliveryRun(actions, true);
            Mark(Label());
            owner.EmitAtomTest(2, missing.Name, unsupported);
            EmitDeliveryRun(plain, false);
            if (first)
            {
                Advance();
            }
            Mark(Label());
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitAtomTest(0, initial.Key.Name, unsupported);
            owner.EmitLiteralReturn(constant);
            Mark(Label());
            owner.EmitConstant(reason.Value, 0);
            EmitPreparedTail(stop, location);

            return true;

            void Advance()
            {
                Mark(Label());
                owner.EmitRecordTest(
                    unsupported,
                    XRegisterTag,
                    2,
                    tag,
                    2
                );
                owner.EmitTuplePart(2, 1, 0);
                EmitRegisterArithmetic(new([new(
                    step,
                    new(0),
                    new(-1, delta),
                    1,
                    0
                )], [], new HashSet<int>()), location);
                EmitOwnedRecordHeap(6, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(inner.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(outer.Value);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }

            static (Atom Key, Erlang.Pattern.Variable Target, Erlang.Pattern.Tuple Pattern, Erlang.Pattern[] Extra)? ReadEnvelope(Clause row)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Variable dest, var ignored, AliasPattern alias] }
                    || !TryReadPatternAlias(alias, out var binding, out var raw)
                    || raw is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var content, ..] } tuple
                    || !IndependentVariables([dest, ignored, binding, content]))
                {
                    return null;
                }

                return (key, dest, tuple, [dest, ignored, binding, content]);
            }
        }
    }
}
