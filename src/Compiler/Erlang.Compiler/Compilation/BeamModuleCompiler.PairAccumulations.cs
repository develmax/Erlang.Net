using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairAccumulation(
            Expr.Call Project,
            Expr.Call Skip,
            Expr.Call Advance,
            Expr.Call? Prefix,
            Expr.Call Append
        );

        private static Expr.Call FoldAppendCall(Expr.Binary append) =>
            new(ErlangModuleNames.Module, ErlangOperators.Append, [append.Left, append.Right])
            {
                SourceLine = append.SourceLine
            };

        private PairAccumulation? ReadPairAccumulation(FunctionDefinition function, Clause row, bool paired)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [var source], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable output, Erlang.Pattern.Variable rest
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call project,
                        Clauses: [
                        { Guard: null, Patterns: [var nil], Body: Expr.Call skip },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable selected], Body: Expr.Call
                            {
                                Arguments: [
                                    Expr.Variable next, Expr.Variable unchanged,
                                    Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable left, var right] }], Tail: Expr.Variable old },
                                    Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable added, Right: Expr.Variable prior } append
                                ]
                            } advance
                        }
                        ]
                    }
                }
                || !IsEmptyListPattern(nil) || !DistinctBindings(
                    tail,
                    context,
                    output,
                    rest,
                    selected
                )
                || !HasOrdinaryClosedTryTarget(skip) || skip.Function != function.Name
                || !MatchesVariables(skip.Arguments, [tail, context, output, rest])
                || !HasOrdinaryClosedTryTarget(advance) || advance.Function != function.Name
                || next.Name != tail.Name || unchanged.Name != context.Name || old.Name != output.Name
                || left.Name != selected.Name || added.Name != selected.Name || prior.Name != rest.Name
                || !BindActionCall(ref project))
            {
                return null;
            }

            Expr.Call? prefix = null;
            if (paired)
            {
                if (source is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }
                    || !DistinctBindings(
                        a,
                        b,
                        tail,
                        context,
                        output,
                        rest,
                        selected
                    )
                    || !MatchesVariables(project.Arguments, [a, rest])
                    || right is not Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable value, Right: Expr.Variable extra } join
                    || value.Name != b.Name || extra.Name != context.Name)
                {
                    return null;
                }

                prefix = FoldAppendCall(join);
            }
            else if (source is not Erlang.Pattern.Variable item || !DistinctBindings(
                item,
                tail,
                context,
                output,
                rest,
                selected
            )
                || !MatchesVariables(project.Arguments, [item, rest]) || right is not Expr.Variable saved || saved.Name != context.Name)
            {
                return null;
            }

            return new(
                project,
                skip,
                advance,
                prefix,
                FoldAppendCall(append)
            );
        }

        private (PairAccumulation Paired, PairAccumulation Plain, Expr.Call Finish)? ReadPairAccumulations(FunctionDefinition function)
        {
            if (function.Arity != 4 || !CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                    var first, var second,
                { Guard: null, Patterns: [var empty, var unused, Erlang.Pattern.Variable result, var ignored], Body: Expr.Call finish }
                ]
                || !IsEmptyListPattern(empty) || IsWildcard(result) || !IndependentVariables([unused, ignored], result)
                || !MatchesVariables(finish.Arguments, [result]) || !BindActionCall(ref finish)
                || ReadPairAccumulation(function, first, true) is not { } paired
                || ReadPairAccumulation(function, second, false) is not { } plain)
            {
                return null;
            }

            return (paired, plain, finish);
        }

        private bool TryEmitPairAccumulations(FunctionDefinition function, int failure)
        {
            if (ReadPairAccumulations(function) is not { } plan)
            {
                return false;
            }

            int withPair = Label();
            int other = Label();
            int withoutPair = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(4, 2, other);
            EmitStep(plan.Paired, withPair);
            Mark(other);
            EmitStep(plan.Plain, withoutPair);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(plan.Finish, owner.lastEmittedLine);

            return true;

            void EmitStep(PairAccumulation step, int include)
            {
                bool pair = step.Prefix is not null;
                int tail = pair ? 2 : 1;
                int frame = tail + 4;
                EmitFrameAllocation(5, frame);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, tail);
                for (int x = 3; x > 0; x--)
                {
                    SaveOutgoingX(x, frame - x);
                }

                if (pair)
                {
                    owner.EmitTuplePart(4, 0, 0);
                    SaveRequestField(4, 1, 1);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                if (!pair)
                {
                    owner.MoveToX0(XRegisterTag, 4);
                }

                var at = EmitBranchCall(step.Project, owner.lastEmittedLine);
                SaveOutgoingX(0, 0);
                owner.EmitNilTest(XRegisterTag, 0, include);
                EmitSavedAccumulatorTail(
                    step.Skip,
                    tail,
                    frame,
                    at
                );
                Mark(include);

                // Evaluate append operations in source order. Reuse the old
                // suffix slot only after the second append has read it.
                int suffix = frame - 3;
                if (step.Prefix is { } prefix)
                {
                    ReloadOutgoingY(frame - 1, 1);
                    ReloadOutgoingY(1, 0);
                    ClearDetailSlots(1);
                    at = EmitBranchCall(prefix, at);
                    ReloadOutgoingY(0, 2);
                    ReloadOutgoingY(suffix, 1);
                    SaveOutgoingX(0, suffix);
                    owner.MoveToX0(XRegisterTag, 2);
                }
                else
                {
                    ReloadOutgoingY(suffix, 1);
                    ClearDetailSlots(suffix);
                }

                at = EmitBranchCall(step.Append, at);
                EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, pair ? suffix : frame - 1);
                owner.Op(PutList, XRegisterTag, 1);
                owner.Operand(YRegisterTag, frame - 2);
                owner.Operand(XRegisterTag, 2);
                ReloadOutgoingY(frame - 1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                ReloadOutgoingY(tail, 0);
                EmitProtectedProjectionTail(step.Advance, frame, at);
            }
        }
    }
}
