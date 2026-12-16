using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Convert strict comparisons only after an integer guard. The
        // predecessor's failed lower bound refines the next range's upper
        // bound. An upper-bound miss cannot enter any later, lower range.
        private bool TryEmitGuardedIntegerRanges(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: var type, Right: Expr.Binary { Operator: ErlangOperators.OrElse } choice
                    },
                    Body: Expr.Variable returned
                },
                { Patterns: [Erlang.Pattern.Variable fallback], Guard: null, Body: Expr.Call reject }]
                || IsWildcard(input) || input.Name != returned.Name
                || !IsUnaryBif(type, AutoImportNames.IsInteger, input)
                || ReadEntryCall(reject, [fallback.Name], allowControlTransfer: true) is not { } tail)
            {
                return false;
            }

            var ranges = new List<(long Low, long High)>();
            if (!ReadRanges(choice))
            {
                return false;
            }

            int failure = Label();
            owner.Op(IsInteger, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            long? upper = null;
            for (int i = 0; i < ranges.Count; i++)
            {
                var range = ranges[i];
                bool last = i + 1 == ranges.Count;
                int next = last ? failure : Label();
                owner.Op(IsGreaterOrEqual, LabelTag, next);
                owner.EmitTypedRegister(0, IntegerTypeBits, upper: upper);
                owner.LiteralOperand(Term.I(range.Low));
                owner.Op(IsGreaterOrEqual, LabelTag, failure);
                owner.LiteralOperand(Term.I(range.High));
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    range.Low,
                    upper
                );
                owner.instructions.WriteByte(Return);
                if (!last)
                {
                    upper = range.Low - 1;
                    Mark(next);
                }
            }

            Mark(failure);
            EmitRegisterTailCall(tail);

            return true;

            bool ReadRanges(Expr expression)
            {
                if (expression is Expr.Binary { Operator: ErlangOperators.OrElse } either)
                {
                    return ReadRanges(either.Left) && ReadRanges(either.Right);
                }
                if (expression is not Expr.Binary { Operator: ErlangOperators.AndAlso } pair
                    || Bound(pair.Left, true) is not long low || Bound(pair.Right, false) is not long high
                    || low > high || ranges.Count > 0 && ranges[^1].Low <= high)
                {
                    return false;
                }

                ranges.Add((low, high));

                return true;
            }

            long? Bound(Expr expression, bool lower)
            {
                if (expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.Less or ErlangOperators.LessOrEqual
                    or ErlangOperators.Greater or ErlangOperators.GreaterOrEqual
                    } test)
                {
                    return null;
                }
                bool first = lower == (test.Operator is ErlangOperators.Greater or ErlangOperators.GreaterOrEqual);
                if ((first ? test.Left : test.Right) is not Expr.Variable operand || operand.Name != input.Name
                    || !ReadBound(first ? test.Right : test.Left, out long value))
                {
                    return null;
                }
                if (test.Operator is ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual)
                {
                    return value;
                }

                return lower ? value < long.MaxValue ? value + 1 : null : value > long.MinValue ? value - 1 : null;
            }
        }

        // Share the nil test of the first column across the guarded and
        // unguarded rows. Reusing a singleton as a cons tail is legal only
        // after testing its tail for nil. An improper list takes the fallback.
        private bool TryEmitSingletonSplice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [var firstNil, Erlang.Pattern.Variable list],
                    Guard: { } guard, Body: Expr.Variable original
                },
                {
                    Patterns: [var secondNil, Erlang.Pattern.Variable item], Guard: null,
                    Body: Expr.List { Items: [Expr.Variable wrapped], Tail: null }
                },
                    var first, var second,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.List { Tail: null } pair
                }]
                || !IsEmptyListPattern(firstNil) || !IsEmptyListPattern(secondNil)
                || IsWildcard(list) || !IsUnaryBif(guard, AutoImportNames.IsList, list) || original.Name != list.Name
                || IsWildcard(item) || wrapped.Name != item.Name || !DistinctBindings(left, right)
                || !MatchesVariables(pair.Items, left, right)
                || !(Empty(first) && Singleton(second) || Singleton(first) && Empty(second)))
            {
                return false;
            }

            int wrap = Label();
            int inspect = Label();
            int empty = Label();
            int general = Label();
            owner.EmitNilTest(XRegisterTag, 0, inspect);
            owner.Op(IsList, LabelTag, wrap);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(wrap);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(inspect);
            owner.EmitNonemptyList(1, empty);
            owner.Op(GetTail, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitNilTest(XRegisterTag, 2, general);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, general);
            owner.instructions.WriteByte(Return);
            Mark(general);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                1
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;

            static bool Empty(Clause row) =>
                row is { Guard: null, Patterns: [Erlang.Pattern.Variable input, var nil], Body: Expr.Variable result }
                    && !IsWildcard(input) && IsEmptyListPattern(nil) && input.Name == result.Name;

            static bool Singleton(Clause row) =>
                row is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: null
                    }], Body: Expr.List { Tail: null } result
                }
                    && DistinctBindings(input, head) && MatchesVariables(result.Items, input, head);
        }
    }
}
