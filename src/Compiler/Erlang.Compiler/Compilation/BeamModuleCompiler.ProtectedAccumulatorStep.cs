using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Prove the type at this invocation, not at arbitrary entries into the
        // worker. Every back edge preserves the proper list and every normal
        // return carries it in the selected component of a pair.
        private bool ReturnsListAccumulator(Expr.Call start, int argument, int field)
        {
            if (!HasOrdinaryClosedTryTarget(start) || !IsNilExpression(start.Arguments[argument])
                || !localFunctions.TryGetValue((start.Function, start.Arguments.Count), out var target))
                return false;

            bool returns = false;
            foreach (var row in target.Clauses)
            {
                if (row.Patterns[argument] is not Erlang.Pattern.Variable acc || IsWildcard(acc) || !Visit(row.Body, acc))
                    return false;
            }

            return returns;

            bool Visit(Expr expression, Erlang.Pattern.Variable input)
            {
                switch (expression)
                {
                    case Expr.Block block:
                        return Visit(block.Body, input);
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        return Visit(sequence.Items[^1], input);
                    case Expr.Case choice:
                        return choice.Clauses.All(c => Visit(c.Body, input));
                    case Expr.If conditional:
                        return conditional.Clauses.All(c => Visit(c.Body, input));
                    case Expr.Tuple { Items.Count: 2 } tuple:
                        returns = true;

                        return IsAccumulator(tuple.Items[field], input);
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        return call.Function == target.Name && call.Arguments.Count == target.Arity
                            && IsAccumulator(call.Arguments[argument], input);
                    default:
                        return false;
                }
            }

            static bool IsAccumulator(Expr expression, Erlang.Pattern.Variable input)
            {
                while (expression is Expr.List { Tail: { } rest })
                    expression = rest;

                return expression is Expr.Variable current && current.Name == input.Name
                    || expression is Expr.List { Tail: null } or Expr.Literal { Value: Nil };
            }
        }

        private bool TryEmitProtectedAccumulatorStep(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal terminal, Erlang.Pattern.Variable resource,
                        Erlang.Pattern.Variable index, Erlang.Pattern.Variable collected], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call close } confirmed,
                            Expr.Call
                            {
                                Arguments: [Expr.List
                                {
                                    Items: [Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable position] }],
                                    Tail: Expr.Variable rest
                                }]
                            } finish]
                        }
                },
                {
                    Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable state,
                            Erlang.Pattern.Variable current, Erlang.Pattern.Variable acc],
                    Guard: var guard, Body: Expr.Try
                    {
                        After: null, Body: var body,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable next, var empty] }], Body: Expr.Call skip },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable advanced, Erlang.Pattern.Variable items] }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable context, Expr.Variable cursor,
                                        Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable prefix, Right: Expr.Variable suffix } append]
                            } more
                        }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom reason }, Erlang.Pattern.Variable cause]
                                    }, var stack]
                                }],
                                Body: Expr.Call
                                {
                                    Function: AutoImportNames.Throw, Arguments: [Expr.Tuple
                                    {
                                        Items: [Expr.Literal error, Expr.Variable source, Expr.Variable value]
                                    }]
                                } thrown
                            }]
                    }
                }]
                || !DistinctBindings(resource, index, collected) || !MatchesVariables(close.Arguments, resource)
                || index.Name != position.Name || rest.Name != collected.Name || !IsUnaryEntryTest(guard, AutoImportNames.IsList, data)
                || !DistinctBindings(
                    data,
                    state,
                    current,
                    acc,
                    next
                ) || !DistinctBindings(
                    data,
                    state,
                    current,
                    acc,
                    advanced,
                    items
                )
                || !DistinctBindings(
                    data,
                    state,
                    current,
                    acc,
                    cause
                ) || !IsEmptyListPattern(empty)
                || !MatchesVariables(
                    skip.Arguments,
                    state,
                    next,
                    acc
                ) || context.Name != state.Name || cursor.Name != advanced.Name
                || prefix.Name != items.Name || suffix.Name != acc.Name || !IsWildcard(stack) || !owner.ResolvesErlangBif(thrown)
                || kind.Name is not (ErlangExceptionClasses.Throw or ErlangExceptionClasses.Error or ErlangExceptionClasses.Exit)
                || source.Name != current.Name || value.Name != cause.Name || !new[] { close, finish, skip, more }.All(c => TryResolveOrdinaryCallTarget(c, out _)))
                return false;

            while (body is Expr.Block block)
                body = block.Body;

            if (body is not Expr.Call { Arguments: [Expr.Variable left, Expr.Variable right, Expr.Variable counter, _] } run
                || left.Name != state.Name || right.Name != data.Name || counter.Name != current.Name || !ReturnsListAccumulator(run, 3, 1))
                return false;

            var raise = ReadStackFreeThrow(thrown);
            int bad = Label();
            int step = Label();
            int caught = Label();
            int propagate = Label();
            int combine = Label();
            owner.Op(ExactEqualTest, LabelTag, step);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(terminal.Value);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            owner.MoveToX0(XRegisterTag, 1);
            var closed = EmitBranchCall(close, location);
            owner.Op(ExactEqualTest, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(marker.Value);
            owner.Operand(YRegisterTag, 1);
            EmitRecordCons(YRegisterTag, 0);
            EmitProtectedProjectionTail(finish, 2, closed);
            Mark(step);
            EmitProjectionTest(IsList, 0, failure);
            EmitFrameAllocation(4, 4);
            for (int i = 0; i < 3; i++)
                SaveOutgoingX(3 - i, i);

            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, caught);
            owner.EmitConstant(Nil.Value, 3);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(run, location);
            owner.Op(TryEnd, YRegisterTag, 3);
            SaveRequestField(0, 0, 3);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(IsNil, LabelTag, combine);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(2, 0);
            EmitProtectedProjectionTail(skip, 4, at);
            Mark(combine);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(2, 2);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            owner.Op(ExternalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(more, 2, at);
            EmitMatchedExceptionClass(
                caught,
                3,
                kind,
                propagate
            );
            EmitDetailRecordTest(
                1,
                2,
                reason,
                propagate
            );
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, raise is null ? 0 : 1);
            owner.LiteralOperand(error.Value);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            if (raise is not null)
            {
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            }

            EmitProtectedProjectionTail(raise ?? thrown, 4, location);
            EmitUncaughtException(propagate);
            EmitBinaryDetailBadMatch(bad, confirmed, close);

            return true;
        }
    }
}
