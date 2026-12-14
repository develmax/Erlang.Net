using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PayloadStep(
            Atom Key,
            Atom Result,
            Expr.Call Recur,
            Term? Seed
        );
        private sealed record PayloadFold(
            Expr.Case Choice,
            PayloadStep Triple,
            PayloadStep Pair,
            Atom? Terminal
        );
        private sealed record PayloadCallback(Expr.Apply Apply, Term Directive, PayloadFold Fold);

        // The only normal recursive result is the pair built here. Even
        // an opaque callback must go through one of these constructors or
        // the case_clause exit. Never read result facts from its body.
        private PayloadStep? ReadPayloadStep(
            FunctionDefinition function,
            Clause clause,
            Erlang.Pattern.Variable[] inputs,
            bool triple
        )
        {
            if (clause is not
                {
                    Guard: null, Patterns: [var pattern], Body: Expr.Case
                    {
                        Value: Expr.Call recur, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable suffix]
                                }],
                                Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom result },
                                        Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }]
                                }
                            }]
                    }
                }
                || ReadEventRecord(pattern) is not { Alias: null } row || row.Count != (triple ? 3 : 2)
                || !row.Fields.TryGetValue(item.Name, out int column) || column != row.Count - 1
                || !DistinctBindings([.. inputs, suffix]) || tail.Name != suffix.Name || !tag.Equals(result)
                || row.Fields.ContainsKey(suffix.Name) || inputs.Any(v => row.Fields.ContainsKey(v.Name))
                || !IsOpaqueLocalEdge(recur) || recur.Function != function.Name || recur.Arguments.Count != inputs.Length
                || !MatchesVariables(recur.Arguments.SkipLast(1).ToArray(), inputs[..^1]))
            {
                return null;
            }

            if (triple)
            {
                return recur.Arguments[^1] is Expr.Variable rest && row.Fields.TryGetValue(rest.Name, out int index) && index == 1
                    ? new(
                        row.Tag,
                        result,
                        recur,
                        null
                    )
                    : null;
            }

            return TryFoldSourceConstant(recur.Arguments[^1], out var seed) ? new(
                row.Tag,
                result,
                recur,
                seed
            ) : null;
        }

        private PayloadCallback? ReadPayloadCallback(FunctionDefinition function)
        {
            if (function.Arity != 3 || !CanEmitCursorOwner(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable context, Erlang.Pattern.Variable data],
                    Guard: var guard, Body: Expr.Case
                    {
                        Value: Expr.Apply
                        {
                            Function: Expr.Variable apply, Arguments: [Expr.Variable state, Expr.Variable input, var directive]
                        } invoke,
                        Clauses: [var wide, var narrow,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom end }, Erlang.Pattern.Variable output]
                            }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom tag }, Expr.List { Items: [Expr.Variable item], Tail: null }]
                            }
                        }]
                    } choice
                }]
                || !DistinctBindings(
                    callback,
                    context,
                    data,
                    output
                ) || !IsUnaryBif(guard, AutoImportNames.IsBinary, data)
                || callback.Name != apply.Name || state.Name != context.Name || input.Name != data.Name
                || item.Name != output.Name || !TryFoldSourceConstant(directive, out var constant)
                || ReadPayloadStep(
                    function,
                    wide,
                    [callback, context, data],
                    true
                ) is not { } triple
                || ReadPayloadStep(
                    function,
                    narrow,
                    [callback, context, data],
                    false
                ) is not { } pair
                || !triple.Result.Equals(tag) || !pair.Result.Equals(tag) || end.Equals(pair.Key))
            {
                return null;
            }

            return new(invoke, constant, new(
                choice,
                triple,
                pair,
                end
            ));
        }

        private bool HasDeclaredPayloadCallbacks(FunctionDefinition function, PayloadFold plan)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, site) =>
                {
                    if (ReferenceEquals(site, plan.Triple.Recur) || ReferenceEquals(site, plan.Pair.Recur))
                    {
                        return true;
                    }

                    if (site.Arguments[0] is not Expr.FunctionReference { Arity: 3 } reference
                        || !entries.ContainsKey((reference.Name, reference.Arity)))
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) && seeded;
        }

        private bool TryEmitPayloadCallback(FunctionDefinition function, int failure)
        {
            if (ReadPayloadCallback(function) is not { } plan)
            {
                return false;
            }

            bool safe = HasDeclaredPayloadCallbacks(function, plan.Fold);
            EmitProjectionTest(IsBinary, 2, failure);
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitOrderedTailMoves([(3, 0), (0, 1), (1, 2)], [(2, plan.Directive)]);
            if (safe)
            {
                EmitKnownCallback(plan.Apply, location);
            }
            else
            {
                var previous = location;
                owner.EmitArithmeticLine(plan.Apply.SourceLine, ref previous);
                owner.Op(CallFun, BeamWire.UnsignedTag, plan.Apply.Arguments.Count);
            }

            EmitPayloadFold(plan.Fold, 3, location);

            return true;
        }

        private void EmitPayloadFold(PayloadFold fold, int frame, BeamSourceLocation previous)
        {
            int triple = Label();
            int pair = Label();
            int invalid = Label();
            owner.EmitTupleArityDispatch(invalid, [(2, pair), (3, triple)]);
            Mark(triple);
            Project(2);
            owner.EmitAtomTest(1, fold.Triple.Key.Name, invalid);
            EmitStep(fold.Triple);
            Mark(pair);
            Project(1);
            if (fold.Terminal is { } end)
            {
                int resume = Label();
                int done = Label();
                var arms = new[] { (Key: fold.Pair.Key, Label: resume), (Key: end, Label: done) }
                    .OrderBy(item => item.Key, AtomDispatchOrder).ToArray();
                EmitAtomMatrixSelection(1, invalid, arms);
                foreach (var arm in arms.Reverse())
                {
                    Mark(arm.Label);
                    if (arm.Label == done)
                    {
                        EmitResult(frame, true);
                    }
                    else
                    {
                        EmitStep(fold.Pair);
                    }
                }
            }
            else
            {
                owner.EmitAtomTest(1, fold.Pair.Key.Name, invalid);
                EmitStep(fold.Pair);
            }

            EmitBinaryCaseFailure(fold.Choice, invalid, 0);

            void Project(int index)
            {
                owner.EmitTuplePart(0, 0, 1);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    index,
                    0
                );
            }

            void EmitStep(PayloadStep step)
            {
                int argument = frame - 1;
                var constants = new List<(int Destination, Term Value)>();
                if (step.Seed is { } seed)
                {
                    constants.Add((argument, seed));
                }
                else
                {
                    owner.EmitTuplePart(0, 1, argument);
                }

                owner.EmitOrderedTailMoves(
                    [],
                    constants,
                    Enumerable.Range(0, argument).Select(index => (index, argument - index)).ToList()
                );
                EmitRetainedCursorPayload(frame);
                EmitBranchCall(step.Recur, previous);
                EmitResult(1, false);
            }

            void EmitResult(int slots, bool terminal)
            {
                EmitOwnedRecordHeap(3 + ConsHeapWords, terminal ? 0 : 1);
                if (!terminal)
                {
                    owner.EmitTuplePart(0, 1, 0);
                }
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    terminal ? null : XRegisterTag,
                    0,
                    0
                );
                EmitResultWrapper(fold.Pair.Result, XRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
