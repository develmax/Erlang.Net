using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Term? ReadPairSubstitution(
            Expr.Call call,
            Erlang.Pattern.Variable subject,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right
        ) =>
            call.Arguments is [Expr.Variable input, Expr.Variable a, Expr.Variable b, var extra] && input.Name == subject.Name
            && a.Name == left.Name && b.Name == right.Name && TryResolveOrdinaryCallTarget(call, out _)
            && TryFoldSourceConstant(extra, out var options) ? options : null;

        private bool TryEmitPairSearchRewrite(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable ignored, var nil], Body: var defaultValue },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable subject, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y, var options] } test, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }], Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call replace },
                                Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call alter },
                                Expr.Call { Arguments: [Expr.Call derive] } exit]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }], Body: Expr.Call retry }]
                    } choice
                }]
                || !IndependentVariables([unused, ignored]) || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(defaultValue, out var empty)
                || !DistinctBindings(
                    context,
                    subject,
                    a,
                    b,
                    tail,
                    name,
                    updated
                ) || yes.Equals(no)
                || x.Name != subject.Name || y.Name != a.Name || !TryFoldSourceConstant(options, out var query)
                || ReadPairSubstitution(
                    replace,
                    subject,
                    a,
                    b
                ) is not { } settings
                || !MatchesVariables(alter.Arguments, context, name) || !MatchesVariables(derive.Arguments, context, updated)
                || !MatchesVariables(
                    retry.Arguments,
                    context,
                    subject,
                    tail
                )
                || !new[] { test, alter, derive, exit, retry }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int next = Label();
            int accepted = Label();
            int done = Label();
            int invalid = Label();
            owner.EmitNonemptyList(2, done);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, 2, failure);
            EmitFrameAllocation(5, 5);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            SaveRequestField(3, 0, 1);
            SaveRequestField(3, 1, 0);
            owner.EmitConstant(query, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            var at = EmitBranchCall(test, location);
            EmitTagPair(
                0,
                yes,
                accepted,
                no,
                next,
                invalid
            );
            Mark(next);
            owner.EmitOrderedTailMoves([], [], [(0, 4), (1, 3), (2, 2)]);
            EmitProtectedProjectionTail(retry, 5, at);
            Mark(accepted);
            owner.EmitOrderedTailMoves([], [(3, settings)], [(0, 3), (1, 1), (2, 0)]);
            EmitRangeTrim(4, 1);
            at = EmitBranchCall(replace, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(alter, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            at = EmitBranchCall(derive, at);
            EmitProtectedProjectionTail(exit, 0, at);
            Mark(done);
            EmitProjectionTest(IsNil, 2, failure);
            owner.EmitConstant(empty, 0);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
