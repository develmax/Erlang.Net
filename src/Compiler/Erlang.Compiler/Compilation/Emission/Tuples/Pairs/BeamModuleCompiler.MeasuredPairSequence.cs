using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A sequence of checked calls can leave the original result in X0
        // for failure and delay the payload read until its first consumer.
        // Start matching in X1 so a bad field still reports the whole pair.
        private bool TryEmitMeasuredPairSequence(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable options],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable key, Value: Expr.Call
                            { Arguments: [var keyName, Expr.Variable a, Expr.Call defaultValue] } lookup
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable context, Value: Expr.Call
                            { Arguments: [var contextName, Expr.Variable b, var initial] } next
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable config, Value: var literals },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom startTag }, Erlang.Pattern.Variable resource] },
                            Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable endpoint] },
                                var extra, Expr.Variable configArg, Expr.Variable contextArg
                            ]
                            } start
                        } acquire,
                        Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call prepare },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal accepted,
                            Value: Expr.Call action
                        } submitted,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom sizeTag },
                                BitPattern { Segments: [{ Value: Erlang.Pattern.Variable length, Specification: var field }] }
                            ]
                            },
                            Value: Expr.Call { Arguments: [Expr.Variable source, var unit, Expr.Variable firstContext] } measure
                        } measured,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom resultTag }, Erlang.Pattern.Variable value] },
                            Value: Expr.Call consume
                        } received,
                        Expr.Match { Pattern: Erlang.Pattern.Literal closed, Value: Expr.Call release } released,
                        ..] and var body
                    }
                }]
                || !DistinctBindings(
                    input,
                    options,
                    key,
                    context,
                    config,
                    resource,
                    data,
                    length,
                    value
                )
                || a.Name != options.Name || b.Name != options.Name || configArg.Name != config.Name
                || endpoint.Name != key.Name || contextArg.Name != context.Name
                || source.Name != resource.Name || firstContext.Name != context.Name
                || !MatchesVariables(action.Arguments, resource, data)
                || !MatchesVariables(
                    consume.Arguments,
                    resource,
                    length,
                    context
                )
                || !MatchesVariables(release.Arguments, resource)
                || !ReadUnsignedWidth(field, out int width)
                || ReadEntryCall(defaultValue, []) is not { } seed
                || !TryFoldSourceConstant(keyName, out var firstKey)
                || !TryFoldSourceConstant(contextName, out var secondKey)
                || !TryFoldSourceConstant(initial, out var fallback)
                || !TryFoldSourceConstant(literals, out var settings)
                || !TryFoldSourceConstant(extra, out var constant)
                || !TryFoldSourceConstant(unit, out var amount)
                || !BindActionCall(ref lookup) || !BindActionCall(ref next) || !BindActionCall(ref start)
                || !BindActionCall(ref action) || !BindActionCall(ref measure)
                || !BindActionCall(ref consume) || !BindActionCall(ref release))
            {
                return false;
            }

            Expr.Call tail;
            if (body.Count == 10 && body[9] is Expr.Call direct)
            {
                tail = direct;
            }
            else if (body.Count == 11 && body[9] is Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call finish }
                && body[10] is Expr.Variable returned && returned.Name == result.Name
                && DistinctBindings(
                    input,
                    options,
                    key,
                    context,
                    config,
                    resource,
                    data,
                    length,
                    value,
                    result
                ))
            {
                tail = finish;
            }
            else
            {
                return false;
            }

            if (!MatchesVariables(tail.Arguments, value) || !BindActionCall(ref tail))
            {
                return false;
            }

            var pipeline = new Stack<Expr.Call>();
            Expr operand = prepare;
            while (operand is Expr.Call { Arguments: [var inner] } unary)
            {
                if (!BindActionCall(ref unary))
                {
                    return false;
                }

                pipeline.Push(unary);
                operand = inner;
            }

            if (pipeline.Count == 0 || operand is not Expr.Variable argument || argument.Name != input.Name)
            {
                return false;
            }

            // Three overlapping intervals: pending argument, context and
            // result. The handle reuses the pending argument slot. The pair
            // carrying the length is consumed entirely in X registers.
            int badStart = Label();
            int badAction = Label();
            int badSize = Label();
            int badResult = Label();
            int badClose = Label();
            EmitFrameAllocation(2, 3);
            owner.EmitSlotKills([0]);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            EmitEntryCall(seed);
            var previous = CallLocation(defaultValue, location);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(firstKey, 0);
            previous = EmitBranchCall(lookup, previous);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(fallback, 2);
            owner.EmitConstant(secondKey, 0);
            previous = EmitBranchCall(next, previous);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(YRegisterTag, 1);
            SaveOutgoingX(0, 1);
            owner.EmitOrderedTailMoves([(3, 0), (0, 1)], [(2, settings), (1, constant)]);
            previous = EmitBranchCall(start, previous);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                badStart,
                XRegisterTag,
                0,
                startTag,
                2
            );
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([2]);
            foreach (var transform in pipeline)
            {
                previous = EmitBranchCall(transform, previous);
            }

            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitSlotKills([0]);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(action, previous);
            EmitColumnComparison(0, accepted.Value, badAction);
            owner.EmitOrderedTailMoves([], [(1, amount)], [(0, 2), (2, 1)]);
            previous = EmitBranchCall(measure, previous);
            owner.EmitRecordTest(
                badSize,
                XRegisterTag,
                0,
                sizeTag,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(StartBinaryMatch, LabelTag, badSize);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitBitMatchHeader(
                1,
                badSize,
                8,
                width,
                null
            );
            EmitBitSegment(
                field,
                width,
                2,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            owner.EmitSlotKills([1]);
            EmitRangeTrim(1, 2);
            ReloadOutgoingY(1, 0);
            previous = EmitBranchCall(consume, previous);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                badResult,
                XRegisterTag,
                0,
                resultTag,
                2
            );
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            previous = EmitBranchCall(release, previous);
            EmitColumnComparison(0, closed.Value, badClose);
            EmitSavedRecordField(0, 1, 0);
            EmitProtectedProjectionTail(tail, 1, previous);
            Mark(badClose);
            owner.Op(BadMatch, XRegisterTag, 0);
            EmitColumnMatchFailure(
                badResult,
                received,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                badSize,
                measured,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                badAction,
                submitted,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                badStart,
                acquire,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
