using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A guarded overload can normalize its first parameter before
        // the lookup. Each path uses its own frame. The catch tag reuses
        // a dead argument slot and is released before cleanup runs.
        private bool TryEmitProtectedReceiver(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (3 or 4))
            {
                return false;
            }

            bool normalize = function.Arity == 3;
            Erlang.Pattern.Variable[] prefix;
            Erlang.Pattern.Variable input;
            Erlang.Pattern.Variable context;
            Expr.Case choice;
            Action? setup = null;
            if (normalize)
            {
                if (function.Clauses is not [
                    {
                        Guard: { } tests, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                        Body: Expr.Call { Arguments: [_, _, _, Expr.Literal suffix] } forward
                    } simple,
                    {
                        Guard: { } guard, Patterns: [var alias, Erlang.Pattern.Variable opts, Erlang.Pattern.Variable limit],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Call convert },
                            Expr.Case decision
                        ]
                        }
                    }
                ] || !DistinctBindings(key, a, b) || !HasOrdinaryClosedTryTarget(forward)
                    || !MatchesVariables(
                        forward.Arguments.Take(3).ToArray(),
                        key,
                        a,
                        b
                    )
                    || ReadAliasedMapCell(alias) is not { } field
                    || !DistinctBindings(
                        field.Map,
                        field.Value,
                        opts,
                        limit,
                        converted
                    )
                    || !MatchesVariables(convert.Arguments, field.Map) || !TryResolveOrdinaryCallTarget(convert, out _)
                    || ReadAlternatives(guard, field.Value) is not { } allowed)
                {
                    return false;
                }

                List<byte> checks = [];
                while (tests is Expr.Binary { Operator: ErlangOperators.OrElse } either
                    && ReadEntryTypeGuard(simple, either.Left) is { Register: 0 } type)
                {
                    checks.Add(type.Opcode);
                    tests = either.Right;
                }

                if (checks.Count == 0 || ReadAlternatives(tests, key) is not { } keys)
                {
                    return false;
                }

                prefix = [converted];
                input = opts;
                context = limit;
                choice = decision;
                setup = () =>
                {
                    int selected = Label();
                    int fallback = Label();
                    int accepted = Label();
                    foreach (var opcode in checks)
                    {
                        int more = Label();
                        EmitProjectionTest(opcode, 0, more);
                        owner.Op(Jump, LabelTag, selected);
                        Mark(more);
                    }

                    owner.EmitMembershipSelect(0, fallback, keys.Select(atom => ((Term)atom, selected)));
                    Mark(selected);
                    owner.EmitConstant(suffix.Value, 3);
                    EmitPreparedTail(forward, location);
                    Mark(fallback);
                    EmitProjectionTest(IsMap, 0, failure);
                    EmitKnownMapFields(
                        XRegisterTag,
                        0,
                        failure,
                        (field.Key, XRegisterTag, 3)
                    );
                    owner.EmitMembershipSelect(3, failure, allowed.Select(atom => ((Term)atom, accepted)));
                    Mark(accepted);
                    EmitFrameAllocation(3, 4);
                    EmitFrameInitialization(0, 2);
                    SaveOutgoingX(2, 2);
                    SaveOutgoingX(1, 3);
                    EmitBranchCall(convert, location);
                    SaveOutgoingX(0, 1);
                    ReloadOutgoingY(3, 0);
                    owner.InitStackSlot(3);
                };
            }
            else
            {
                if (function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable options, Erlang.Pattern.Variable last
                ], Body: Expr.Case selection
                    }] || !DistinctBindings(
                        first,
                        second,
                        options,
                        last
                    ))
                {
                    return false;
                }

                prefix = [first, second];
                input = options;
                context = last;
                choice = selection;
            }

            if (choice is not
                {
                    Value: Expr.Call select, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom fixedTarget }, Erlang.Pattern.Variable payload
                ]
                        }], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable acquired, Value: Expr.Call start },
                    Expr.Match { Pattern: Erlang.Pattern.Variable answer, Value: Expr.Catch { Operand: Expr.Call execute } },
                    Expr.Match { Pattern: var unused, Value: Expr.Call stop },
                    Expr.Case
                            {
                                Value: Expr.Variable examined, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                            Erlang.Pattern.Literal { Value: Atom pass }, Erlang.Pattern.Variable ok
                        ]
                                    }], Body: Expr.Tuple { Items: [Expr.Literal identity, Expr.Variable same] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal cause
                        ]
                                    }], Body: Expr.Call { Arguments: [Expr.Literal reason] } failureCall
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                            Erlang.Pattern.Literal { Value: Atom caught }, Erlang.Pattern.Variable message
                        ]
                                    }], Body: Expr.Call propagate
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable returned }
                    ]
                            }
                ]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Variable dynamicTarget, Erlang.Pattern.Variable argument
                ]
                        }], Body: Expr.Call apply
                    }
            ]
                } || !IsEffectWildcard(unused) || examined.Name != answer.Name || !pass.Equals(identity.Value)
                || other.Name != returned.Name || same.Name != ok.Name || pass.Equals(caught) || pass.Equals(tag) || tag.Equals(caught)
                || !MatchesVariables(select.Arguments, input) || !MatchesVariables(start.Arguments, context)
                || !MatchesVariables(execute.Arguments, [.. prefix, payload, acquired]) || !MatchesVariables(stop.Arguments, acquired)
                || !MatchesVariables(propagate.Arguments, message) || !HasOrdinaryClosedTryTarget(execute)
                || !TryResolveOrdinaryCallTarget(start, out _) || !TryResolveOrdinaryCallTarget(select, out _)
                || !TryResolveOrdinaryCallTarget(stop, out _) || !owner.ResolvesErlangBif(failureCall) || !owner.ResolvesErlangBif(propagate)
                || !IsControlTransfer(failureCall.Function, 1) || !IsControlTransfer(propagate.Function, 1)
                || ReadAppliedMember(apply, dynamicTarget, [.. prefix, argument, context]) is not { } method)
            {
                return false;
            }

            var bound = function.Clauses[^1].Patterns.OfType<Erlang.Pattern.Variable>().ToList();
            if (normalize)
            {
                var cell = ReadAliasedMapCell(function.Clauses[^1].Patterns[0])!.Value;
                bound.AddRange([cell.Map, cell.Value, prefix[0]]);
            }

            if (!DistinctBindings([.. bound, dynamicTarget, argument])
                || !DistinctBindings([.. bound, payload, acquired, answer, ok])
                || !DistinctBindings([.. bound, payload, acquired, answer, message])
                || !DistinctBindings([.. bound, payload, acquired, answer, other]))
            {
                return false;
            }

            int size = function.Arity + 1;
            int token = size - 1;
            int resource = normalize ? 2 : 0;
            int offset = normalize ? 0 : 1;
            int invalid = Label();
            int direct = Label();
            int handler = Label();
            int failed = Label();
            int throwValue = Label();
            int done = Label();
            if (setup is not null)
            {
                setup();
            }
            else
            {
                EmitFrameAllocation(4, size);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                SaveOutgoingX(3, 4);
                owner.MoveToX0(XRegisterTag, 2);
            }

            var previous = EmitBranchCall(select, location);
            owner.EmitTupleCheck(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, offset);
            owner.EmitAtomTest(1, fixedTarget.Name, direct);
            ReloadOutgoingY(normalize ? 2 : 4, 0);
            owner.InitStackSlot(normalize ? 2 : 4);
            previous = EmitBranchCall(start, previous);
            SaveOutgoingX(0, resource);
            owner.Op(CatchEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            for (int i = 0; i < prefix.Length; i++)
            {
                ReloadOutgoingY(offset + i, prefix.Length - i);
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                prefix.Length + 1
            );
            ReloadOutgoingY(offset + prefix.Length, 0);
            EmitFrameInitialization(offset, offset + prefix.Length + 1);
            previous = EmitBranchCall(execute, previous);
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, token);
            SaveOutgoingX(0, token);
            ReloadOutgoingY(resource, 0);
            owner.InitStackSlot(resource);
            previous = EmitBranchCall(stop, previous);
            owner.Op(IsTuple, LabelTag, done);
            owner.Operand(YRegisterTag, token);
            owner.Op(TestArity, LabelTag, done);
            owner.Operand(YRegisterTag, token);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitSavedTuplePart(
                token,
                0,
                XRegisterTag,
                0
            );
            EmitSavedTuplePart(
                token,
                1,
                XRegisterTag,
                1
            );
            owner.EmitMembershipSelect(
                0,
                done,
                new[] { (tag, failed), (caught, throwValue) }
                .OrderBy(item => item.Item1, AtomDispatchOrder).Select(item => ((Term)item.Item1, item.Item2))
            );
            Mark(failed);
            EmitColumnComparison(1, cause.Value, done);
            owner.EmitConstant(reason.Value, 0);
            EmitBranchTail(failureCall, size, previous);
            Mark(throwValue);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchTail(propagate, size, previous);
            Mark(done);
            ReloadOutgoingY(token, 0);
            owner.EmitFrameReturn(size);
            Mark(direct);
            if (!normalize)
            {
                ReloadOutgoingY(1, 2);
            }

            ReloadOutgoingY(normalize ? 2 : 4, function.Arity - 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                function.Arity
            );
            ReloadOutgoingY(normalize ? 0 : 2, 1);
            owner.EmitConstant(method, function.Arity + 1);
            ReloadOutgoingY(offset + prefix.Length, 0);
            EmitAppliedTail(apply, function.Arity, size);
            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;

            static Atom[]? ReadAlternatives(Expr test, Erlang.Pattern.Variable source)
            {
                if (test is Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable x, Right: Expr.Literal { Value: Atom a } },
                        Right: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable y, Right: Expr.Literal { Value: Atom b } }
                    } && source.Name == x.Name && source.Name == y.Name && !a.Equals(b))
                {
                    return new[] { a, b }.OrderBy(atom => atom, AtomDispatchOrder).ToArray();
                }

                return null;
            }
        }
    }
}
