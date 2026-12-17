using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Prove the callback arity across *all* incoming call sites. A
        // variable passed under a binder is followed only for an immediate
        // nullary closure whose entire body is the forwarding expression.
        private bool HasDirectCallbackArity(FunctionDefinition root, int position, int arity)
        {
            var visited = new HashSet<(string, int, int)>();
            bool grounded = false;

            return Prove(root, position) && grounded;

            bool Prove(FunctionDefinition target, int column)
            {
                if (!visited.Add((target.Name, target.Arity, column)))
                {
                    return true;
                }

                return !owner.IsDeclaredNative((target.Name, target.Arity))
                    && HasOnlyLocalCalls(
                        target,
                        target.Arity,
                        (caller, site) =>
                {
                    if (site.Arguments[column] is Expr.Fun { Clauses.Count: > 0 } direct)
                    {
                        grounded = true;

                        return direct.Clauses.All(arm => arm.Patterns.Count == arity);
                    }

                    if (site.Arguments[column] is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }

                    foreach (var arm in caller.Clauses)
                    {
                        if (!HasUnshadowedInvocation(arm, site)
                            && !(arm.Body is Expr.Call forward && forward.Arguments.OfType<Expr.Fun>().Any(callback =>
                                callback.SelfName != variable.Name && callback.Clauses is [{ Patterns: [], Guard: null, Body: var body }]
                                && ReferenceEquals(body, site))))
                        {
                            continue;
                        }

                        // A successful match to a literal closure dominates
                        // the following call, including a bound-variable match.
                        if (arm.Body is Expr.Sequence { Items: [.., var tail] } sequence && ReferenceEquals(tail, site)
                            && sequence.Items.SkipLast(1).Any(step => step is Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable binding,
                                Value: Expr.Fun { Clauses.Count: > 0 } callback
                            } && binding.Name == variable.Name && callback.Clauses.All(c => c.Patterns.Count == arity)))
                        {
                            grounded = true;

                            return true;
                        }

                        int source = Array.FindIndex(arm.Patterns.ToArray(), p => p is Erlang.Pattern.Variable input && input.Name == variable.Name);

                        return source >= 0 && Prove(caller, source);
                    }

                    return false;
                }
                    );
            }
        }

        private void EmitKnownCallback(Expr.Apply apply, BeamSourceLocation previous)
        {
            owner.EmitArithmeticLine(apply.SourceLine, ref previous);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, apply.Arguments.Count);
            owner.EmitTypedRegister(apply.Arguments.Count, FunTypeBits);
        }

        private static Atom? ReadUnchangedPair(Clause branch, HashSet<string> bound)
        {
            if (branch is not { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable returned }
                || !TryReadPatternAlias(alias, out var variable, out var shape)
                || variable.Name != returned.Name || !DistinctBindings(variable) || bound.Contains(variable.Name)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var payload] }
                || !IsEffectWildcard(payload))
            {
                return null;
            }

            return key;
        }

        private void EmitSelectedPair(
            Atom first,
            int success,
            Atom second,
            int failure,
            int invalid
        )
        {
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, invalid, new[] { (first, success), (second, failure) }.OrderBy(pair => pair.Item1, AtomDispatchOrder));
            Mark(success);
        }

        private bool TryEmitProtectedPairRelease(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Arity != 3 || function.IsInlineFailure
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c] } row]
                || !DistinctBindings(a, b, c))
            {
                return false;
            }

            var names = new HashSet<string>([a.Name, b.Name, c.Name], StringComparer.Ordinal);
            if (ReadPairInspection(row.Body, names) is not
                {
                    Read.Arguments: [Expr.Variable input, var options],
                    Body: Expr.Try { Clauses: [], Catches: [], After: { } cleanup } attempt
                } pair
                || !AttributeLiteral.TryNormalizeConstant(options, out var settings)
                || ReadUnchangedPair(pair.Otherwise, names) is not { } rejected || rejected.Equals(pair.Tag))
            {
                return false;
            }

            Atom? expected = null;
            if (cleanup is Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom required }, Value: var checkedCall })
            {
                expected = required;
                cleanup = checkedCall;
            }
            if (cleanup is not Expr.Call release || !MatchesVariables(release.Arguments, pair.Value)
                || !TryResolveOrdinaryCallTarget(release, out var cm))
            {
                return false;
            }

            var resource = pair.Value;
            Action<BeamSourceLocation, int, int, int, int>? emit = null;
            Expr.Case? protectedCase = null;
            if (input.Name == c.Name && attempt.Body is Expr.Call { Arguments: [Expr.Fun { SelfName: null } action, ..] } invoke
                && MatchesVariables(invoke.Arguments.Skip(1).ToArray(), a, b) && TryResolveOrdinaryCallTarget(invoke, out var target)
                && parentFunction is not null && !variables.ContainsKey(resource.Name))
            {
                var scope = names.ToDictionary(n => n, _ => (Term)Nil.Value, StringComparer.Ordinal);
                if (!ClosureCaptures.Capture(action, scope).Keys.ToHashSet().SetEquals([resource.Name])
                    || action.Clauses[0].Patterns.Count + 1 > BeamWire.MaximumArity)
                {
                    return false;
                }

                emit = (
                    previous,
                    _,
                    _,
                    _,
                    _
                ) =>
                {
                    variables.Add(resource.Name, 0);
                    EmitGeneralClosure(action);
                    variables.Remove(resource.Name);
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(2, 2);
                    owner.EmitSlotKills([1, 2]);
                    EmitBranchCall(invoke with { Module = target }, previous);
                    SaveOutgoingX(0, 2);
                };
            }
            else if (input.Name == b.Name && attempt.Body is Expr.Case selected && HasDirectCallbackArity(function, 0, 2))
            {
                protectedCase = selected;
                emit = ReadAcquiredCallbackBranch(
                    selected,
                    resource,
                    a,
                    c,
                    names
                );
            }

            if (emit is null)
            {
                return false;
            }

            int success = Label();
            int consume = protectedCase is null ? 0 : Label();
            int pass = protectedCase is null ? 0 : Label();
            int join = protectedCase is null ? 0 : Label();
            int handler = Label();
            int other = Label();
            int normalFailure = expected is null ? 0 : Label();
            int caughtFailure = expected is null ? 0 : Label();
            int caseFailure = protectedCase is null ? 0 : Label();
            int invalid = Label();
            EmitFrameAllocation(3, 4);
            owner.EmitSlotKills([0, 3]);
            if (input.Name == c.Name)
            {
                SaveOutgoingX(0, 1);
                SaveOutgoingX(1, 2);
                owner.EmitConstant(settings, 1);
                owner.MoveToX0(XRegisterTag, 2);
            }
            else
            {
                SaveOutgoingX(2, 1);
                SaveOutgoingX(0, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(settings, 1);
            }
            var at = EmitBranchCall(pair.Read, location);
            EmitSelectedPair(
                pair.Tag,
                success,
                rejected,
                other,
                invalid
            );
            EmitRangeProjection(0, 1, 0);
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            emit(
                at,
                consume,
                pass,
                join,
                caseFailure
            );
            owner.Op(TryEnd, YRegisterTag, 3);

            // Neither copy of after belongs to the protected region.
            // Normal return retains just one value, exceptional return needs
            // both the exception reason and raw stack trace.
            ReloadOutgoingY(0, 0);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            var closed = EmitBranchCall(release with { Module = cm }, at);
            if (expected is not null)
            {
                owner.EmitAtomTest(0, expected.Name, normalFailure);
            }
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 3);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(2, 3);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 2);
            EmitBranchCall(release with { Module = cm }, expected is null ? at : closed);
            if (expected is not null)
            {
                owner.EmitAtomTest(0, expected.Name, caughtFailure);
            }
            owner.Op(Raise, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            Mark(other);
            owner.EmitFrameReturn(4);
            if (expected is not null)
            {
                foreach (int targetLabel in new[] { normalFailure, caughtFailure })
                {
                    Mark(targetLabel);
                    owner.EmitLine(new(attempt.PreprocessorFile ?? location.File, attempt.SourceLine));
                    owner.Op(BadMatch, XRegisterTag, 0);
                }
            }
            if (protectedCase is not null)
            {
                EmitBooleanCaseFailure(caseFailure, CaseSourceLocation(protectedCase));
            }
            EmitBooleanCaseFailure(invalid, CaseSourceLocation((Expr.Case)row.Body));

            return true;
        }

        private Action<BeamSourceLocation, int, int, int, int>? ReadAcquiredCallbackBranch(
            Expr.Case selected,
            Erlang.Pattern.Variable resource,
            Erlang.Pattern.Variable callback,
            Erlang.Pattern.Variable input,
            HashSet<string> names
        )
        {
            if (selected is not
                {
                    Value: Expr.Call read,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [
                                Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable first, Erlang.Pattern.Variable last]
                        }
                            ],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable argument, Value: Expr.Call convert },
                                    Expr.Apply { Function: Expr.Variable invoke, Arguments: [Expr.Variable file, Expr.Variable data] } apply
                                ]
                        }
                    },
                        var other
                    ]
                }
                || !BindOnce(
                    names,
                    first,
                    last,
                    argument
                )
                || !MatchesVariables(read.Arguments, resource, input) || !HasOrdinaryClosedTryTarget(read)
                || invoke.Name != callback.Name || file.Name != resource.Name || data.Name != argument.Name
                || ReadUnchangedPair(other, names) is not { } fail
                || ReadEntryCall(convert, [VariableScopeNames.Wildcard, first.Name, last.Name]) is not
                { Moves.Count: 0, Constants: [(0, var prefix), ..] } create
                || !localFunctions[(read.Function, read.Arguments.Count)].Clauses.All(row => Covered(row.Body)))
            {
                return null;
            }

            return (
                at,
                positive,
                negative,
                join,
                failure
            ) =>
            {
                ReloadOutgoingY(1, 1);
                owner.EmitSlotKills([1]);
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(read, at);
                SaveOutgoingX(0, 1);
                owner.instructions.WriteByte(SelectTupleArity);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(LabelTag, failure);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(LabelTag, negative);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.Operand(LabelTag, positive);

                Mark(positive);
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitTuplePart(0, 2, 2);
                owner.EmitOrderedTailMoves([], create.Constants.Skip(1).ToList());
                owner.EmitSlotKills([1]);
                owner.EmitConstant(prefix, 0);
                at = EmitBranchCall(convert with { Module = create.Module }, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(2, 2);
                owner.EmitSlotKills([2]);
                ReloadOutgoingY(0, 0);
                EmitKnownCallback(apply, at);
                SaveOutgoingX(0, 2);
                JumpTo(join);
                Mark(negative);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                Mark(join);
            };

            bool Covered(Expr expression) => expression switch
            {
                Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, _, _] } => tag.Equals(key),
                Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, _] } => fail.Equals(key),
                Expr.Literal { Value: TupleTerm tuple } => tuple.Items.Count is 2 or 3
                    && (tuple.Items.Count == 2 ? fail : tag).Equals(tuple.Items[0]),
                Expr.Sequence { Items: [.., var tail] } => Covered(tail),
                Expr.Try { Clauses.Count: > 0 } attempt => attempt.Clauses.Concat(attempt.Catches).All(arm => Covered(arm.Body)),
                Expr.Maybe { Items: [.., var result], Clauses.Count: > 0 } guarded => Covered(result)
                    && guarded.Clauses.All(arm => Covered(arm.Body) || ReadUnchangedPair(arm, names)?.Equals(fail) == true),
                Expr.Case branch => branch.Clauses.All(arm => Covered(arm.Body)),
                _ => false
            };
        }
    }
}
