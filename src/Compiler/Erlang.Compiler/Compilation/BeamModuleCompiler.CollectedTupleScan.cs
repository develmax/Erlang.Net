using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CollectedCallExit(
            Expr.Call Acquire,
            Term Input,
            Expr.Call Collect,
            Expr.Call Inspect,
            Expr.Call Finish,
            Atom Kind,
            Atom Tag,
            Term Failure
        );

        // The nested calls following "of" are not protected by the catch.
        // Keep only the first argument and the try tag live through collection.
        private CollectedCallExit? ReadCollectedCallExit(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source], Body: Expr.Try
                    {
                        After: null,
                        Body: Expr.Call { Arguments: [Expr.Call { Arguments: [var input] } acquire] } collect,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable values],
                                Body: Expr.Call { Arguments: [Expr.Call inspect] } finish
                            }],
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom kind },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var reason] },
                                    var stack]
                            }], Body: var failure
                        }]
                    }
                }
                || !DistinctBindings(source, values) || !IsWildcard(reason) || !IsWildcard(stack)
                || !MatchesVariables(inspect.Arguments, source, values)
                || !TryFoldSourceConstant(input, out var seed) || !TryFoldSourceConstant(failure, out var rejected)
                || !TryResolveOrdinaryCallTarget(acquire, out _) || !TryResolveOrdinaryCallTarget(collect, out _)
                || !TryResolveOrdinaryCallTarget(inspect, out _) || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return null;
            }

            return new(
                acquire,
                seed,
                collect,
                inspect,
                finish,
                kind,
                tag,
                rejected
            );
        }

        private bool TryEmitCollectedCallExit(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [var row]
                || ReadCollectedCallExit(row) is not { } plan)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(1, 2);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(plan.Input, 0);
            var at = EmitBranchCall(plan.Acquire, location);
            at = EmitBranchCall(plan.Collect, at);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            Load(0);
            EmitRangeTrim(2, 0);
            at = EmitBranchCall(plan.Inspect, at);
            EmitRetiredBranch(plan.Finish, 0, at);
            EmitMatchedExceptionClass(
                handler,
                1,
                plan.Kind,
                propagate
            );
            owner.EmitCatchTagTest(1, plan.Tag.Name, propagate);
            owner.EmitConstant(plan.Failure, 0);
            owner.EmitFrameReturn(2);
            EmitUncaughtException(propagate);

            return true;
        }

        private bool HasCollectedTupleColumn(FunctionDefinition function, Expr.Call step, int width)
        {
            bool seed = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, step))
                    {
                        return true;
                    }

                    // Only the output of a nil-terminated comprehension reaches
                    // the cursor. Its failure exit raises, never supplies a head.
                    foreach (var row in caller.Clauses)
                    {
                        if (ReadCollectedCallExit(row) is not { } exit || !ReferenceEquals(exit.Inspect, site)
                            || !HasOrdinaryClosedTryTarget(exit.Collect))
                        {
                            continue;
                        }

                        var mapper = localFunctions[(exit.Collect.Function, exit.Collect.Arguments.Count)];
                        if (mapper.HasNilTerminatedMapperResult &&
                            (mapper.RecursiveGenerator is { Items: [Expr.Tuple tuple] } && tuple.Items.Count == width
                            || mapper.Clauses is [{ Body: Expr.ListComprehension { Items: [Expr.Tuple body] } }]
                            && body.Items.Count == width
                            || mapper.Clauses.All(arm => IsTupleSpine(arm.Body, mapper.Name))))
                        {
                            seed = true;

                            return true;
                        }
                    }

                    return false;
                }
            ) && seed;

            bool IsTupleSpine(Expr body, string name) => body switch
            {
                Expr.List { Items: [Expr.Tuple item], Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } tail }
                    => item.Items.Count == width && tail.Function == name,
                Expr.Call { IsListGeneratorSourceFailure: true } => true,
                Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } tail => tail.Function == name,
                Expr.Literal { Value: Nil } or Expr.List { Items: [], Tail: null } => true,
                _ => false
            };
        }

        private bool TryEmitCollectedTupleSearch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable, var empty], Body: var miss },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple tuple], Tail: var ignored
                    }], Body: Expr.Variable result
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable sought, Erlang.Pattern.List
                    {
                        Items: [var skipped], Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.Call step
                }]
                || !IsEmptyListPattern(empty) || !TryFoldSourceConstant(miss, out var absent)
                || ignored is null || !IsWildcard(ignored) || !IsWildcard(skipped) || !DistinctBindings(sought, tail)
                || IsWildcard(key) || result.Name == key.Name || result.Name == VariableScopeNames.Wildcard
                || !IndependentVariables(tuple.Items) || !MatchesVariables(step.Arguments, sought, tail)
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name)
            {
                return false;
            }

            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().Select(item => item.Name).ToArray();
            int compared = Array.IndexOf(fields, key.Name);
            int selected = Array.IndexOf(fields, result.Name);
            if (compared < 0 || selected < 0 || !HasCollectedTupleColumn(function, step, fields.Length))
            {
                return false;
            }

            int retry = Label();
            int done = Label();
            owner.EmitNonemptyList(1, done);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitTuplePart(2, compared, 3);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTuplePart(2, selected, 0);
            owner.instructions.WriteByte(Return);
            Mark(retry);
            EmitPreparedTail(step, location);
            Mark(done);
            owner.EmitLiteralReturn(absent);

            return true;
        }
    }
}
