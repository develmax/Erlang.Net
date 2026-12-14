using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorPump(
            Term Sentinel,
            Expr.Call Finish,
            Expr.Call Producer,
            Atom Restart,
            Expr.Call Repeat,
            Expr.Call Normalize,
            Expr.Call Resume,
            int Width
        );

        // A producer yields {Restart, State} or {{Tag, ...}, State}.
        // Inspect only fields used as selectors and reject unknown returns.
        private int? CursorProductWidth(Expr.Call producer, Atom restart)
        {
            int? width = null;
            bool retry = false;
            var visiting = new HashSet<(string, int)>();
            if (!Visit(producer, false, []) || !retry)
            {
                return null;
            }

            return width;

            bool Visit(Expr expression, bool item, IReadOnlyList<Expr> definitions)
            {
                if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
                {
                    return false;
                }
                switch (expression)
                {
                    case Expr.Sequence sequence when sequence.Items.Count > 0:
                        return Visit(sequence.Items[^1], item, sequence.Items.SkipLast(1).ToArray());
                    case Expr.Case choice:
                        return choice.Clauses.All(row => Visit(row.Body, item, definitions));
                    case Expr.If guard:
                        return guard.Clauses.All(row => Visit(row.Body, item, definitions));
                    case Expr.Variable variable:
                        for (int i = 0; i < definitions.Count; ++i)
                        {
                            if (definitions[i] is Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var assigned }
                                && binding.Name == variable.Name)
                            {
                                return Visit(assigned, item, definitions.Take(i).ToArray());
                            }
                        }

                        return false;
                    case Expr.Call { Module: null, DynamicRemote: false } call when !item
                        && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var local):
                        var key = (local.Name, local.Arity);
                        if (owner.IsDeclaredNative(key))
                        {
                            return false;
                        }
                        if (!visiting.Add(key))
                        {
                            return true;
                        }
                        bool valid = local.Clauses.All(row => Visit(row.Body, false, []));
                        visiting.Remove(key);

                        return valid;
                    case Expr.Tuple { Items: [var payload, _] } when !item:
                        return Visit(payload, true, definitions);
                    case Expr.Literal { Value: Atom tag } when item && tag.Equals(restart):
                        retry = true;

                        return true;
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom }, ..] } tuple when item:
                        width ??= tuple.Items.Count;

                        return width == tuple.Items.Count;
                    default:
                        return false;
                }
            }
        }

        private CursorPump? ReadCursorPump(FunctionDefinition function)
        {
            if (function.Arity != 2 || !CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, 2))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable stack], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.List { Items: [var head], Tail: Expr.Variable prior }]
                    } finish
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable saved],
                    Body: Expr.Case
                    {
                        Value: Expr.Call producer, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom marker },
                                Erlang.Pattern.Variable alternative]
                            }], Body: Expr.Call again
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable key,
                                Erlang.Pattern.Variable rest]
                            }], Body: Expr.Call
                            {
                                Arguments: [
                                    Expr.Call normalize, Expr.List { Items: [Expr.Variable token], Tail: Expr.Variable tail }]
                            } resume
                        }]
                    }
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(stack) || prior.Name != stack.Name
                || !AttributeLiteral.TryNormalizeConstant(head, out var sentinel)
                || !DistinctBindings(input, saved, alternative) || !DistinctBindings(
                    input,
                    saved,
                    key,
                    rest
                )
                || !MatchesVariables(producer.Arguments, input, saved) || !MatchesVariables(again.Arguments, alternative, saved)
                || !MatchesVariables(normalize.Arguments, rest) || token.Name != key.Name || tail.Name != saved.Name
                || new[] { finish, producer, again, normalize, resume }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || CursorProductWidth(producer, marker) is not int width)
            {
                return null;
            }

            return new(
                sentinel,
                finish,
                producer,
                marker,
                again,
                normalize,
                resume,
                width
            );
        }

        private bool TryEmitCursorPump(FunctionDefinition function)
        {
            if (recursiveClosure is not null || ReadCursorPump(function) is not { } plan)
            {
                return false;
            }

            int process = Label();
            int append = Label();
            owner.EmitNilTest(XRegisterTag, 0, process);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.LiteralOperand(plan.Sentinel), 1, 0);
            EmitPreparedTail(plan.Finish, location);
            Mark(process);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            var previous = EmitBranchCall(plan.Producer, location);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, append);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(plan.Restart);
            ReloadOutgoingY(1, 1);
            EmitBranchTail(plan.Repeat, 2, previous);
            Mark(append);
            previous = EmitBranchCall(plan.Normalize, previous);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            EmitBranchTail(plan.Resume, 2, previous);

            return true;
        }

        private bool HasCursorProducts(FunctionDefinition producer, int width)
        {
            if (!CanUseEntryTypeFacts() || producer.Arity != 2 || owner.IsDeclaredNative((producer.Name, 2)))
            {
                return false;
            }

            return HasOnlyLocalCalls(
                producer,
                2,
                (caller, invocation) =>
            {
                if (ReadCursorPump(caller) is not { } plan || plan.Width != width || !ReferenceEquals(plan.Producer, invocation))
                {
                    return false;
                }

                bool seeded = false;
                bool valid = HasOnlyLocalCalls(
                    caller,
                    2,
                    (origin, call) =>
                {
                    if (ReferenceEquals(call, plan.Repeat) || ReferenceEquals(call, plan.Resume))
                    {
                        return true;
                    }

                    seeded = true;

                    return IsNilExpression(call.Arguments[1]);
                }
                );

                return valid && seeded;
            }
            );
        }

        private bool HasProjectedAtomArgument(FunctionDefinition function)
        {
            return function.Arity == 1 && CanUseEntryTypeFacts() && HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
            {
                var source = caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call));
                if (source?.Patterns is not [_, Erlang.Pattern.Variable carried] || IsWildcard(carried))
                {
                    return false;
                }

                return LocalFunctionEntries.Walk(source.Body).OfType<Expr.Case>().Any(choice =>
                    choice.Value is Expr.Variable selector && selector.Name == carried.Name
                    && choice.Clauses.Any(row => row.Patterns is [Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable tag, ..] } tuple]
                    }]
                        && !IsWildcard(tag) && tag.Name != carried.Name && MatchesVariables(call.Arguments, tag)
                        && row.Body is Expr.Case inner && ReferenceEquals(inner.Value, call)
                        && HasCursorProducts(caller, tuple.Items.Count)));
            }
            );
        }
    }
}
