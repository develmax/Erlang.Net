using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDropPrefixPipeline(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal direct],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Items: { Count: > 0 } skipped, Tail: Erlang.Pattern.Variable suffix },
                            Value: Expr.Call open
                        } match,
                            Expr.Call finish]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable count],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Call { Arguments: [Expr.Call prepare, Expr.Variable passed] } consume]
                    } wrap
                }]
                || !DistinctBindings(input, suffix) || !IndependentVariables(skipped, input, suffix)
                || !DistinctBindings(value, count) || passed.Name != count.Name
                || !MatchesVariables(open.Arguments, input) || !MatchesVariables(finish.Arguments, suffix)
                || !MatchesVariables(prepare.Arguments, value)
                || !TryResolveOrdinaryCallTarget(open, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(consume, out _)
                || !TryResolveOrdinaryCallTarget(wrap, out _))
            {
                return false;
            }

            int other = Label();
            int bad = Label();
            EmitColumnComparison(1, direct.Value, other);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(open, location);
            // No prefix variable is used. Keep the original term in X0 for
            // the badmatch value until the final nonempty test succeeds.
            int cursor = 0;
            for (int i = 0; i < skipped.Count; i++)
            {
                owner.EmitNonemptyList(cursor, bad);
                owner.Op(GetTail, XRegisterTag, cursor);
                cursor = i + 1 == skipped.Count ? 0 : 1;
                owner.Operand(XRegisterTag, cursor);
            }
            EmitRetiredBranch(finish, 0, at);

            Mark(other);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            at = EmitBranchCall(prepare, location);
            Load(0, 1);
            EmitRangeTrim(1, 0);
            at = EmitBranchCall(consume, at);
            EmitRetiredBranch(wrap, 0, at);
            EmitColumnMatchFailure(
                bad,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool HasPrivateListSeeds(FunctionDefinition function, Expr.Call recurse)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
                {
                    if (ReferenceEquals(call, recurse))
                    {
                        return true;
                    }

                    if (call.Arguments[0] is not Expr.Call source || !HasOrdinaryClosedTryTarget(source)
                        || ReadTupleSizeSeed(localFunctions[(source.Function, source.Arguments.Count)]) is not { } seed
                        || ReadDescendingTupleWalk(localFunctions[(seed.Function, seed.Arguments.Count)]) is null)
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) && seeded;
        }

        private bool TryEmitListDropCursor(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original, Erlang.Pattern.Literal stop],
                    Body: Expr.Variable returned
                },
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ignored], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable count],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable rest, Expr.Binary
                        {
                            Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                            Left: Expr.Variable n, Right: Expr.Literal { Value: Integer delta }
                        } advance]
                    } step
                }]
                || IsWildcard(original) || returned.Name != original.Name || !DistinctBindings(tail, count)
                || !IndependentVariables([ignored], tail, count) || rest.Name != tail.Name || n.Name != count.Name
                || step.Function != function.Name || !HasOrdinaryClosedTryTarget(step))
            {
                return false;
            }

            int next = Label();
            bool proper = HasPrivateListSeeds(function, step);
            int empty = proper ? Label() : failure;
            EmitColumnComparison(1, stop.Value, next);
            owner.instructions.WriteByte(Return);
            Mark(next);
            owner.EmitNonemptyList(0, empty);
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            var at = location;
            owner.EmitArithmeticLine(advance.SourceLine, ref at);
            EmitCheckedArithmetic(advance.Operator, 2);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(step, at);
            if (proper)
            {
                Mark(empty);
                owner.EmitConstant(Nil.Value, 0);
                JumpTo(failure);
            }

            return true;
        }
    }
}
