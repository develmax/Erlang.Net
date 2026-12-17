using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasKnownArgumentBinding(
            FunctionDefinition caller,
            Expr.Call call,
            int argument,
            Func<Expr, bool> proof
        )
        {
            var actual = call.Arguments[argument];
            if (proof(actual))
            {
                return true;
            }

            return actual is Expr.Variable input && caller.Clauses.Any(row =>
                HasUnshadowedInvocation(row, call) && row.Body is Expr.Sequence sequence
                && sequence.Items.TakeWhile(item => !LocalFunctionEntries.Walk(item).Any(value => ReferenceEquals(call, value)))
                    .Any(item => item is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var source }
                        && input.Name == name.Name && proof(source)));
        }

        private bool HasGuardedArgument(
            FunctionDefinition caller,
            Expr.Call call,
            int argument,
            string test
        ) =>
            call.Arguments[argument] is Expr.Variable operand && caller.Clauses.Any(row =>
                row.Guard is { } guard && row.Patterns.OfType<Erlang.Pattern.Variable>().Any(input =>
                    !IsWildcard(input) && operand.Name == input.Name && ReadConjuncts(guard).Any(value => IsUnaryBif(value, test, input)))
                && HasUnshadowedInvocation(row, call));

        private bool TryEmitShiftedNaturalCons(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.IsInlineFailure
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer stop }], Body: var empty },
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable number], Body: Expr.List
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable original,
                            Right: Expr.Literal { Value: Integer mask }
                        } band],
                        Tail: Expr.Call
                        {
                            Arguments: [Expr.Binary
                            {
                                Operator: ErlangOperators.ShiftRight,
                                Left: Expr.Variable source, Right: Expr.Literal { Value: Integer amount }
                            } bsr]
                        } recur
                    }
                }]
                || !IsNilExpression(empty) || IsWildcard(number) || source.Name != number.Name || original.Name != number.Name
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || ReadConjuncts(guard) is not [var check, Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual,
                    Left: Expr.Variable value, Right: Expr.Literal { Value: Integer limit }
                }]
                || !IsUnaryBif(check, AutoImportNames.IsInteger, number) || value.Name != number.Name
                || limit.Value < long.MinValue || limit.Value > long.MaxValue
                || !HasOnlyLocalCalls(
                    function,
                    1,
                    (caller, site) => ReferenceEquals(site, recur)
                    || site.Arguments[0] is Expr.Literal { Value: Integer }
                    || HasGuardedArgument(
                        caller,
                        site,
                        0,
                        AutoImportNames.IsInteger
                    )
                ))
            {
                return false;
            }

            int more = Label();
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(stop);
            owner.EmitLiteralReturn(Nil.Value);
            Mark(more);
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(limit);
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var previous = location;
            Calculate(band, mask, YRegisterTag);
            Calculate(bsr, amount, XRegisterTag);
            EmitBranchCall(recur, previous);
            EmitOwnedRecordHeap(2, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);

            return true;

            void Calculate(Expr.Binary operation, Integer constant, int tag)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                EmitCheckedArithmetic(operation.Operator, 1);
                owner.EmitTypedRegister(0, IntegerTypeBits, (long)limit.Value);
                owner.LiteralOperand(constant);
                owner.Operand(tag, 0);
            }
        }

        private sealed record IndexedConsStep(
            Expr.Call Call,
            Expr.Binary Remaining,
            Expr.Binary Increment,
            Term Head
        );

        private IndexedConsStep? ReadIndexedConsStep(
            FunctionDefinition function,
            Clause row,
            bool consumed,
            bool done
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable count, var spine, Erlang.Pattern.Variable index],
                    Body: Expr.List { Items: [var value], Tail: Expr.Call { Arguments: [var left, var cursor, var right] } call }
                }
                || !DistinctBindings(count, index) || !TryFoldSourceConstant(value, out var item)
                || !HasOrdinaryClosedTryTarget(call) || call.Function != function.Name
                || ReadKeyedPairArithmetic(left, count) is not { } remaining
                || ReadKeyedPairArithmetic(right, index) is not { Operator: ErlangOperators.Plus } increment)
            {
                return null;
            }

            if (done)
            {
                if (!IsEmptyListPattern(spine) || !IsNilExpression(cursor))
                {
                    return null;
                }
            }
            else if (spine is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest }
                || !DistinctBindings(count, index, rest) || (consumed ? head.Name != index.Name || cursor is not Expr.Variable tail
                        || tail.Name != rest.Name
                    : !DistinctBindings(
                        count,
                        index,
                        rest,
                        head
                    ) || cursor is not Expr.List
                    {
                        Items: [Expr.Variable first],
                        Tail: Expr.Variable next
                    } || first.Name != head.Name || next.Name != rest.Name))
            {
                return null;
            }

            return new(
                call,
                remaining,
                increment,
                item
            );
        }

        private bool TryEmitIndexedConsSteps(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.IsInlineFailure
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal end, var nil, Erlang.Pattern.Variable], Body: var baseResult },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal same, var a, var b],
                    Body: Expr.Call { Arguments: [var reason] } reject
                }, var hit, var skip, var stop]
                || !end.Value.Equals(same.Value) || !IndependentVariables([a, b]) || !IsEmptyListPattern(nil)
                || !TryFoldSourceConstant(baseResult, out var empty) || !TryFoldSourceConstant(reason, out var invalid)
                || !TryResolveOrdinaryCallTarget(reject, out var module, allowControlTransfer: true)
                || ReadIndexedConsStep(
                    function,
                    hit,
                    true,
                    false
                ) is not { } taken
                || ReadIndexedConsStep(
                    function,
                    skip,
                    false,
                    false
                ) is not { } retained
                || ReadIndexedConsStep(
                    function,
                    stop,
                    false,
                    true
                ) is not { } exhausted
                || ReadIncrementSeeds(
                    function,
                    2,
                    taken.Call,
                    retained.Call,
                    exhausted.Call
                ) is not long minimum
                || !HasOnlyLocalCalls(
                    function,
                    3,
                    (caller, call) => ReferenceEquals(call, taken.Call)
                    || ReferenceEquals(call, retained.Call) || ReferenceEquals(call, exhausted.Call)
                    || HasKnownArgumentBinding(
                        caller,
                        call,
                        1,
                        expr => ProvesProperListReturn(expr, [], includeCons: true)
                    )
                ))
            {
                return false;
            }

            int error = Label();
            int advance = Label();
            int unchanged = Label();
            int noItems = Label();
            EmitColumnComparison(0, end.Value, advance);
            owner.Op(IsNil, LabelTag, error);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            owner.EmitLiteralReturn(empty);
            Mark(error);
            owner.EmitConstant(invalid, 0);
            EmitPreparedTail(reject with
            {
                Module = module
            }, location);
            Mark(advance);
            owner.EmitNonemptyList(1, noItems);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.EmitTypedRegister(2, IntegerTypeBits, minimum);
            owner.Operand(XRegisterTag, 3);
            EmitStep(
                taken,
                5,
                3,
                2
            );
            Mark(unchanged);
            EmitStep(
                retained,
                3,
                2,
                2
            );
            Mark(noItems);
            EmitStep(
                exhausted,
                3,
                2,
                1
            );

            return true;

            void EmitStep(
                IndexedConsStep step,
                int live,
                int counter,
                int destination
            )
            {
                var previous = owner.lastEmittedLine;
                owner.EmitArithmeticLine(step.Remaining.SourceLine, ref previous);
                EmitCheckedArithmetic(step.Remaining.Operator, live);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(((Expr.Literal)step.Remaining.Right).Value);
                owner.Operand(XRegisterTag, 0);
                EmitSeededIncrement(
                    step.Increment,
                    live,
                    XRegisterTag,
                    counter,
                    destination,
                    minimum
                );
                EmitFrameAllocation(ReferenceEquals(step, exhausted) ? 2 : live, 0);
                if (ReferenceEquals(step, taken))
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                }
                else if (ReferenceEquals(step, exhausted))
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.EmitConstant(Nil.Value, 1);
                }

                EmitBranchCall(step.Call, owner.lastEmittedLine);
                EmitOwnedRecordHeap(2, 1);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(step.Head);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }
        }
    }
}
