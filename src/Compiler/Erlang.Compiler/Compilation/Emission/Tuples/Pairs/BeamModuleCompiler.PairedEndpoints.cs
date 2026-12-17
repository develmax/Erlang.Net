using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitClampedDifference(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable from, Erlang.Pattern.Variable end, Erlang.Pattern.Variable step],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual, Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Plus,
                            Left: Expr.Variable position, Right: Expr.Variable increment
                        }, Right: Expr.Variable bound
                    }, Body: Expr.Variable accepted
                },
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable last, Erlang.Pattern.Variable unused], Guard: null,
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Minus,
                            Left: Expr.Variable limit, Right: Expr.Variable start
                        } subtract, Right: Expr.Literal { Value: Integer offset }
                    } add
                }]
                || !DistinctBindings(from, end, step) || !DistinctBindings(first, last) || !IndependentVariables([unused], first, last)
                || from.Name != position.Name || step.Name != increment.Name || end.Name != bound.Name || step.Name != accepted.Name
                || first.Name != start.Name || last.Name != limit.Name
                || ReadClosedArgumentFact(function, 2, e => TryFoldSourceConstant(e, out var literal) ? literal as Integer : null) is not { } size)
                return false;

            int remainder = Label();
            EmitCheckedArithmetic(ErlangOperators.Plus, 3, remainder);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(size);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsGreaterOrEqual, LabelTag, remainder);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(3, NumberTypeBits);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(remainder);
            var at = location;
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Minus, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Plus, 1);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitSequentialPairCalls(
            int left,
            int right,
            Expr.Call first,
            Expr.Call second
        )
        {
            EmitFrameAllocation(Math.Max(left, right) + 1, 1);
            SaveOutgoingX(right, 0);
            if (left != 0)
                owner.MoveToX0(XRegisterTag, left);

            var at = EmitBranchCall(first, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(second, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);
        }

        private bool TryEmitTransposedListFold(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Tuple { Items: [Expr.Call first, Expr.Call second] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal token], Tail: Erlang.Pattern.Variable input },
                        Erlang.Pattern.Variable c, Erlang.Pattern.Variable d], Body: Expr.Call transpose
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable current, Erlang.Pattern.Variable other], Body: Expr.Call
                        {
                            Arguments: [
                            Expr.Variable rest, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable items }, Expr.Variable retained]
                        } append
                }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(a, b) || !DistinctBindings(input, c, d) || !DistinctBindings(
                    head,
                    tail,
                    current,
                    other
                )
                || !MatchesVariables(first.Arguments, b) || !MatchesVariables(second.Arguments, a) || !MatchesVariables(
                    transpose.Arguments,
                    input,
                    d,
                    c
                )
                || rest.Name != tail.Name || item.Name != head.Name || items.Name != current.Name || retained.Name != other.Name
                || !new[] { first, second, transpose, append }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int cons = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, cons);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(token.Value);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedTail(transpose, location);
            Mark(cons);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            owner.Op(PutList, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(append, location);
            Mark(done);
            EmitProjectionTest(IsNil, 0, failure);
            EmitSequentialPairCalls(
                2,
                1,
                first,
                second
            );

            return true;
        }

        private bool HasIncomingReversedPairs(FunctionDefinition function)
        {
            return HasOnlyLocalCalls(
                function,
                1,
                (_, call) =>
            {
                if (call.Arguments is not [Expr.Call { Module: null, DynamicRemote: false } input]
                    || !localFunctions.TryGetValue((input.Function, input.Arguments.Count), out var target)
                    || owner.IsDeclaredNative((target.Name, target.Arity)))
                    return false;

                bool sawPair = false;
                foreach (var row in target.Clauses)
                {
                    if (row.Body is Expr.Call { Module: null, DynamicRemote: false } recur
                        && recur.Function == target.Name && recur.Arguments.Count == target.Arity)
                        continue;

                    if (row.Body is not Expr.Tuple { Items.Count: 2 } pair
                        || pair.Items.Any(value => value is not Expr.Call
                        {
                            Module: ListModuleNames.Module,
                            Function: ListModuleNames.Reverse, DynamicRemote: false, Arguments.Count: 1
                        }))
                        return false;

                    sawPair = true;
                }

                return sawPair;
            }
            );
        }

        private bool TryEmitPairEndpointChoice(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var nil, Erlang.Pattern.Variable right] }],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom rightTag }, Expr.Binary
                        {
                            Operator: ErlangOperators.Multiply,
                            Left: var coefficient, Right: Expr.Call negative
                        } multiply]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, var empty] }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom leftTag }, Expr.Call positive] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable start, Erlang.Pattern.Variable finish] }],
                    Body: Expr.Tuple { Items: [Expr.Call first, Expr.Call second] }
                }]
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(empty) || IsWildcard(right) || IsWildcard(left) || !DistinctBindings(start, finish)
                || !IsUnaryBif(negative, AutoImportNames.ListToInteger, right) || !TryFoldSourceConstant(coefficient, out var scale) || scale is not Integer
                || !MatchesVariables(positive.Arguments, left) || !MatchesVariables(first.Arguments, start) || !MatchesVariables(second.Arguments, finish)
                || !new[] { negative, positive, first, second }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !HasIncomingReversedPairs(function))
                return false;

            int leftPresent = Label();
            int complete = Label();
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            OneEndpoint(
                1,
                leftPresent,
                negative,
                rightTag,
                true
            );
            Mark(leftPresent);
            OneEndpoint(
                0,
                complete,
                positive,
                leftTag,
                false
            );
            Mark(complete);
            EmitSequentialPairCalls(
                1,
                0,
                first,
                second
            );

            return true;

            void OneEndpoint(
                int emptySide,
                int alternative,
                Expr.Call convert,
                Atom tag,
                bool scaled
            )
            {
                owner.Op(IsNil, LabelTag, alternative);
                owner.EmitTypedRegister(emptySide, ProperListTypeBits);
                EmitFrameAllocation(2 - emptySide, 0);
                if (emptySide == 0)
                    owner.MoveToX0(XRegisterTag, 1);

                var at = EmitBranchCall(convert, location);
                if (scaled)
                {
                    owner.EmitArithmeticLine(multiply.SourceLine, ref at);
                    EmitCheckedArithmetic(ErlangOperators.Multiply, 1);
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                    owner.LiteralOperand(scale);
                    owner.Operand(XRegisterTag, 0);
                }

                EmitOwnedRecordHeap(3, 1);
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
                owner.EmitFrameReturn(0);
            }
        }
    }
}
