using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMaskedZip(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses.Count is not (5 or 6) || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var ignored, var empty, var unused], Body: var terminal
                }
                || !IsEmptyListPattern(empty) || !IndependentVariables([ignored, unused]) || !TryFoldSourceConstant(terminal, out var done)
                || function.Clauses[^1] is not { Guard: null } fallback || !IndependentVariables(fallback.Patterns)
                || !TryFoldSourceConstant(fallback.Body, out var otherwise)
                || ReadStep(function.Clauses[1], true, false) is not ({ } checkedKey, var required)
                || ReadStep(function.Clauses[2], true, true) is not (null, var unmasked)
                || ReadStep(function.Clauses[3], false, false) is not ({ } freeKey, var free)
                || required.Function != free.Function || !CompatibleSelectKeys(checkedKey, freeKey))
                return false;

            bool split = function.Clauses.Count == 6;
            var miss = otherwise;
            if (split && (function.Clauses[4] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [var a], Tail: { } asTail }, Erlang.Pattern.List { Items: [var b], Tail: { } bsTail }, var rest]
                } both
                || !IndependentVariables([a, asTail, b, bsTail, rest]) || !TryFoldSourceConstant(both.Body, out miss)))
                return false;

            int end = Label();
            int mismatch = split ? Label() : end;
            if (TermOrder.Compare(done, otherwise, exact: true) == 0)
            {
                owner.Op(ExactNotEqualTest, LabelTag, end);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(Nil.Value);
            }
            else
            {
                int more = Label();
                EmitProjectionTest(IsNil, 1, more);
                Complete(done);
                Mark(more);
            }

            int compare = Label();
            int advance = Label();
            int missing = Label();
            for (int i = 0; i < 3; i++)
            {
                owner.EmitNonemptyList(i, i == 2 ? missing : end);
                owner.EmitListParts(
                    i,
                    XRegisterTag,
                    i + 3,
                    XRegisterTag,
                    i
                );
            }

            EmitLiteralBranches(
                5,
                mismatch,
                (checkedKey, compare),
                (freeKey, advance)
            );
            Mark(compare);
            owner.EmitRegisterEquality(4, 3, mismatch);
            Mark(advance);
            EmitPreparedTail(required, location);
            Mark(missing);
            EmitProjectionTest(IsNil, 2, mismatch);
            owner.EmitRegisterEquality(4, 3, mismatch);
            owner.EmitConstant(Nil.Value, 2);
            EmitPreparedTail(unmasked, location);
            if (split)
            {
                Mark(mismatch);
                Complete(miss);
            }

            Mark(end);
            Complete(otherwise);

            return true;

            void Complete(Term value)
            {
                owner.EmitConstant(value, 0);
                owner.instructions.WriteByte(Return);
            }

            (Term? Key, Expr.Call Target)? ReadStep(Clause row, bool equal, bool nil)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable x], Tail: Erlang.Pattern.Variable xs },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable y], Tail: Erlang.Pattern.Variable ys },
                        var mask], Body: Expr.Call { Arguments: [Expr.Variable left, Expr.Variable right, var advanceMask] } target
                    }
                    || left.Name != xs.Name || right.Name != ys.Name || !DistinctBindings(xs, ys)
                    || !HasOrdinaryClosedTryTarget(target)
                    || (equal ? x.Name != y.Name || IsWildcard(x) || !IndependentVariables([x], xs, ys)
                        : !IndependentVariables([x, y], xs, ys)))
                    return null;

                if (nil)
                    return IsEmptyListPattern(mask) && IsNilExpression(advanceMask) ? (null, target) : null;

                if (mask is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal key], Tail: Erlang.Pattern.Variable tail }
                    || advanceMask is not Expr.Variable next || next.Name != tail.Name || !DistinctBindings(xs, ys, tail)
                    || x.Name == tail.Name || y.Name == tail.Name)
                    return null;

                return (key.Value, target);
            }
        }

        private static bool CompatibleSelectKeys(Term first, Term second) =>
            first is Atom a && second is Atom b && !a.Equals(b)
                || first is Integer x && second is Integer y && x.Value != y.Value
                    && x.Value >= int.MinValue && x.Value <= int.MaxValue && y.Value >= int.MinValue && y.Value <= int.MaxValue;

        private bool TryEmitSelectiveTupleScan(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key,
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable item,
                            Erlang.Pattern.Variable mask, Erlang.Pattern.Literal select]
                        }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable field, Expr.Call convert] } check } choice
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable caller,
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [var ignored, var unused, Erlang.Pattern.Literal ignore] }],
                        Tail: Erlang.Pattern.Variable rest
                    }], Body: Expr.Call skip
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable, var nil], Body: var stop }]
                || !DistinctBindings(
                    key,
                    item,
                    mask,
                    tail
                ) || !DistinctBindings(caller, rest) || !IndependentVariables([ignored, unused], caller, rest)
                || key.Name != input.Name || field.Name != item.Name || !MatchesVariables(convert.Arguments, mask)
                || !ReadBooleanBranches(choice, out var yes, out var no) || !BooleanChain(check, [])
                || !TryFoldSourceConstant(yes, out var match) || no is not Expr.Call more
                || !MatchesVariables(more.Arguments, key, tail) || !MatchesVariables(skip.Arguments, caller, rest)
                || !CompatibleSelectKeys(select.Value, ignore.Value) || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(stop, out var end)
                || !new[] { convert, check, more, skip }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int done = Label();
            int advance = Label();
            int inspect = Label();
            int fail = Label();
            owner.EmitNonemptyList(1, done);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitTupleArityGuard(2, 3, failure);
            owner.EmitTuplePart(2, 0, 4);
            owner.EmitTuplePart(2, 2, 5);
            EmitLiteralBranches(
                5,
                failure,
                (select.Value, inspect),
                (ignore.Value, advance)
            );
            Mark(advance);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitPreparedTail(skip, location);
            Mark(inspect);
            EmitFrameAllocation(5, 3);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(2, 1, 0);
            var at = EmitBranchCall(convert, location);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ClearDetailSlots(0);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(check, at);
            owner.Op(ExactEqualTest, LabelTag, fail);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            owner.EmitConstant(match, 0);
            owner.EmitFrameReturn(3);
            Mark(fail);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitProtectedProjectionTail(more, 3, at);
            Mark(done);
            EmitProjectionTest(IsNil, 1, failure);
            owner.EmitConstant(end, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
