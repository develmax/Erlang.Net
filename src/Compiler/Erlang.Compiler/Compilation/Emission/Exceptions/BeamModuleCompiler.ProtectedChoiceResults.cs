using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedChoice(
            Atom? Selector,
            EntryCall[] Convert,
            Expr.Try Attempt,
            Expr.Call Invoke,
            Term Initial,
            Term Default,
            Atom Category,
            Atom Tag,
            int Width
        );

        private ProtectedChoice? ReadProtectedChoice(Clause clause)
        {
            if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Variable callback, var selector, var source] })
            {
                return null;
            }

            Atom? match;
            Erlang.Pattern.Variable input;
            if (selector is Erlang.Pattern.Literal { Value: Atom tag } && source is Erlang.Pattern.Variable data)
            {
                match = tag;
                input = data;
            }
            else if (selector is Erlang.Pattern.Variable other && IsEffectWildcard(source))
            {
                match = null;
                input = other;
            }
            else
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, callback, input))
            {
                return null;
            }

            Expr body = clause.Body;
            EntryCall[] convert = [];
            if (body is Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var conversion }, var final]
                })
            {
                if (!BindOnce(names, bound) || ReadProjectionChain(conversion, input.Name) is not { } chain)
                {
                    return null;
                }

                body = final;
                input = bound;
                convert = chain;
            }

            if (body is not Expr.Try
                {
                    After: null, Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable first, var initial, Expr.Variable last]
                    } apply,
                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Literal equal], Body: var failed }],
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Literal { Value: Atom category }, AliasPattern alias, var stack]
                            }],
                            Body: Expr.Variable result
                        }]
                } attempt
                || !TryReadPatternAlias(alias, out var captured, out var shape)
                || shape is not Erlang.Pattern.Tuple tuple || !HasTupleTag(tuple, out var success)
                || !tuple.Items.Skip(1).All(IsEffectWildcard) || !IsEffectWildcard(stack)
                || !BindOnce(names, captured) || result.Name != captured.Name
                || !TryResolveOrdinaryCallTarget(apply, out var module)
                || !TryFoldSourceConstant(initial, out var constant) || !constant.Equals(equal.Value)
                || !TryFoldSourceConstant(failed, out var fallback)
                || first.Name != callback.Name || last.Name != input.Name)
            {
                return null;
            }

            return new(
                match,
                convert,
                attempt,
                apply with { Module = module },
                constant,
                fallback,
                category,
                success,
                tuple.Items.Count
            );
        }

        // Expand each local forwarding definition once. This avoids exponential
        // re-traversal of shared callees, does not recurse on the C# call stack,
        // and rejects a forwarding cycle with no independently proved return.
        private bool ProvesProtectedChoiceResult(Expr.Call query, Atom tag, Term fallback)
        {
            var visited = new HashSet<(string Name, int Arity)>();
            var pending = new Stack<Expr.Call>();
            pending.Push(query);
            bool sawReturn = false;
            while (pending.TryPop(out var call))
            {
                if (!HasOrdinaryClosedTryTarget(call))
                {
                    return false;
                }

                var key = (call.Function, call.Arguments.Count);
                if (!visited.Add(key))
                {
                    continue;
                }

                var definition = localFunctions[key];
                if (definition.Clauses.Count == 0)
                {
                    return false;
                }

                foreach (var clause in definition.Clauses)
                {
                    if (clause.Body is Expr.Call forwarded)
                    {
                        pending.Push(forwarded);
                    }
                    else if (ReadProtectedChoice(clause) is { Width: 2 } plan && plan.Tag.Name == tag.Name
                        && plan.Default.Equals(fallback))
                    {
                        sawReturn = true;
                    }
                    else
                    {
                        return false;
                    }
                }
            }

            return sawReturn;
        }

        private bool TryEmitProtectedChoiceResults(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses.Count < 3
                || ReadProtectedChoice(function.Clauses[^1]) is not { Selector: null } fallback)
            {
                return false;
            }

            var keys = new SortedDictionary<Atom, ProtectedChoice>(AtomDispatchOrder);
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadProtectedChoice(clause) is not { Selector: { } key } row || !keys.TryAdd(key, row))
                {
                    return false;
                }
            }

            var arms = keys.Values.Reverse().Append(fallback).ToArray();
            var entry = new int[arms.Length];
            var caught = new int[arms.Length];
            var propagate = new int[arms.Length];
            var success = new int[arms.Length];
            var invalid = new int[arms.Length];

            // Share return and rejection blocks only where the frames agree.
            int start = 0;
            for (int i = 0; i < arms.Length; i++)
            {
                entry[i] = Label();
                bool last = i + 1 == arms.Length || !CanJoin(arms[i], arms[i + 1]);
                bool shared = last && start < i;
                int join = shared ? Label() : 0;
                caught[i] = Label();
                if (!last)
                {
                    continue;
                }

                int reject = Label();
                for (int j = start; j <= i; j++)
                {
                    success[j] = join;
                    propagate[j] = reject;
                }

                start = i + 1;
            }

            for (int i = 0; i < arms.Length; i++)
            {
                invalid[i] = Label();
            }

            EmitAtomMatrixSelection(1, entry[^1], arms.SkipLast(1).Select((arm, i) => (arm.Selector!, entry[i])).Reverse());
            for (int i = 0; i < arms.Length; i++)
            {
                var arm = arms[i];
                Mark(entry[i]);
                int source = arm.Selector is null ? 1 : 2;
                int handler = arm.Convert.Length == 0 ? 0 : 1;
                int frame = handler + 1;
                EmitFrameAllocation(source + 1, frame);
                var at = location;
                if (handler != 0)
                {
                    EmitFrameInitialization(handler, frame);
                    SaveOutgoingX(0, 0);
                    owner.MoveToX0(XRegisterTag, source);
                    at = EmitProjectionChain(arm.Convert);
                }

                owner.Op(TryEnter, YRegisterTag, handler);
                owner.Operand(LabelTag, caught[i]);
                if (handler == 0 && source == 1)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                }

                owner.EmitConstant(arm.Initial, 1);
                if (handler != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    ReloadOutgoingY(0, 0);
                    EmitFrameInitialization(0, 1);
                }

                EmitBranchCall(arm.Invoke, at);
                owner.Op(TryEnd, YRegisterTag, handler);
                owner.Op(ExactEqualTest, LabelTag, invalid[i]);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(arm.Initial);
                bool shared = i + 1 < arms.Length && propagate[i] == propagate[i + 1];
                if (shared)
                {
                    owner.Op(Jump, LabelTag, success[i]);
                }
                else
                {
                    if (success[i] != 0)
                    {
                        Mark(success[i]);
                    }

                    owner.EmitConstant(arm.Default, 0);
                    owner.EmitFrameReturn(frame);
                }

                Mark(caught[i]);
                owner.Op(TryCase, YRegisterTag, handler);
                owner.Op(ExactEqualTest, LabelTag, propagate[i]);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(arm.Category);
                owner.EmitRecordTest(
                    propagate[i],
                    XRegisterTag,
                    1,
                    arm.Tag,
                    arm.Width
                );
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitFrameReturn(frame);
                if (!shared)
                {
                    Mark(propagate[i]);
                    owner.Op(Raise, XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                }
            }

            for (int i = 0; i < arms.Length; i++)
            {
                var attempt = arms[i].Attempt;
                Mark(invalid[i]);
                if (attempt.SourceLine != 0)
                {
                    owner.EmitLine(new(attempt.PreprocessorFile ?? location.File, attempt.SourceLine));
                }

                owner.Op(TryCaseEnd, XRegisterTag, 0);
            }

            return true;

            static bool CanJoin(ProtectedChoice left, ProtectedChoice right) =>
                (left.Convert.Length == 0) == (right.Convert.Length == 0)
                && left.Default.Equals(right.Default);
        }
    }
}
