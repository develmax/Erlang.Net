using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedEffectCall(Expr.Call Call, Term[] Constants, bool NeedsItem);

        // The only live input to this chain can be used in the first
        // singleton list. Later effects may use rematerialized literals.
        private List<ProjectedEffectCall>? ReadProjectedEffectChain(
            Expr body,
            Erlang.Pattern.Variable input,
            Term known,
            Erlang.Pattern.Variable? item = null
        )
        {
            var calls = new List<ProjectedEffectCall>();
            IReadOnlyList<Expr> expressions = body is Expr.Sequence sequence ? sequence.Items : [body];
            foreach (var expression in expressions)
            {
                if (DiscardedEffect(expression) is not Expr.Call call || !BindColumnCall(ref call)
                    || call.Arguments.Count >= FirstReservedXRegister)
                {
                    return null;
                }

                bool needsItem = calls.Count == 0 && item is not null;
                if (needsItem && (call.Arguments is not [.., Expr.List { Items: [Expr.Variable read], Tail: null }]
                    || read.Name != item!.Name))
                {
                    return null;
                }

                var constants = new List<Term>();
                foreach (var argument in call.Arguments.SkipLast(needsItem ? 1 : 0))
                {
                    if (argument is Expr.Variable variable && variable.Name == input.Name)
                    {
                        constants.Add(known);
                    }
                    else if (TryFoldSourceConstant(argument, out var value))
                    {
                        constants.Add(value);
                    }
                    else
                    {
                        return null;
                    }
                }

                calls.Add(new(call, constants.ToArray(), needsItem));
            }

            return calls.Count == 0 ? null : calls;
        }

        private BeamSourceLocation EmitProjectedEffectChain(
            IReadOnlyList<ProjectedEffectCall> steps,
            BeamSourceLocation previous,
            int source = 0,
            bool allocated = false
        )
        {
            foreach (var step in steps)
            {
                if (step.NeedsItem)
                {
                    if (!allocated)
                    {
                        EmitOwnedRecordHeap(ConsHeapWords, source + 1);
                    }

                    EmitBranchCons(() => owner.Operand(XRegisterTag, source), null, step.Constants.Length);
                }

                // Boxed literals precede the short loads in the X move
                // schedule. The final X0 move stays adjacent to the call.
                for (int i = 1; i < step.Constants.Length; i++)
                {
                    if (step.Constants[i] is not (Atom or Integer or Nil))
                    {
                        owner.EmitConstant(step.Constants[i], i);
                    }
                }

                for (int i = step.Constants.Length - 1; i >= 0; i--)
                {
                    if (i == 0 || step.Constants[i] is Atom or Integer or Nil)
                    {
                        owner.EmitConstant(step.Constants[i], i);
                    }
                }

                previous = EmitBranchCall(step.Call, previous);
            }

            return previous;
        }

        private static (Atom Tag, Atom Detail, int Width)? ReadDiscardedDetail(Clause clause)
        {
            return clause is
            {
                Guard: null, Patterns: [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom detail }, ..]
                    } nested]
                }]
            } && nested.Items.Skip(1).All(IsWildcard) ? (tag, detail, nested.Items.Count) : null;
        }

        // Two discarded case results share a continuation. The first
        // wildcard needs no materialization. The second case has a real
        // case_clause edge, so X0 can be overwritten only after the outer
        // tuple tag succeeds and the payload catch-all is known to apply.
        private bool TryEmitProjectedEffectJoin(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is < 2 or >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, .., Erlang.Pattern.Variable retained],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Call initial, var preliminary,
                                Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var first, Expr.Variable second] } decision,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom scalar }] } accepted,
                                        var special,
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                                }]
                            } other]
                        } choice,
                                var after, var result]
                    }
                } clause]
                || !IndependentVariables(clause.Patterns, payload) || IsWildcard(input) || IsWildcard(retained)
                || IsWildcard(payload) || second.Name != retained.Name
                || DiscardedEffect(preliminary) is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [] } probe,
                    Clauses: [var retry, { Guard: null, Patterns: [var ignored], Body: var constant }]
                }
                || !IsWildcard(ignored) || !TryFoldSourceConstant(constant, out _)
                || ReadDiscardedDetail(retry) is not { } repair || ReadDiscardedDetail(special) is not { } specific
                || !specific.Tag.Equals(tag) || !BindColumnCall(ref probe) || !BindColumnCall(ref decision)
                || !TryFoldSourceConstant(result, out var final)
                || ReadForwardedEntryConstant(function, 0) is not { } known || !ReadsForwardedConstant(first, input, known)
                || ReadProjectedEffectChain(
                    initial,
                    input,
                    known,
                    retained
                ) is not { } begin
                || ReadProjectedEffectChain(retry.Body, input, known) is not { } retryCalls
                || ReadProjectedEffectChain(special.Body, input, known) is not { } selected
                || ReadProjectedEffectChain(
                    other.Body,
                    input,
                    known,
                    payload
                ) is not { } general
                || ReadProjectedEffectChain(accepted.Body, input, known) is not { } success
                || ReadProjectedEffectChain(after, input, known) is not { } cleanup)
            {
                return false;
            }

            int ready = Label();
            int ordinary = Label();
            int alternative = Label();
            int done = Label();
            int invalid = Label();
            int source = function.Arity - 1;
            EmitFrameAllocation(function.Arity, 1, ConsHeapWords);
            SaveOutgoingX(source, 0);
            var at = EmitProjectedEffectChain(
                begin,
                location,
                source,
                true
            );
            at = EmitBranchCall(probe, at);
            EmitDetailRecordTest(
                0,
                2,
                repair.Tag,
                ready
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                repair.Width,
                repair.Detail,
                ready
            );
            EmitProjectedEffectChain(retryCalls, at);

            Mark(ready);
            ReloadOutgoingY(0, 1);
            owner.EmitSlotKills([0]);
            owner.EmitConstant(known, 0);
            at = EmitBranchCall(decision, default);
            EmitProjectionTest(IsTuple, 0, alternative);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                specific.Width,
                specific.Detail,
                ordinary
            );
            EmitProjectedEffectChain(selected, at);
            JumpTo(done);

            Mark(ordinary);
            EmitProjectedEffectChain(general, at);
            JumpTo(done);

            Mark(alternative);
            owner.EmitAtomTest(0, scalar.Name, invalid);
            EmitProjectedEffectChain(success, at);

            Mark(done);
            EmitProjectedEffectChain(cleanup, default);
            owner.EmitConstant(final, 0);
            owner.EmitFrameReturn(1);
            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;
        }
    }
}
