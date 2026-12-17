using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LoggedStateFallback(
            Expr.Call Call,
            Term Format,
            Atom Module,
            Integer Line,
            Atom Reply,
            Atom? Detail,
            int State
        );

        private LoggedStateFallback? ReadLoggedStateFallback(Clause clause)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable message, .., Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Module: not null, DynamicRemote: false, Arguments: [
                            Expr.Literal { Value: var format },
                            Expr.List
                            {
                                Tail: null, Items: [
                                Expr.Literal { Value: Atom module }, Expr.Literal { Value: Integer line }, Expr.Variable logged]
                            }]
                        } log,
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, .., Expr.Variable returned] } response]
                    }
                }
                || !HasUnconditionalParameters(clause) || !DistinctBindings(message, state)
                || logged.Name != message.Name || returned.Name != state.Name || !TryResolveOrdinaryCallTarget(log, out _))
                return null;

            Atom? detail = null;
            if (response.Items is [_, Expr.Literal { Value: Atom extra }, _])
                detail = extra;
            else if (response.Items.Count != 2)
                return null;

            return new(
                log,
                format,
                module,
                line,
                reply,
                detail,
                clause.Patterns.Count - 1
            );
        }

        private void EmitLoggedStateFallback(LoggedStateFallback fallback) =>
            owner.EmitLoggedReply(
                fallback.Call,
                fallback.Format,
                fallback.Module,
                fallback.Line,
                fallback.Reply,
                location,
                fallback.State,
                fallback.Detail
            );

        // Keep the selector failure in the original clause chain. The
        // projection in a body throws badrecord instead of trying that chain.
        // Both edges still have all incoming X values and need no frame.
        private bool TryEmitRetainedFieldEffect(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Literal { Value: Atom key }, .., Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable source } field] } effect,
                            Expr.Tuple { Items: [.., Expr.Variable result] } reply]
                    }
                } row, var other]
                || IsWildcard(state) || !IndependentVariables(row.Patterns.Skip(1))
                || result.Name != state.Name || source.Name != state.Name || !TryResolveOrdinaryCallTarget(effect, out _)
                || ReadLoggedStateFallback(other) is not { } fallback)
                return false;

            var prefix = new List<Term>();
            foreach (Expr expression in reply.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(expression, out var value))
                    return false;

                prefix.Add(value);
            }

            int alternative = Label();
            int bad = Label();
            owner.EmitAtomTest(0, key.Name, alternative);
            EmitDetailRecordTest(
                fallback.State,
                field.Arity,
                Term.A(field.Name),
                bad
            );
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(fallback.State, 0);
            owner.EmitTuplePart(fallback.State, field.Index, 0);
            EmitBranchCall(effect, location);
            EmitRetainedRecordReply(prefix);
            Mark(alternative);
            EmitLoggedStateFallback(fallback);
            Mark(bad);
            owner.EmitLine(field.SourceLine == 0 ? CallLocation(effect, location) : new(field.PreprocessorFile, field.SourceLine));
            owner.Op(BadRecord, XRegisterTag, fallback.State);

            return true;
        }
    }
}
