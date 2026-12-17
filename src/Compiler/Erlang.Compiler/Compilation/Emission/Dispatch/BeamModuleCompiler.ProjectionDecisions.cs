using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectionDecision(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                2 => TryEmitPredicateRecordList(function) || TryEmitDeferredPredicateFields(function) || TryEmitPredicateMatrix(function) || TryEmitRecordProducts(function) || TryEmitProjectedCallbackResult(function) || TryEmitEmptyListDefaults(function),
                3 => TryEmitPairOutcomeBranches(function) || TryEmitOutcomeReduction(function) || TryEmitProjectedSelection(function) || TryEmitZippedPairResults(function),
                1 => TryEmitSingletonOrWrappedList(function) || TryEmitWrappedFieldList(function) || TryEmitConvertedCounter(function) || TryEmitOutcomePredicate(function) || TryEmitProjectedListRecursion(function) || TryEmitGuardedProjectionPair(function) || TryEmitProjectionSwitch(function) || TryEmitNestedAtomResult(function) || TryEmitShortCircuitProjection(function),
                _ => false
            };
        }

        private EntryCall[]? ReadProjectionChain(Expr expression, string input)
        {
            var calls = new List<EntryCall>();
            while (expression is Expr.Call { Arguments: [var inner] } call
                && TryResolveOrdinaryCallTarget(call, out var module))
            {
                calls.Add(new EntryCall(
                    call,
                    module,
                    [],
                    []
                ));
                expression = inner;
            }
            if (calls.Count == 0 || expression is not Expr.Variable value || value.Name != input)
            {
                return null;
            }
            calls.Reverse();

            return calls.ToArray();
        }

        private BeamSourceLocation EmitProjectionChain(EntryCall[] calls, BeamSourceLocation? previous = null)
        {
            var source = previous ?? location;
            foreach (var call in calls)
            {
                EmitEntryCall(call, source);
                source = CallLocation(call.Call, source);
            }

            return source;
        }

        private sealed record ProjectionArm(
            int Slots,
            Action<int, int> Emit,
            bool Identity = false,
            bool SharesFailure = false
        );

        private bool TryEmitProjectionSwitch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case { Value: var expression, Clauses.Count: >= 3 } decision
                }
            ] || IsWildcard(input) || ReadProjectionChain(expression, input.Name) is not { } test)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, ProjectionArm>(AtomDispatchOrder);
            Term? other = null;
            foreach (var branch in decision.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [var pattern] })
                {
                    return false;
                }
                if (IsEffectWildcard(pattern) && ReferenceEquals(branch, decision.Clauses[^1])
                    && branch.Body is Expr.Literal fallback)
                {
                    other = fallback.Value;

                    continue;
                }
                if (pattern is not Erlang.Pattern.Literal { Value: Atom tag }
                    || ReadArm(branch.Body) is not { } plan || !arms.TryAdd(tag, plan))
                {
                    return false;
                }
            }

            bool joined = arms.Values.Any(arm => arm.SharesFailure);
            if (!joined && arms.Values.Count(arm => arm.Identity) < 2 || joined && other is null)
            {
                return false;
            }

            int slots = arms.Values.Max(arm => arm.Slots);
            var labels = new Dictionary<Atom, int>();
            var ordered = new List<(int Label, ProjectionArm Arm)>();
            Atom? identity = arms.FirstOrDefault(row => row.Value.Identity).Key;
            foreach (var (key, arm) in arms.Reverse())
            {
                if (arm.Identity && !key.Equals(identity))
                {
                    continue;
                }
                int target = Label();
                labels.Add(key, target);
                ordered.Add((target, arm));
            }
            int fail = Label();
            EmitGeneralFrame(1, 1, slots);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                slots - 1
            );
            EmitProjectionChain(test);
            EmitAtomMatrixSelection(0, fail, arms.Select(pair =>
                (pair.Key, labels[pair.Value.Identity ? identity! : pair.Key])));
            foreach (var arm in ordered)
            {
                Mark(arm.Label);
                arm.Arm.Emit(slots, fail);
            }
            Mark(fail);
            if (other is null)
            {
                EmitCaseEnd(CaseSourceLocation(decision));
            }
            else
            {
                owner.EmitConstant(other, 0);
                owner.EmitFrameReturn(slots);
            }

            return true;

            ProjectionArm? ReadArm(Expr body)
            {
                if (body is Expr.Variable keep && keep.Name == input.Name)
                {
                    return new(1, (size, _) =>
                    {
                        owner.MoveToX0(YRegisterTag, size - 1);
                        owner.EmitFrameReturn(size);
                    }, Identity: true);
                }
                if (body is Expr.Case
                    {
                        Value: var fetch, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable single], Tail: null }],
                            Body: Expr.Call { Arguments: [Expr.Variable arg] } apply
                        },
                        { Guard: null, Patterns: [var any], Body: Expr.Literal defaultValue }
                ]
                    } && IsEffectWildcard(any) && DistinctBindings(input, single) && arg.Name == single.Name
                    && decision.Clauses[^1] is { Guard: null, Patterns: [var final], Body: Expr.Literal initial }
                    && IsEffectWildcard(final) && defaultValue.Value.Equals(initial.Value)
                    && ReadProjectionChain(fetch, input.Name) is { } project && TryResolveOrdinaryCallTarget(apply, out var method))
                {
                    return new(
                        1,
                        (size, failure) =>
                    {
                        owner.MoveToX0(YRegisterTag, size - 1);
                        EmitFrameInitialization(size - 1, size);
                        var previous = EmitProjectionChain(project);
                        owner.EmitNonemptyList(0, failure);
                        owner.EmitListParts(
                            0,
                            XRegisterTag,
                            1,
                            XRegisterTag,
                            0
                        );
                        owner.EmitNilTest(XRegisterTag, 0, failure);
                        owner.MoveToX0(XRegisterTag, 1);
                        EmitPreparedFrameTail(new EntryCall(
                            apply,
                            method,
                            [],
                            []
                        ), previous, size);
                    },
                        SharesFailure: true
                    );
                }
                if (body is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, var payload] }
                    && ReadProjectionChain(payload, input.Name) is { } read)
                {
                    return new(
                        1,
                        (size, _) =>
                    {
                        owner.MoveToX0(YRegisterTag, size - 1);
                        EmitRangeTrim(size, 0);
                        EmitProjectionChain(read);
                        EmitTaggedRegisterResult(wrapper);
                        owner.EmitFrameReturn(0);
                    }
                    );
                }
                if (ReadProjectionChain(body, input.Name) is { } chain)
                {
                    return new(
                        1,
                        (size, _) =>
                    {
                        owner.MoveToX0(YRegisterTag, size - 1);
                        if (chain.Length > 1)
                        {
                            EmitRangeTrim(size, 0);
                            size = 0;
                        }
                        var previous = EmitProjectionChain(chain[..^1]);
                        EmitPreparedFrameTail(chain[^1], previous, size);
                    }
                    );
                }
                if (body is not Expr.Sequence { Items.Count: >= 2 } sequence)
                {
                    return null;
                }

                Expr[] steps = sequence.Items.ToArray();
                if (steps[^1] is Expr.Variable returned
                    && steps[^2] is Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call assigned }
                    && returned.Name == result.Name && !IsWildcard(result) && result.Name != input.Name)
                {
                    steps = [.. steps.SkipLast(2), assigned];
                    if (steps.OfType<Expr.Match>().Any(m => m.Pattern is Erlang.Pattern.Variable v && v.Name == result.Name))
                    {
                        return null;
                    }
                }
                if (steps.Length < 2 || steps.Length >= FirstReservedXRegister
                    || steps[^1] is not Expr.Call { Arguments: [Expr.Variable self, ..] } finish
                    || self.Name != input.Name || finish.Arguments.Count != steps.Length
                    || !TryResolveOrdinaryCallTarget(finish, out var finishModule))
                {
                    return null;
                }
                var bindings = new Dictionary<string, int>(StringComparer.Ordinal);
                var calls = new List<EntryCall[]>();
                foreach (var item in steps.SkipLast(1))
                {
                    if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var operation }
                        || IsWildcard(bound) || bound.Name == input.Name || !bindings.TryAdd(bound.Name, calls.Count)
                        || ReadProjectionChain(operation, input.Name) is not { } group)
                    {
                        return null;
                    }
                    calls.Add(group);
                }
                var args = new List<(int Destination, int Field)>();
                for (int i = 1; i < finish.Arguments.Count; i++)
                {
                    if (finish.Arguments[i] is not Expr.Variable variable || !bindings.Remove(variable.Name, out int source))
                    {
                        return null;
                    }
                    args.Add((i, source));
                }

                return new(
                    calls.Count,
                    (size, _) =>
                {
                    var previous = location;
                    for (int i = 0; i < calls.Count; ++i)
                    {
                        owner.MoveToX0(YRegisterTag, size - 1);
                        previous = EmitProjectionChain(calls[i], previous);
                        if (i + 1 != calls.Count)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                YRegisterTag,
                                size - 2 - i
                            );
                        }
                    }
                    var registers = new List<(int, int)>();
                    var stack = new List<(int, int)> { (0, size - 1) };
                    foreach (var (destination, source) in args)
                    {
                        if (source == calls.Count - 1)
                        {
                            registers.Add((destination, 0));
                        }
                        else
                        {
                            stack.Add((destination, size - 2 - source));
                        }
                    }
                    owner.EmitOrderedTailMoves(registers, [], stack);
                    EmitPreparedFrameTail(new EntryCall(
                        finish,
                        finishModule,
                        [],
                        []
                    ), previous, size);
                }
                );
            }
        }

        private bool TryEmitNestedAtomResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: var expression, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }], Body: Expr.Case
                            { Value: var fetch, Clauses: [_, _, _, ..] } nested
                        },
                        { Guard: null, Patterns: [var outer], Body: Expr.Literal fallback }
                    ]
                    }
                }
            ] || IsWildcard(input) || !IsEffectWildcard(outer) || ReadProjectionChain(expression, input.Name) is not { } test
                || ReadProjectionChain(fetch, input.Name) is not { } projection
                || nested.Clauses[^1] is not { Guard: null, Patterns: [var inner], Body: Expr.Literal negative }
                || !IsEffectWildcard(inner) || !negative.Value.Equals(fallback.Value)
                || nested.Clauses[0].Body is not Expr.Literal positive)
            {
                return false;
            }

            var keys = new SortedSet<Atom>(AtomDispatchOrder);
            foreach (var clause in nested.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Literal literal }
                    || !positive.Value.Equals(literal.Value) || !keys.Add(key))
                {
                    return false;
                }
            }

            int hit = Label();
            int miss = Label();
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var previous = EmitProjectionChain(test);
            owner.EmitAtomTest(0, tag.Name, miss);
            owner.MoveToX0(YRegisterTag, 0);
            EmitFrameInitialization(0, 1);
            EmitProjectionChain(projection, previous);
            EmitAtomMatrixSelection(0, miss, keys.Select(key => (key, hit)));
            Mark(hit);
            owner.EmitConstant(positive.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(miss);
            owner.EmitConstant(negative.Value, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool ProjectionReturnsBoolean(EntryCall callee)
        {
            if (callee.Module is not null)
            {
                return owner.HasBooleanCallResult(callee.Call, isLocal: false);
            }
            var key = (callee.Call.Function, callee.Call.Arguments.Count);

            return !owner.IsDeclaredNative(key) && localFunctions.TryGetValue(key, out var target)
                && target.Clauses.Count > 0 && target.Clauses.All(row => IsBooleanResult(row.Body)
                    || row.Body is Expr.Call { Module: not null } literal && owner.HasBooleanCallResult(literal, isLocal: false));
        }

        private bool TryEmitShortCircuitProjection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable projected, Value: var initial },
                        Expr.Case
                        {
                            Value: Expr.Binary { Operator: ErlangOperators.OrElse, Left: var left, Right: var right },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                Body: Expr.Literal early
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: var one },
                                        Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: var two },
                                        Expr.Match { Pattern: Erlang.Pattern.Variable third, Value: var three },
                                        Expr.Call { Arguments: [Expr.Variable source, _, _, _] } finish
                                    ]
                                }
                            }
                            ]
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(
                input,
                projected,
                first,
                second,
                third
            ) || source.Name != input.Name
                || ReadProjectionChain(initial, input.Name) is not { } read
                || ReadProjectionChain(left, input.Name) is not { } a || !ProjectionReturnsBoolean(a[^1])
                || ReadProjectionChain(right, projected.Name) is not { } b || !ProjectionReturnsBoolean(b[^1])
                || ReadProjectionChain(one, input.Name) is not { } x || ReadProjectionChain(two, projected.Name) is not { } y
                || ReadProjectionChain(three, input.Name) is not { } z || !TryResolveOrdinaryCallTarget(finish, out var module))
            {
                return false;
            }

            var args = finish.Arguments.OfType<Expr.Variable>().Select(arg => arg.Name).ToArray();
            int i = Array.IndexOf(args, first.Name);
            int j = Array.IndexOf(args, second.Name);
            int k = Array.IndexOf(args, third.Name);
            if (args.Length != 4 || i < 1 || j < 1 || k < 1)
            {
                return false;
            }

            int hit = Label();
            int miss = Label();
            EmitGeneralFrame(1, 1, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            var site = EmitProjectionChain(read);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 2);
            site = EmitProjectionChain(a, site);
            owner.Op(ExactNotEqualTest, LabelTag, hit);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            owner.MoveToX0(YRegisterTag, 1);
            site = EmitProjectionChain(b, site);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, miss);
            Mark(hit);
            owner.EmitConstant(early.Value, 0);
            owner.EmitFrameReturn(3);
            Mark(miss);
            owner.MoveToX0(YRegisterTag, 2);
            site = EmitProjectionChain(x, site);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            site = EmitProjectionChain(y, site);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.MoveToX0(YRegisterTag, 2);
            site = EmitProjectionChain(z, site);
            owner.EmitOrderedTailMoves([(k, 0)], [], [(0, 2), (i, 1), (j, 0)]);
            EmitPreparedFrameTail(new EntryCall(
                finish,
                module,
                [],
                []
            ), site, 3);

            return true;
        }
    }
}
