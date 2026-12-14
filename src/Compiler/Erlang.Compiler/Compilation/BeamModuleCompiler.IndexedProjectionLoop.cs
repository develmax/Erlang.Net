using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIndexedProjectionLoop(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable row,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable count],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                            {
                                Value: Expr.Variable input, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var fallback },
                                { Guard: null, Patterns: [var other], Body: Expr.Call convert }]
                            }
                        },
                        Expr.Call effect,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable next,
                            Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable n, Right: Expr.Literal { Value: Integer step } } add]
                        } recur]
                    }
                },
                {
                    Guard: null, Patterns: [var ignoreA, var ignoreB,
                        Erlang.Pattern.List { Items: [], Tail: null } or Erlang.Pattern.Literal { Value: Nil }, var ignoreC], Body: var last
                }]
                || !IndependentVariables([ignoreA, ignoreB, ignoreC]) || !DistinctBindings(
                    context,
                    row,
                    head,
                    tail,
                    count,
                    selected
                )
                || input.Name != head.Name || !IsWildcard(other) || !MatchesVariables(convert.Arguments, head)
                || !MatchesVariables(
                    effect.Arguments,
                    context,
                    row,
                    count,
                    selected
                ) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryFoldSourceConstant(fallback, out var empty)
                || !TryFoldSourceConstant(last, out var done)
                || recur.Function != function.Name || a.Name != context.Name || b.Name != row.Name
                || next.Name != tail.Name || n.Name != count.Name || !entries.ContainsKey((function.Name, function.Arity)))
                return false;

            // A local origin and the monotone recurrence are both needed.
            // Reject external fun references, negative starts and arbitrary
            // additional callers for the typed operand only.
            bool seeded = false;
            bool natural = step.Value.Sign >= 0 && HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
            {
                if (ReferenceEquals(call, recur))
                    return true;
                if (call.Arguments[^1] is not Expr.Literal { Value: Integer initial } || initial.Value.Sign < 0)
                    return false;

                seeded = true;

                return true;
            }
            ) && seeded;

            int mapped = Label();
            int join = Label();
            int end = Label();
            EmitProjectionTest(IsNonemptyList, 2, end);
            EmitFrameAllocation(4, 4);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.Op(GetList, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitAtomTest(0, key.Name, mapped);
            owner.EmitConstant(empty, 3);
            JumpTo(join);
            Mark(mapped);
            EmitBranchCall(convert, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            Mark(join);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            var at = EmitBranchCall(effect, location);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 0);
            if (natural)
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    lower: 0,
                    registerTag: YRegisterTag
                );
            else
                owner.Operand(YRegisterTag, 1);

            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 3);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            EmitProtectedProjectionTail(recur, 4, at);
            Mark(end);
            EmitProjectionTest(IsNil, 2, failure);
            owner.EmitConstant(done, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}
