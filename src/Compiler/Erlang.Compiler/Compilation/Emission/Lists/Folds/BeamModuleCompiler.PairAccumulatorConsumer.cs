using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // For every non-recursive call the first argument must have been bound
        // by an earlier match in the same sequence. A reverse of the empty seed
        // and pair-only accumulator updates can only yield a proper list of pairs.
        private bool HasPairAccumulationInput(FunctionDefinition consumer, Expr.Call advance, Expr.Call skip)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                consumer,
                4,
                (caller, site) =>
            {
                if (ReferenceEquals(site, advance) || ReferenceEquals(site, skip))
                {
                    return true;
                }

                if (site.Arguments[0] is not Expr.Variable input)
                {
                    return false;
                }

                foreach (var sequence in LocalFunctionEntries.ClauseExpressions(caller.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk).OfType<Expr.Sequence>())
                {
                    if (sequence.Items.Count < 2 || !ReferenceEquals(sequence.Items[^1], site))
                    {
                        continue;
                    }

                    foreach (var binding in sequence.Items.SkipLast(1).OfType<Expr.Match>())
                    {
                        if (binding is { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call { Arguments.Count: 4 } project }
                            && !IsWildcard(name) && name.Name == input.Name && HasOrdinaryClosedTryTarget(project)
                            && HasPairOnlyResult(localFunctions[(project.Function, 4)]))
                        {
                            seeded = true;

                            return true;
                        }
                    }
                }

                return false;
            }
            ) && seeded;

            bool HasPairOnlyResult(FunctionDefinition producer)
            {
                if (ReadPairAccumulations(producer) is not
                    { Finish: { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse } } plan)
                {
                    return false;
                }

                return HasOnlyLocalCalls(
                    producer,
                    4,
                    (_, call) =>
                    ReferenceEquals(call, plan.Paired.Skip) || ReferenceEquals(call, plan.Paired.Advance)
                    || ReferenceEquals(call, plan.Plain.Skip) || ReferenceEquals(call, plan.Plain.Advance)
                    || TryFoldSourceConstant(call.Arguments[2], out var seed) && seed is Nil
                );
            }
        }

        private bool TryEmitPairAccumulatorConsumer(FunctionDefinition function)
        {
            if (function.Arity != 4 || !CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable keys, Erlang.Pattern.Variable payload] }],
                        Tail: Erlang.Pattern.Variable tail
                    },
                            Erlang.Pattern.Variable source, Erlang.Pattern.Variable context, Erlang.Pattern.Variable accumulator
                        ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable basis, Expr.Variable selected, var initial, Expr.Variable again] } project,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var none, var ignore] }], Body: Expr.Call skip },
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable found, Erlang.Pattern.Variable remaining] }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable rest, Expr.Variable next, Expr.Variable fixedInput,
                                            Expr.List
                                {
                                    Items: [Expr.Tuple { Items: [Expr.Variable result, Expr.Variable held] }],
                                    Tail: Expr.Variable prior
                                }]
                            } advance
                        }
                            ]
                    }
                },
                {
                    Guard: null, Patterns: [var end, var empty, var unused, Erlang.Pattern.Variable kept],
                    Body: Expr.Variable retained
                },
                {
                    Guard: null, Patterns: [var done, Erlang.Pattern.Variable final, Erlang.Pattern.Variable data, Erlang.Pattern.Variable list],
                    Body: Expr.List { Items: [Expr.Tuple { Items: var output }], Tail: Expr.Variable original }
                }
                ]
                || !DistinctBindings(
                    keys,
                    payload,
                    tail,
                    source,
                    context,
                    accumulator,
                    found,
                    remaining
                )
                || basis.Name != source.Name || again.Name != source.Name || selected.Name != keys.Name
                || !TryFoldSourceConstant(initial, out var nil) || nil is not Nil
                || !IsEmptyListPattern(none) || !IsWildcard(ignore)
                || !HasOrdinaryClosedTryTarget(skip) || skip.Function != function.Name
                || !MatchesVariables(skip.Arguments, [tail, source, context, accumulator])
                || !HasOrdinaryClosedTryTarget(advance) || advance.Function != function.Name
                || rest.Name != tail.Name || next.Name != remaining.Name || fixedInput.Name != context.Name
                || result.Name != found.Name || held.Name != payload.Name || prior.Name != accumulator.Name
                || !IsEmptyListPattern(end) || !IsEmptyListPattern(empty) || !IsEmptyListPattern(done)
                || IsWildcard(kept) || !IndependentVariables([unused], kept) || retained.Name != kept.Name
                || !DistinctBindings(final, data, list) || !MatchesVariables(output, [final, data]) || list.Name != original.Name
                || !HasOrdinaryClosedTryTarget(project) || ReadSplitAccumulator(localFunctions[(project.Function, 4)]) is null
                || !HasPairAccumulationInput(function, advance, skip))
            {
                return false;
            }

            int include = Label();
            int finish = Label();
            int leftover = Label();
            const int frame = 5;
            owner.EmitNonemptyList(0, finish);
            EmitFrameAllocation(4, frame);
            for (int x = 3; x > 0; x--)
            {
                SaveOutgoingX(x, frame - x);
            }

            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 0);
            owner.EmitConstant(nil, 2);
            ReloadOutgoingY(4, 3);
            ReloadOutgoingY(4, 0);
            var at = EmitBranchCall(project, owner.lastEmittedLine);
            // The projected pair's first field is either the empty seed
            // or a cons over a previously proven proper list.
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(IsNil, LabelTag, include);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            EmitSavedAccumulatorTail(
                skip,
                1,
                frame,
                at
            );

            Mark(include);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.EmitTuplePart(0, 1, 1);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(advance, frame, at);

            Mark(finish);
            owner.EmitNilTest(XRegisterTag, 1, leftover);
            owner.MoveToX0(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);
            Mark(leftover);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 4);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitRecordCons(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
