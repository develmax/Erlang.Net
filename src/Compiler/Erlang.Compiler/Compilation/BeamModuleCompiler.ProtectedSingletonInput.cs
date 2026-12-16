using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful head test can tail-call before any stack frame is
        // required. On failure the original list, even when improper,
        // remains available to the protected alternative.
        private bool TryEmitProtectedSingletonInput(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [
                {
                    Guard: Expr.Call guard,
                    Patterns: [AliasPattern whole, Erlang.Pattern.Variable options],
                    Body: Expr.Call direct
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom key },
                                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable value], Tail: null }]
                            }],
                            Body: Expr.Call consume
                        }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom kind }, var reason, var stack]
                                }],
                                Body: Expr.Call
                                {
                                    Function: AutoImportNames.Error or AutoImportNames.Exit or AutoImportNames.Throw,
                                    Arguments: [var detail]
                                } reject
                            }]
                    } attempt
                }]
                || !TryReadPatternAlias(whole, out var list, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } tail }
                || !IsWildcard(tail) || !DistinctBindings(list, head, options) || !DistinctBindings(input, context, value)
                || !MatchesVariables(guard.Arguments, head) || !owner.ResolvesErlangBif(guard)
                || TypeGuardOpcode(guard) == 0
                || !MatchesVariables(direct.Arguments, list, options) || !BindColumnCall(ref direct)
                || !MatchesVariables(read.Arguments, input) || !BindColumnCall(ref read)
                || !MatchesVariables(consume.Arguments, value, context) || !BindColumnCall(ref consume)
                || !IsWildcard(reason) || !IsWildcard(stack) || !owner.ResolvesErlangBif(reject)
                || ReadNestedTagResult(detail, input) is not { } tags)
            {
                return false;
            }

            int protectedPath = Label();
            int caught = Label();
            int rethrow = Label();
            int unmatched = Label();
            owner.EmitNonemptyList(0, protectedPath);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitProjectionTest(TypeGuardOpcode(guard), 2, protectedPath);
            EmitPreparedTail(direct, location);

            Mark(protectedPath);
            EmitBranchFrame(2, 0, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, caught);
            var at = EmitBranchCall(read, location);
            owner.Op(TryEnd, YRegisterTag, 2);

            // The result must remain intact for try_clause. Only the
            // producer runs under the handler, never the continuation.
            owner.EmitRecordTest(
                unmatched,
                XRegisterTag,
                0,
                key,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, unmatched);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, unmatched);
            ReloadOutgoingY(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitProtectedProjectionTail(consume, 3, at);

            Mark(caught);
            EmitCaughtClass(2, kind, rethrow);
            EmitOwnedRecordHeap(6, 0);
            EmitResultWrapper(tags.Inner, YRegisterTag, 1);
            EmitResultWrapper(tags.Outer, XRegisterTag, 0);
            EmitBranchTail(reject with
            {
                Module = ErlangModuleNames.Module
            }, 3, location);
            EmitPropagatedCatch(rethrow);
            Mark(unmatched);
            owner.EmitLine(attempt.SourceLine > 0 ? new(attempt.PreprocessorFile ?? at.File, attempt.SourceLine) : at);
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
