using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        private static long? TermOrderLowerBound(Integer limit) =>
            limit.Value >= long.MinValue && limit.Value <= long.MaxValue ? (long)limit.Value : null;

        private sealed record NestedMapTransform(
            Atom Outer,
            Atom Inner,
            Atom Label,
            Expr.Call Call,
            Atom Class,
            Atom Reason,
            Term Default
        );

        private NestedMapTransform? ReadNestedMapTransform(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [AliasPattern root, AliasPattern tail], Guard: Expr.Call check,
                    Body: Expr.Try
                    {
                        Clauses: [], After: null, Body: Expr.Map
                        {
                            Base: Expr.Variable source, Fields: [
                                {
                                    Exact: true, Key: Expr.Literal { Value: Atom outerKey }, Value: Expr.Tuple
                                    {
                                        Items: [
                            Expr.Literal { Value: Atom tag }, Expr.Map
                                        {
                                            Base: Expr.Variable target, Fields: [
                                                {
                                                    Exact: true, Key: Expr.Literal { Value: Atom innerKey },
                                                    Value: Expr.Call { Arguments: [Expr.Variable argument, Expr.Variable list] } transform
                                                }]
                                        }]
                                    }
                                }]
                        },
                        Catches: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom kind },
                                Pattern.Tuple { Items: [Pattern.Literal { Value: Atom reason }, Pattern.Variable result] }, var trace]
                            }],
                            Body: Expr.Variable detail
                        },
                        { Guard: null, Patterns: [Pattern.Tuple { Items: [var c, var e, var stack] }], Body: Expr.Literal fallback }]
                    }
                },
                { Guard: null, Patterns: [Pattern.Variable other, var ignored], Body: Expr.Variable identity }]
                || !DistinctBindings(other) || !IsWildcard(ignored) || other.Name != identity.Name
                || !TryReadPatternAlias(root, out var outer, out var eventShape)
                || eventShape is not MapPattern
                {
                    Fields: [
                        {
                            Key: Expr.Literal { Value: Atom key },
                            Value: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom label }, AliasPattern nested] }
                        }]
                }
                || !TryReadPatternAlias(nested, out var inner, out var payload)
                || payload is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: Pattern.Variable value }] }
                || !TryReadPatternAlias(tail, out var sequence, out var shape)
                || shape is not Pattern.List { Items: [var head], Tail: { } rest } || !IsWildcard(head) || !IsWildcard(rest)
                || !DistinctBindings(
                    outer,
                    inner,
                    sequence,
                    value,
                    result
                ) || !IsTypeCheck(check, AutoImportNames.IsList, value.Name)
                || outer.Name != source.Name || inner.Name != target.Name || key.Name != outerKey.Name || field.Name != innerKey.Name
                || label.Name != tag.Name || argument.Name != value.Name || list.Name != sequence.Name || detail.Name != result.Name
                || !TryResolveOrdinaryCallTarget(transform, out _) || !Fresh([trace], result)
                || !Fresh([c, e, stack], null))
            {
                return null;
            }

            return new(
                key,
                field,
                label,
                transform,
                kind,
                reason,
                fallback.Value
            );

            bool Fresh(Pattern[] items, Pattern.Variable? extra)
            {
                var names = new HashSet<string>(StringComparer.Ordinal) { outer.Name, inner.Name, sequence.Name, value.Name };
                if (extra is not null)
                {
                    names.Add(extra.Name);
                }

                return items.All(p => p is Erlang.Pattern.Any || IsWildcard(p) || p is Pattern.Variable v && names.Add(v.Name));
            }
        }

        private bool TryEmitGuardedMapTransforms(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Arity != 2 || owner.IsDeclaredNative((function.Name, 2)) || function.IsInlineFailure)
            {
                return false;
            }

            if (ReadNestedMapTransform(function) is { } plan)
            {
                int caught = Label();
                int fallback = Label();
                int untouched = Label();
                EmitMapTypeTest(0, untouched);
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    untouched,
                    (plan.Outer, XRegisterTag, 2)
                );
                owner.EmitCatchTagTest(2, plan.Label.Name, untouched);
                owner.EmitTuplePart(2, 1, 2);
                EmitMapTypeTest(2, untouched);
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    untouched,
                    (plan.Inner, XRegisterTag, 3)
                );
                owner.EmitNonemptyList(1, untouched);
                owner.Op(IsList, LabelTag, untouched);
                owner.Operand(XRegisterTag, 3);
                EmitFrameAllocation(4, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                owner.Op(TryEnter, YRegisterTag, 2);
                owner.Operand(LabelTag, caught);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(plan.Call, location);
                Update(0, plan.Inner);
                EmitTaggedRegisterResult(plan.Label);
                Update(1, plan.Outer);
                owner.Op(TryEnd, YRegisterTag, 2);
                owner.EmitFrameReturn(3);
                Mark(caught);
                owner.Op(TryCase, YRegisterTag, 2);
                owner.EmitAtomTest(
                    0,
                    plan.Class.Name,
                    fallback,
                    AtomTypeBits
                );
                owner.EmitCatchTagTest(1, plan.Reason.Name, fallback);
                owner.EmitTuplePart(1, 1, 0);
                owner.EmitFrameReturn(3);
                Mark(fallback);
                owner.EmitConstant(plan.Default, 0);
                owner.EmitFrameReturn(3);
                Mark(untouched);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is [
                {
                    Patterns: [Pattern.Variable input, Pattern.Variable options], Guard: Expr.Call guard,
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable x, Expr.Variable y] } next
                },
                    _]
                && DistinctBindings(input, options) && x.Name == input.Name && y.Name == options.Name
                && IsTypeCheck(guard, AutoImportNames.IsList, input.Name) && entries.ContainsKey((next.Function, 2))
                && HasOnlyLocalCalls(function, 2, (caller, site) =>
                    ReadNestedMapTransform(caller) is { } parent && ReferenceEquals(site, parent.Call)))
            {
                EmitPreparedTail(next, location);

                return true;
            }

            return TryEmitGuardedPairReplacement(function) || TryEmitMatchedTupleCall(function);

            void Update(int slot, Atom key)
            {
                EmitMapInstruction(
                    true,
                    0,
                    slot,
                    1,
                    1,
                    sourceTag: YRegisterTag
                );
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, 0);
            }
        }

        private bool TryEmitMatchedTupleCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] },
                    Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable same, Pattern.Variable tail] }],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Variable returned, Expr.Variable reused,
                        Expr.Call { Arguments: [Expr.Variable arg, Expr.Variable last] } call]
                    }
                },
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }, var any], Body: Expr.Call one },
                { Guard: null, Patterns: [var left, var right], Body: Expr.Call two }]
                || !DistinctBindings(
                    first,
                    second,
                    a,
                    tail
                ) || first.Name != same.Name || first.Name != reused.Name
                || returned.Name != a.Name || second.Name != arg.Name || last.Name != tail.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || !IsWildcard(any) || !IsWildcard(left) || !IsWildcard(right)
                || ReadStackFreeThrow(one) is not { Arguments: [_, var reasonA, _] } raiseA
                || ReadStackFreeThrow(two) is not { Arguments: [_, var reasonB, _] } raiseB
                || !AttributeLiteral.TryNormalizeConstant(reasonA, out Term oneReason)
                || !AttributeLiteral.TryNormalizeConstant(reasonB, out Term twoReason)
                || !HasOnlyLocalCalls(function, 2, (_, site) => site.Arguments[1] is Expr.Tuple { Items.Count: 3 }))
            {
                return false;
            }

            int literal = Label();
            int fallback = Label();
            owner.Op(IsTuple, LabelTag, literal);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(1, 0, 3);
            owner.EmitTuplePart(1, 1, 4);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            owner.EmitTuplePart(1, 2, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(call, location);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(literal);
            owner.EmitAtomTest(0, atom.Name, fallback);
            Raise(raiseA, oneReason);
            Mark(fallback);
            Raise(raiseB, twoReason);

            return true;

            void Raise(Expr.Call error, Term reason)
            {
                owner.EmitConstant(reason, 1);
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitPreparedTail(error, location);
            }
        }

        private bool TryEmitGuardedPairReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable data] }],
                        Tail: Pattern.Variable rest
                    }, Pattern.Variable context], Guard: Expr.Call guard,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var header, Expr.Variable input] } read, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple tuple],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match
                                {
                                    Pattern: Pattern.Variable transformed, Value: Expr.Call
                                    {
                                        Arguments: [
                                    Expr.Call { Arguments: [Expr.Variable lookup, Expr.Variable source] } get, Expr.Tuple projected]
                                    } compute
                                },
                                Expr.Match
                                {
                                    Pattern: Pattern.Variable result, Value: Expr.Call
                                    {
                                        Arguments: [
                                    var target, var index, Expr.Variable original, Expr.Tuple { Items: [var name, Expr.Variable replacement] }]
                                    } change
                                },
                                Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable keep, Expr.Variable updated] }], Tail: Expr.Variable more }]
                            }
                        },
                        {
                            Guard: null, Patterns: [var wildcard],
                            Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] }], Tail: Expr.Call skip }
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }, Pattern.Variable options],
                    Body: Expr.List { Items: [Expr.Variable retained], Tail: Expr.Call recur }
                },
                { Guard: null, Patterns: [Pattern.Variable other, var ignored], Body: Expr.Variable identity }]
                || tuple.Items.Count == 0 || tuple.Items.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([key, data, rest, context, .. tuple.Items.Cast<Pattern.Variable>(), transformed, result])
                || !DistinctBindings(head, tail, options) || !DistinctBindings(other) || other.Name != identity.Name || !IsWildcard(ignored)
                || !IsTypeCheck(guard, AutoImportNames.IsList, data.Name) || input.Name != data.Name || !IsWildcard(wildcard)
                || source.Name != context.Name || original.Name != data.Name || replacement.Name != transformed.Name
                || keep.Name != key.Name || updated.Name != result.Name || more.Name != rest.Name
                || a.Name != key.Name || b.Name != data.Name || retained.Name != head.Name
                || !Continues(skip, rest.Name, context.Name) || !Continues(recur, tail.Name, options.Name)
                || new[] { read, get, compute, change }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || !AttributeLiteral.TryNormalizeConstant(header, out var prefix) || !AttributeLiteral.TryNormalizeConstant(target, out var marker)
                || !AttributeLiteral.TryNormalizeConstant(index, out var position) || !AttributeLiteral.TryNormalizeConstant(name, out var label)
                || projected.Items.Count != tuple.Items.Count
                || !tuple.Items.Cast<Pattern.Variable>().Zip(projected.Items).All(p => p.Second is Expr.Variable use && use.Name == p.First.Name))
            {
                return false;
            }

            int field = Array.FindIndex(tuple.Items.Cast<Pattern.Variable>().ToArray(), p => p.Name == lookup.Name);
            if (field < 0)
            {
                return false;
            }

            // The complete pair and lookup tuple remain available until the
            // selected call. Their projections are reused across both joins.
            int miss = Label();
            int plain = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(2, 2, plain);
            owner.EmitTuplePart(2, 1, 3);
            owner.Op(IsList, LabelTag, plain);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            SaveOutgoingX(1, 4);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix, 0);
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 0);
            EmitTupleArityGuard(0, tuple.Items.Count, miss);
            owner.EmitTuplePart(0, field, 0);
            ReloadOutgoingY(4, 1);
            Shift(4);
            var previous = EmitBranchCall(get, at);
            ReloadOutgoingY(3, 1);
            Shift(3);
            previous = EmitBranchCall(compute, previous);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.LiteralOperand(label);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(position, 1);
            ReloadOutgoingY(2, 2);
            Shift(2);
            owner.EmitConstant(marker, 0);
            EmitBranchCall(change, previous);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTuplePart(
                1,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(miss);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(3, 0);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 1);
            Append(skip, at);
            Mark(plain);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            Append(recur, location);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;

            bool Continues(Expr.Call call, string cursor, string state) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable x, Expr.Variable y] }
                && x.Name == cursor && y.Name == state && call.Function == function.Name;

            void Shift(int count)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    count
                );
                EmitRangeTrim(1, count);
            }

            void Append(Expr.Call call, BeamSourceLocation sourceLocation)
            {
                EmitBranchCall(call, sourceLocation);
                EmitOwnedRecordHeap(2, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }
        }


        private bool TryEmitOptionalMapChoices(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable op, Pattern.Variable map, Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Variable result],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ErlangModuleNames.Module, Function: ErlangModuleNames.IsMapKey, DynamicRemote: false,
                            Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable input]
                        } lookup,
                        Clauses: [
                        { Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Guard: { } guard, Body: Expr.Variable pass },
                        { Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Guard: null, Body: Expr.Literal fallback }]
                    }
                }
                || !DistinctBindings(op, map, result) || input.Name != map.Name || pass.Name != result.Name
                || ReadAllowedAtoms(guard, op.Name) is not { Length: >= 2 } missing
                || !ProveGuardedInput(function, 0, new()) || !ProveGuardedInput(function, 2, null))
            {
                return false;
            }

            var choices = new SortedDictionary<Atom, (Expr.Call? Call, bool Reverse)>(MapKeyOrder);
            foreach (var branch in function.Clauses.SkipLast(1))
            {
                if (branch.Patterns is not [Pattern.Literal { Value: Atom tag },
                    MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom name }, Value: Pattern.Variable field }] },
                    Pattern.Variable match, Pattern.Variable kept]
                    || !name.Equals(key) || !DistinctBindings(field, kept) || choices.ContainsKey(tag))
                {
                    return false;
                }

                if (field.Name == match.Name && branch.Guard is null && branch.Body is Expr.Variable equal && equal.Name == kept.Name)
                {
                    choices.Add(tag, (null, false));
                }
                else if (!DistinctBindings(field, match, kept))
                {
                    return false;
                }
                else if (branch.Guard is Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable a, Right: Expr.Variable b }
                    && a.Name == field.Name && b.Name == match.Name && branch.Body is Expr.Variable different && different.Name == kept.Name)
                {
                    choices.Add(tag, (null, true));
                }
                else if (branch.Guard is null && branch.Body is Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y, Expr.Variable z] } call
                    && z.Name == kept.Name && TryResolveOrdinaryCallTarget(call, out _) && (call.Module is not null || entries.ContainsKey((call.Function, 3)))
                    && (x.Name == field.Name && y.Name == match.Name || x.Name == match.Name && y.Name == field.Name))
                {
                    choices.Add(tag, (call, x.Name == match.Name));
                }
                else
                {
                    return false;
                }
            }

            var labels = choices.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
            int check = Label();
            int success = Label();
            int failure = Label();
            owner.EmitMembershipSelect(
                0,
                check,
                choices.Keys.Select(tag => ((Term)tag, labels[tag])),
                AtomTypeBits
            );
            foreach (var (tag, (call, reverse)) in choices.Reverse())
            {
                Mark(labels[tag]);
                EmitCheckedMapRead(
                    1,
                    key,
                    4,
                    check
                );
                if (call is not null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        reverse ? 4 : 2,
                        XRegisterTag,
                        1
                    );
                    if (reverse)
                    {
                        owner.MoveToX0(XRegisterTag, 2);
                    }

                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        2
                    );
                    if (!reverse)
                    {
                        owner.MoveToX0(XRegisterTag, 4);
                    }

                    EmitRegisterTailTarget(call, 3);
                }
                else if (reverse)
                {
                    owner.Op(ExactEqualTest, LabelTag, success);
                    owner.Operand(XRegisterTag, 4);
                    owner.EmitTypedRegister(2, ProperListTypeBits);
                    owner.Op(Jump, LabelTag, check);
                }
                else
                {
                    owner.Op(ExactNotEqualTest, LabelTag, success);
                    owner.EmitTypedRegister(2, ProperListTypeBits);
                    owner.Operand(XRegisterTag, 4);
                    owner.Op(Jump, LabelTag, check);
                }
            }

            // A failed projection includes non-maps. The original lookup must
            // still raise badmap there, even for an unrecognized selector.
            Mark(check);
            owner.EmitCallLine(lookup, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.IsMapKey, 2));
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactNotEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            owner.EmitMembershipSelect(
                0,
                failure,
                missing.Select(atom => ((Term)atom, success)),
                AtomTypeBits
            );
            Mark(success);
            owner.MoveToX0(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(fallback.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }


        // Only tests on the successful path of a conjunction dominate the call.
        // An inner function, rebinding or a reference escaping the module would
        // require separate facts, so only inspect direct inputs of a clause tail.
        private bool ProveGuardedInput(FunctionDefinition function, int position, HashSet<Atom>? domain)
        {
            bool Proves(Expr test, Expr.Variable variable)
            {
                if (test is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    return Proves(both.Left, variable) || Proves(both.Right, variable);
                }

                if (domain is null)
                {
                    return ReadsGuardArgument(test, AutoImportNames.IsList, new Erlang.Pattern.Variable(variable.Name));
                }

                if (ReadAllowedAtoms(test, variable.Name) is not { Length: > 0 } atoms)
                {
                    return false;
                }

                domain.UnionWith(atoms);

                return true;
            }

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
                call.Arguments[position] is Expr.Variable read && caller.Clauses.Any(clause =>
                    clause.Guard is { } guard && clause.Body is Expr.Call target
                    && (ReferenceEquals(call, target) || target.Arguments.Any(argument => ReferenceEquals(call, argument)))
                    && clause.Patterns.SelectMany(Semantics.Variables).Contains(read.Name)
                    && Proves(guard, read))
            );
        }

        private bool TryEmitClosedArgumentOrAtom(FunctionDefinition function)
        {
            var domain = new HashSet<Atom>();
            if (function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom first }, Pattern.Variable input], Body: Expr.Variable result },
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom second }, Erlang.Pattern.Variable], Body: Expr.Literal constant }]
                || first.Equals(second) || result.Name != input.Name || !second.Equals(constant.Value)
                || !ProveGuardedInput(function, 0, domain) || !domain.SetEquals([first, second]))
            {
                return false;
            }

            int pass = Label();
            owner.EmitAtomTest(0, second.Name, pass);
            owner.instructions.WriteByte(Return);
            Mark(pass);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitSavedArgumentChoice(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable op, Pattern.Variable left, Pattern.Variable right, Pattern.Variable kept],
                    Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b] } call, Clauses: var branches }
                }]
                || !DistinctBindings(
                    op,
                    left,
                    right,
                    kept
                ) || a.Name != left.Name || b.Name != right.Name
                || !TryResolveOrdinaryCallTarget(call, out _) || branches.Count < 3
                || branches[^1] is not { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Literal fallback }
                || !ProveGuardedInput(function, 0, new()))
            {
                return false;
            }

            var choices = new SortedDictionary<Atom, Atom[]>(MapKeyOrder);
            foreach (var branch in branches.SkipLast(1))
            {
                if (branch.Patterns is not [Pattern.Literal { Value: Atom key }]
                    || branch.Body is not Expr.Variable value || value.Name != kept.Name
                    || ReadAllowedAtoms(branch.Guard, op.Name) is not { Length: >= 2 } tests || !choices.TryAdd(key, tests))
                {
                    return false;
                }
            }

            var labels = choices.Keys.Reverse().ToDictionary(key => key, _ => Label());
            int success = Label();
            int failure = Label();
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitBranchCall(call, location);
            owner.EmitMembershipSelect(0, failure, choices.Keys.Select(key => ((Term)key, labels[key])));
            foreach (var pair in choices.Reverse())
            {
                Mark(labels[pair.Key]);
                owner.instructions.WriteByte(SelectValue);
                owner.EmitTypedRegister(1, AtomTypeBits, registerTag: YRegisterTag);
                owner.EmitMembershipSelectTable(failure, pair.Value.Select(key => ((Term)key, success)).ToArray());
            }

            Mark(success);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            Mark(failure);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(2);

            return true;
        }


        // An atom equality has the same success set for == and =:=. Restrict
        // the conversion to pure comparisons, so guard errors cannot move.
        private static Atom[]? ReadAllowedAtoms(Expr? guard, string name)
        {
            var keys = new List<Atom>();
            if (guard is null || !ReadAtomGuardKeys(guard, name, keys))
            {
                return null;
            }

            return keys.Distinct().OrderBy(atom => atom, MapKeyOrder).ToArray();
        }

        private void EmitAllowedAtoms(
            int register,
            Atom[] keys,
            int success,
            int failure
        )
        {
            owner.EmitMembershipSelect(register, failure, keys.Select(atom => ((Term)atom, success)));
            Mark(success);
        }

        private bool TryEmitGuardedArgumentSets(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                2 => TryEmitGuardedArgumentCall(function) || TryEmitClosedArgumentOrAtom(function) || TryEmitNodeComparison(function),
                4 => TryEmitSavedArgumentChoice(function) || TryEmitOptionalMapChoices(function),
                _ => false
            };
        }

        private bool TryEmitGuardedArgumentCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: { } guard, Patterns: [var first, var second], Body: Expr.Call tail },
                {
                    Guard: null, Patterns: [Pattern.Variable x, Pattern.Variable y],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, DynamicRemote: false, Arguments: [
                        Expr.Literal reason, Expr.List { Items: [Expr.Variable left, Expr.Variable right], Tail: null }]
                    } fail
                }]
                || !DistinctBindings(x, y) || x.Name != left.Name || y.Name != right.Name
                || !owner.ResolvesErlangBif(fail) || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return false;
            }

            int reject;
            if (first is Pattern.Variable value && second is Pattern.Variable kind && DistinctBindings(value, kind)
                && ReadAllowedAtoms(guard, kind.Name) is { Length: >= 2 } keys
                && tail.Arguments is [Expr.Variable kept, Expr.Call { Arguments: [Expr.Variable mode, Expr.Variable original] } call]
                && kept.Name == value.Name && mode.Name == kind.Name && original.Name == value.Name
                && TryResolveOrdinaryCallTarget(call, out _))
            {
                int accept = Label();
                reject = Label();
                EmitAllowedAtoms(
                    1,
                    keys,
                    accept,
                    reject
                );
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(0, 0);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var at = EmitBranchCall(call, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitBranchTail(tail, 1, at);
            }
            else if (first is AliasPattern alias && TryReadPatternAlias(alias, out var container, out var shape)
                && shape is MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Pattern.Variable field }] }
                && second is Pattern.Tuple { Items: [Pattern.Variable action, Pattern.Variable op, Pattern.Variable extra] }
                && DistinctBindings(
                    container,
                    field,
                    action,
                    op,
                    extra
                )
                && guard is Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: var a, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var b, Right: var c
                    }
                }
                && ReadAllowedAtoms(a, action.Name) is { Length: >= 2 } actions
                && ReadAllowedAtoms(b, op.Name) is { Length: >= 2 } operators
                && tail.Arguments is [Expr.Variable operatorArg, Expr.Variable projected, Expr.Variable last,
                    Expr.Call { Arguments: [Expr.Variable command, Expr.Variable receiver] } prepare]
                && operatorArg.Name == op.Name && projected.Name == field.Name && last.Name == extra.Name
                && command.Name == action.Name && receiver.Name == container.Name && TryResolveOrdinaryCallTarget(prepare, out _))
            {
                var values = ReadAllowedAtoms(c, extra.Name);
                if (values is not { Length: >= 2 } && !ReadsGuardArgument(c, AutoImportNames.IsList, extra))
                {
                    return false;
                }

                // Keep both inputs intact up to the last guard. Each tuple field
                // is first materialized at the point where its check dominates.
                int accepted = Label();
                int valid = Label();
                int ready = values is null ? 0 : Label();
                reject = Label();
                EmitCheckedMapRead(
                    0,
                    key,
                    2,
                    reject
                );
                EmitTupleArityGuard(1, 3, reject);
                owner.EmitTuplePart(1, 0, 3);
                EmitAllowedAtoms(
                    3,
                    actions,
                    accepted,
                    reject
                );
                owner.EmitTuplePart(1, 1, 4);
                EmitAllowedAtoms(
                    4,
                    operators,
                    valid,
                    reject
                );
                owner.EmitTuplePart(1, 2, 5);
                if (values is null)
                {
                    owner.Op(IsList, LabelTag, reject);
                    owner.Operand(XRegisterTag, 5);
                }
                else
                {
                    EmitAllowedAtoms(
                        5,
                        values,
                        ready,
                        reject
                    );
                }

                EmitFrameAllocation(6, 3);
                SaveOutgoingX(4, 0);
                SaveOutgoingX(5, 1);
                SaveOutgoingX(2, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    0
                );
                var at = EmitBranchCall(prepare, location);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                ReloadOutgoingY(0, 0);
                EmitBranchTail(tail, 3, at);
            }
            else
            {
                return false;
            }

            Mark(reject);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(reason.Value, 0);
            EmitRegisterTailTarget(fail with { Module = ErlangModuleNames.Module }, 2);

            return true;
        }

        private void EmitCheckedMapRead(
            int source,
            Atom key,
            int target,
            int reject
        )
        {
            owner.Op(IsMap, LabelTag, reject);
            owner.Operand(XRegisterTag, source);
            EmitKnownMapFields(
                XRegisterTag,
                source,
                reject,
                (key, XRegisterTag, target)
            );
        }

        private bool TryEmitNodeComparison(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [MapPattern
                    {
                        Fields: [
                        {
                            Key: Expr.Literal { Value: Atom outer }, Value: MapPattern
                            {
                                Fields: [{ Key: Expr.Literal { Value: Atom inner }, Value: Pattern.Variable target }]
                            }
                        }]
                    }, Pattern.Variable pass],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual,
                        Left: Expr.Call { Function: AutoImportNames.Node, DynamicRemote: false, Arguments: [Expr.Variable node] } remote,
                        Right: Expr.Call { Function: AutoImportNames.Node, DynamicRemote: false, Arguments: [] } local
                    },
                    Body: Expr.Variable result
                },
                { Guard: null, Body: Expr.Literal otherwise } last]
                || !HasUnconditionalParameters(last) || !DistinctBindings(pass, target)
                || node.Name != target.Name || result.Name != pass.Name || !owner.ResolvesErlangBif(remote) || !owner.ResolvesErlangBif(local))
            {
                return false;
            }

            int failure = Label();
            EmitCheckedMapRead(
                0,
                outer,
                0,
                failure
            );
            EmitCheckedMapRead(
                0,
                inner,
                0,
                failure
            );
            owner.Op(BifOne, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, remote.Function, 1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, local.Function, 0));
            owner.Operand(XRegisterTag, 2);
            owner.Op(ExactNotEqualTest, LabelTag, failure);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.EmitTypedRegister(2, AtomTypeBits);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(otherwise.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitMapEffectResults(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return TryEmitSharedDefaultMapEffects(function)
                || TryEmitIdentityOrMapOverride(function)
                || TryEmitProjectedPairNotification(function);
        }

        // A missing key and a non-map have different successors. Allocate
        // the continuation below the type test, then join the lookup and
        // the constant default with only the values used by later calls.
        private bool TryEmitDefaultMapContinuation(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable map],
                        Body: Expr.Sequence sequence
                    }]
                || sequence.Items is not [Expr.Match { Pattern: Pattern.Variable selected, Value: var lookup }, ..]
                || !DistinctBindings(input, map, selected)
                || !IsDefaultMapRead(
                    lookup,
                    map.Name,
                    out var key,
                    out var fallback
                ))
            {
                return false;
            }

            string? sizeBinding = null;
            Expr.Call? measure = null;
            Expr.Call? convert = null;
            Expr.Call? bypass = null;
            Term? smallTag = null;
            IReadOnlyList<Expr> continuation = sequence.Items;
            if (sequence.Items is [_, Expr.Case
                {
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.IolistSize, DynamicRemote: false,
                        Arguments: [Expr.Variable measured]
                    } size,
                    Clauses: [
                    {
                        Patterns: [Pattern.Variable count], Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater,
                            Left: Expr.Variable number, Right: Expr.Variable bound
                        }, Body: Expr.Sequence large
                    },
                    {
                        Patterns: [var otherwise], Guard: null, Body: Expr.Call
                        {
                            Arguments: [
                            var identifier, Expr.Variable unchanged, Expr.Variable same]
                        } small
                    }
                    ]
                }])
            {
                if (!owner.ResolvesErlangBif(size) || measured.Name != input.Name
                    || !DistinctBindings(
                        input,
                        map,
                        selected,
                        count
                    ) || number.Name != count.Name
                    || bound.Name != selected.Name || !IsWildcard(otherwise) || !HasOrdinaryClosedTryTarget(small)
                    || !TryFoldSourceConstant(identifier, out smallTag) || unchanged.Name != input.Name || same.Name != map.Name)
                {
                    return false;
                }

                sizeBinding = count.Name;
                measure = size;
                bypass = small;
                continuation = large.Items;
            }

            if (continuation.Count != (measure is null ? 3 : 2)
                || continuation[^2] is not Expr.Match
                {
                    Pattern: Pattern.Variable result,
                    Value: Expr.Call { Arguments: [var data, Expr.Variable limit] } process
                }
                || !DistinctBindings(
                    input,
                    map,
                    selected,
                    result
                ) || limit.Name != selected.Name
                || !TryResolveOrdinaryCallTarget(process, out var module)
                || continuation[^1] is not Expr.Call { Arguments: [var tag, Expr.Variable output, Expr.Variable saved] } next
                || !HasOrdinaryClosedTryTarget(next) || !TryFoldSourceConstant(tag, out var marker)
                || output.Name != result.Name || saved.Name != map.Name)
            {
                return false;
            }

            if (measure is not null)
            {
                if (data is not Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable value] } transform
                    || value.Name != input.Name || result.Name == sizeBinding)
                {
                    return false;
                }

                convert = transform;
            }
            else if (data is not Expr.Variable direct || direct.Name != input.Name)
            {
                return false;
            }

            int invalid = Label();
            owner.Op(IsMap, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            var previous = location;
            int shortPath = 0;
            if (measure is null)
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                EmitKnownMapDefault(
                    XRegisterTag,
                    1,
                    1,
                    key,
                    fallback
                );
            }
            else
            {
                EmitFrameAllocation(2, 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                EmitKnownMapDefault(
                    XRegisterTag,
                    1,
                    0,
                    () => owner.LiteralOperand(key),
                    fallback,
                    savedSlot: 0
                );
                ReloadOutgoingY(2, 0);
                owner.EmitCallLine(measure, previous);
                Call(ErlangModuleNames.Module, measure.Function, 1);
                previous = CallLocation(measure, previous);
                shortPath = Label();
                owner.Op(IsLess, LabelTag, shortPath);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTypedRegister(0, IntegerTypeBits, lower: 0);
                ReloadOutgoingY(2, 0);
                var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [map.Name] = 1, [selected.Name] = 0 };
                CompactCallSlots(slots, 3);
                owner.EmitCallLine(convert!, previous);
                Call(convert!.Module, convert.Function, 1);
                previous = CallLocation(convert, previous);
                ReloadOutgoingY(slots[selected.Name], 1);
                slots.Remove(selected.Name);
                CompactCallSlots(slots, 2);
            }

            owner.EmitCallLine(process, previous);
            Call(module, process.Function, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 2);
            Tail(next, marker, 1);
            if (bypass is not null)
            {
                Mark(shortPath);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                Tail(bypass, smallTag!, 3);
            }

            Mark(invalid);
            EmitDefaultMapError(XRegisterTag, 1, null);

            return true;

            void Tail(Expr.Call target, Term prefix, int frame)
            {
                owner.EmitConstant(prefix, 0);
                int address = entries[(target.Function, target.Arguments.Count)];
                EmitTailLocal(owner.LocalCallTarget(target.Function, target.Arguments.Count, address), target.Arguments.Count, frame);
            }
        }

        private bool IsDefaultMapRead(
            Expr expression,
            string name,
            out Term key,
            out Term fallback
        )
        {
            key = fallback = null!;

            return owner.CoreMapCallsEnabled && expression is Expr.Call
            {
                Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                Arguments: [var lookup, Expr.Variable map, var replacement]
            } && map.Name == name && TryFoldSourceConstant(lookup, out key) && TryFoldSourceConstant(replacement, out fallback);
        }

        private void EmitKnownMapDefault(
            int tag,
            int register,
            int destination,
            Term key,
            Term fallback
        ) => EmitKnownMapDefault(
            tag,
            register,
            destination,
            () => owner.LiteralOperand(key),
            fallback
        );

        private void EmitKnownMapDefault(
            int tag,
            int register,
            int destination,
            Action emitKey,
            Term fallback,
            int? savedSlot = null
        )
        {
            int missing = Label();
            int done = Label();
            owner.Op(GetMapElements, LabelTag, missing);
            owner.EmitTypedRegister(register, MapTypeBits, registerTag: tag);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            emitKey();
            owner.Operand(XRegisterTag, destination);
            if (savedSlot is int slot)
            {
                SaveOutgoingX(destination, slot);
            }

            owner.Op(Jump, LabelTag, done);
            Mark(missing);
            owner.EmitConstant(fallback, savedSlot ?? destination, savedSlot.HasValue ? YRegisterTag : XRegisterTag);
            Mark(done);
        }

        private bool ReturnsSameLoopLiteral(Expr.Call invocation, Term expected)
        {
            var signature = (invocation.Function, invocation.Arguments.Count);
            if (invocation.Module is not null || invocation.DynamicRemote || owner.IsDeclaredNative(signature)
                || !localFunctions.TryGetValue(signature, out var loop))
            {
                return false;
            }

            bool found = false;
            foreach (var clause in loop.Clauses)
            {
                var last = clause.Body is Expr.Sequence sequence ? sequence.Items[^1] : clause.Body;
                if (last is Expr.Call { Module: null, DynamicRemote: false } recur
                    && (recur.Function, recur.Arguments.Count) == signature)
                {
                    continue;
                }

                if (!TryFoldSourceConstant(last, out var literal) || !expected.Equals(literal))
                {
                    return false;
                }

                found = true;
            }

            return found;
        }

        private bool TryEmitSharedDefaultMapEffects(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable state, Pattern.Variable map],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable first, Value: var read },
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var ownerValue, Expr.Variable x, Expr.Variable y, Expr.Variable z] } dispatch,
                            Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom stop }], Body: var skipped },
                            {
                                Guard: null, Patterns: [Pattern.Variable result],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match { Pattern: Pattern.Variable second, Value: var lookup }, Expr.Call next]
                                }
                            }]
                        }, var terminal]
                    }
                }]
                || !DistinctBindings([input, state, map, first, result, second])
                || !IsDefaultMapRead(
                    read,
                    map.Name,
                    out var key,
                    out var fallback
                )
                || !TryFoldSourceConstant(ownerValue, out var constant) || !TryFoldSourceConstant(skipped, out _)
                || x.Name != input.Name || y.Name != first.Name || z.Name != map.Name || !TryResolveOrdinaryCallTarget(dispatch, out _)
                || !IsDefaultMapRead(
                    lookup,
                    map.Name,
                    out var other,
                    out var replacement
                )
                || !MatchesVariables(
                    next.Arguments,
                    result,
                    second,
                    state
                )
                || !TryFoldSourceConstant(terminal, out var done) || !ReturnsSameLoopLiteral(next, done))
            {
                return false;
            }

            int bad = Label();
            int more = Label();
            EmitMapTypeTest(2, bad);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            EmitKnownMapDefault(
                XRegisterTag,
                2,
                2,
                key,
                fallback
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 3);
            owner.EmitConstant(constant, 0);
            EmitBranchCall(dispatch, location);
            EmitConfigurationAtomTest(stop, more);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn(2);
            Mark(more);
            EmitKnownMapDefault(
                YRegisterTag,
                0,
                1,
                other,
                replacement
            );
            ReloadOutgoingY(1, 2);
            EmitTailLocal(owner.LocalCallTarget(next.Function, 3, entries[(next.Function, 3)]), 3, 2);
            Mark(bad);
            EmitBadMapTuple(2);
            owner.EmitLine(default);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));

            return true;
        }

        // Restrict the proof to direct calls in the original lexical scope. A
        // successful get/3 dominates the following case selector even on a key miss.
        private bool HasOnlyProjectedEffectInputs(FunctionDefinition function, bool mapInput)
        {
            var key = (function.Name, function.Arity);
            if (owner.exportedFunctions.Contains(key))
            {
                return false;
            }

            bool reached = false;
            foreach (var clause in localFunctions.Values.SelectMany(candidate => candidate.Clauses))
            {
                var nodes = LocalFunctionEntries.ClauseExpressions([clause]).SelectMany(LocalFunctionEntries.Walk).ToArray();
                if (nodes.OfType<Expr.FunctionReference>().Any(reference => (reference.Name, reference.Arity) == key))
                {
                    return false;
                }

                var calls = nodes.OfType<Expr.Call>().Where(call => call.Module is null && !call.DynamicRemote
                    && (call.Function, call.Arguments.Count) == key).ToArray();
                if (calls.Length == 0)
                {
                    continue;
                }

                if (nodes.Any(node => node is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension))
                {
                    return false;
                }

                reached = true;
                foreach (var call in calls)
                {
                    if (mapInput)
                    {
                        if (call.Arguments[^1] is not Expr.Variable map
                            || !nodes.OfType<Expr.Sequence>().Any(sequence => sequence.Items.Zip(sequence.Items.Skip(1)).Any(pair =>
                                pair.First is Expr.Match { Value: var read } && IsDefaultMapRead(
                                    read,
                                    map.Name,
                                    out _,
                                    out _
                                )
                                && pair.Second is Expr.Case choice && ReferenceEquals(choice.Value, call))))
                        {
                            return false;
                        }
                    }
                    else if (call.Arguments[0] is not Expr.Variable value
                        || !clause.Patterns.Any(pattern => pattern is Pattern.List { Items: [AliasPattern alias] }
                            && (alias is { Left: Pattern.Tuple { Items.Count: 2 }, Right: Pattern.Variable a } && value.Name == a.Name
                                || alias is { Right: Pattern.Tuple { Items.Count: 2 }, Left: Pattern.Variable b } && value.Name == b.Name)))
                    {
                        return false;
                    }
                }
            }

            return reached;
        }

        private bool TryEmitIdentityOrMapOverride(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b, Pattern.Variable c, Pattern.Variable map],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y, Expr.Variable z, var replacement] } invoke,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom keep }], Body: Expr.Literal kept },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom special }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call lookup, Clauses: [
                                { Guard: null, Patterns: [Pattern.Literal { Value: Atom recover }], Body: Expr.Variable saved },
                                { Guard: null, Patterns: [Pattern.Literal { Value: Atom other }], Body: Expr.Literal same }]
                            } decision
                        },
                        { Guard: null, Patterns: [Pattern.Variable result], Body: Expr.Variable returned }]
                    }
                }]
                || !DistinctBindings([a, b, c, map, result]) || result.Name != returned.Name || b.Name != saved.Name
                || x.Name != a.Name || y.Name != b.Name || z.Name != c.Name || !TryFoldSourceConstant(replacement, out var argument)
                || keep.Equals(special) || !keep.Equals(kept.Value) || other.Equals(recover) || !other.Equals(same.Value)
                || !TryResolveOrdinaryCallTarget(invoke, out _) || !IsBoundMapRead(lookup, map.Name)
                || !HasOnlyProjectedEffectInputs(function, true))
            {
                return false;
            }

            int pass = Label();
            int copy = Label();
            int invalid = Label();
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(argument, 3);
            var at = EmitBranchCall(invoke, location);
            EmitConfigurationAtomTest(special, pass);
            at = EmitBoundMapRead(
                lookup,
                YRegisterTag,
                0,
                0,
                at
            );
            if (CompareAtoms(recover, other) < 0)
            {
                owner.EmitAtomSelection(
                    0,
                    invalid,
                    recover.Name,
                    copy,
                    other.Name,
                    pass
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    0,
                    invalid,
                    other.Name,
                    pass,
                    recover.Name,
                    copy
                );
            }

            Mark(copy);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(2);
            Mark(pass);
            owner.EmitFrameReturn(2);
            Mark(invalid);
            var line = CaseSourceLocation(decision);
            EmitCaseEnd(line == at ? null : line);

            return true;
        }

        private bool TryEmitProjectedPairNotification(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Pattern.Variable ownerKey, Pattern.Variable subject, Pattern.Variable reason],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.Call remove,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom success }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Call { Arguments: [var severity, Expr.Tuple { Items: [var category, Expr.Variable key] }] } notify,
                                    Expr.Case { Value: Expr.Call { Arguments: [var level, var origin] } enabled } choice]
                                }
                            },
                            { Guard: null, Patterns: [Pattern.Variable fallback], Body: var ignored }]
                        }, var result]
                    }
                }]
                || !TryReadPatternAlias(alias, out var item, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Variable id, Pattern.Variable discard] } || !IsWildcard(discard)
                || !IsWildcard(fallback) || !DistinctBindings([item, id, ownerKey, subject, reason])
                || !MatchesVariables(remove.Arguments, ownerKey, id) || key.Name != id.Name
                || !TryFoldSourceConstant(ignored, out _) || !TryFoldSourceConstant(result, out var done)
                || !TryFoldSourceConstant(severity, out var first) || !TryFoldSourceConstant(category, out var tag)
                || !TryFoldSourceConstant(level, out var flag) || !TryFoldSourceConstant(origin, out var context)
                || !ReadBooleanBranches(choice, out var yes, out var no) || !TryFoldSourceConstant(no, out _)
                || yes is not Expr.Sequence { Items: [var effect, var answer] } || !TryFoldSourceConstant(answer, out _))
            {
                return false;
            }

            if (effect is Expr.Match { Pattern: Pattern.Variable name, Value: var operation } && IsWildcard(name))
            {
                effect = operation;
            }

            if (effect is not Expr.Call { Arguments: [var priority, var metadata, Expr.Variable log, Expr.List list] } send
                || log.Name != subject.Name || !TryFoldSourceConstant(priority, out var value) || !TryFoldSourceConstant(metadata, out var source)
                || !TryResolveOrdinaryCallTarget(remove, out _) || !TryResolveOrdinaryCallTarget(notify, out _)
                || !TryResolveOrdinaryCallTarget(enabled, out _) || !TryResolveOrdinaryCallTarget(send, out _)
                || !HasOnlyProjectedEffectInputs(function, false))
            {
                return false;
            }

            var saved = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [reason.Name] = 1,
                [subject.Name] = 2,
                [ownerKey.Name] = 3,
                [item.Name] = 4
            };
            if (ReadCallArgumentConstructions(
                [priority, new Expr.Literal(source), log, list],
                0,
                saved,
                inputs: new Dictionary<string, int>()
            ) is not { Constructions.Count: > 0, Live: 0, Moves.Count: 0, Constants.Count: 1, Loads.Count: 1 } plan)
            {
                return false;
            }

            int finish = Label();
            int invalid = Label();
            int emit = Label();
            EmitFrameAllocation(4, 5);
            for (int register = 3; register >= 0; register--)
            {
                SaveOutgoingX(register, 4 - register);
            }

            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(0, 1);
            var at = EmitBranchCall(remove, location);
            EmitConfigurationAtomTest(success, finish);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, 0);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(first, 0);
            at = EmitBranchCall(notify, at);
            owner.EmitConstant(context, 1);
            owner.EmitConstant(flag, 0);
            at = EmitBranchCall(enabled, at);
            EmitBooleanSelector(emit, finish, invalid);
            EmitCallArgumentConstructions(plan with { Loads = [], Constants = [] }, -1);
            owner.EmitConstant(source, 1);
            ReloadOutgoingY(2, 2);
            EmitFrameInitialization(1, 5);
            owner.EmitConstant(value, 0);
            var last = EmitBranchCall(send, at);
            Mark(finish);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn(5);
            Mark(invalid);
            var line = CaseSourceLocation(choice);
            EmitCaseEnd(line == last ? null : line);

            return true;
        }

        private bool TryEmitLiteralResultDispatch(FunctionDefinition function)
        {
            if (function.Arity != 1)
            {
                return TryEmitTerminalAtomLiteralCase(function);
            }

            if (function.Clauses is
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable selector],
                    Body: Expr.If { Clauses: [_, .., { Guard: Expr.Literal { Value: Atom { Name: "true" } } }] } conditional
                }
                ] && selector.Name != VariableScopeNames.Wildcard)
            {
                var alternatives = conditional.Clauses.Select(clause => clause with { Patterns = [selector] }).ToArray();
                alternatives[^1] = alternatives[^1] with { Guard = null };

                return TryEmitAtomGuardResultDispatch(alternatives, function);
            }

            Expr.Case? decision = null;
            Clause? caseInput = null;
            IReadOnlyList<Clause> clauses = function.Clauses;
            if (clauses is
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable parameter],
                    Body: Expr.Case { Value: Expr.Variable input } body
                }]
                && parameter.Name != VariableScopeNames.Wildcard && parameter.Name == input.Name)
            {
                decision = body;
                caseInput = function.Clauses[0];
                clauses = body.Clauses;
            }

            if (TryEmitAtomGuardResultDispatch(clauses, function))
            {
                return true;
            }

            if (clauses.Count < 2)
            {
                return false;
            }

            Clause fallback = clauses[^1];
            bool hasFallback = fallback.Patterns is [Erlang.Pattern.Variable];
            int keyCount = clauses.Count - (hasFallback ? 1 : 0);
            if (keyCount < 2 || !HasLiteralDispatchKeys(clauses.Take(keyCount)))
            {
                return false;
            }

            var guard = ReadEntryTypeGuard(fallback, fallback.Guard);
            if (guard is null && caseInput is not null && hasFallback)
            {
                guard = ReadEntryTypeGuard(caseInput, fallback.Guard);
            }

            bool identity = hasFallback && fallback.Body is Expr.Variable value
                && (fallback.Patterns is [Pattern.Variable name] && name.Name == value.Name
                    || caseInput?.Patterns is [Pattern.Variable original] && original.Name == value.Name)
                && value.Name != VariableScopeNames.Wildcard;
            bool constant = AttributeLiteral.TryNormalizeConstant(fallback.Body, out Term result);
            Expr.Call? error = fallback.Body is Expr.Call call && IsConstantErrorCall(call) ? call : null;
            if (fallback.Guard is not null && guard is null
                || hasFallback && !identity && !constant && error is null
                || decision is null && (!hasFallback || !identity && guard is null && error is null))
            {
                return false;
            }

            BeamSourceLocation? caseLocation = decision is { SourceLine: > 0 }
                ? new BeamSourceLocation(decision.PreprocessorFile, decision.SourceLine)
                : null;
            int functionInfo = owner.nextLabel - 2;
            owner.EmitLiteralDispatch(
                clauses,
                location,
                emitComputedFallback: () =>
                {
                    int failure = decision is not null && guard.HasValue ? Label() : functionInfo;
                    if (guard is { } test)
                    {
                        owner.Op(test.Opcode, LabelTag, failure);
                        owner.Operand(XRegisterTag, test.Register);
                    }

                    if (!hasFallback)
                    {
                        EmitCaseFailure();
                    }
                    else if (error is not null)
                    {
                        owner.EmitCall(
                            fallback,
                            location,
                            error,
                            entries
                        );
                    }
                    else
                    {
                        if (constant)
                        {
                            owner.EmitConstant(result, 0);
                        }

                        owner.instructions.WriteByte(Return);
                    }

                    if (decision is not null && guard.HasValue)
                    {
                        Mark(failure);
                        EmitCaseFailure();
                    }
                },
                hasFallbackClause: hasFallback,
                selectorType: ReadAtomEntryType(function, 0)
            );

            return true;

            void EmitCaseFailure()
            {
                // The closed literal selector emits no other source locations.
                if (caseLocation is { } source && (hasFallback || !owner.SameSourceLine(source, location)))
                {
                    owner.EmitLine(source);
                }

                owner.Op(CaseEnd, XRegisterTag, 0);
            }
        }

        private bool TryEmitTerminalAtomLiteralCase(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable first, ..],
                    Body: Expr.Case { Value: Expr.Variable selected, Clauses: [_, _, ..] } decision
                } clause
                ]
                || first.Name == VariableScopeNames.Wildcard || first.Name != selected.Name
                || !HasUnconditionalParameters(clause) || IsBooleanCase(decision) || ReadAtomEntryType(function, 0) != 0)
            {
                return false;
            }

            var keys = new HashSet<Atom>();
            var results = new HashSet<Term>();
            foreach (Clause branch in decision.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }] }
                    || !AttributeLiteral.TryNormalizeConstant(branch.Body, out Term result)
                    || key.Equals(result) || !keys.Add(key))
                {
                    return false;
                }

                results.Add(result);
            }

            if (results.Count < 2)
            {
                return false;
            }

            owner.EmitLiteralDispatch(
                decision.Clauses,
                location,
                emitComputedFallback: () =>
                {
                    var source = CaseSourceLocation(decision);
                    EmitCaseEnd(source == owner.lastEmittedLine ? null : source);
                },
                hasFallbackClause: false
            );

            return true;
        }

        private bool TryEmitAtomGuardResultDispatch(IReadOnlyList<Clause> clauses, FunctionDefinition function)
        {
            if (clauses is not [_, .., { Guard: null, Patterns: [Erlang.Pattern.Variable] } fallback]
                || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out Term defaultResult))
            {
                return false;
            }

            var seen = new HashSet<Atom>();
            var branches = new List<Clause>();
            bool foldedGuard = false;
            foreach (Clause clause in clauses.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(clause.Body, out Term result))
                {
                    return false;
                }

                if (clause is { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }] })
                {
                    AddKey(key, result);
                    continue;
                }

                var keys = new List<Atom>();
                if (clause is not { Guard: { } guard, Patterns: [Pattern.Variable variable] }
                    || variable.Name == VariableScopeNames.Wildcard || !ReadAtomGuardKeys(guard, variable.Name, keys))
                {
                    return false;
                }

                foldedGuard = true;
                foreach (Atom atom in keys)
                {
                    AddKey(atom, result);
                }
            }

            if (!foldedGuard || branches.Count < 2)
            {
                return false;
            }

            branches.Add(fallback with { Body = new Expr.Literal(defaultResult) });
            owner.EmitLiteralDispatch(branches, location, selectorType: ReadAtomEntryType(function, 0));

            return true;

            void AddKey(Atom key, Term result)
            {
                if (seen.Add(key) && !result.Equals(defaultResult))
                {
                    branches.Add(new Clause([new Pattern.Literal(key)], null, new Expr.Literal(result)));
                }
            }
        }

        internal static bool ReadAtomGuardKeys(Expr guard, string input, List<Atom> keys)
        {
            if (guard is Expr.GuardAlternatives alternatives)
            {
                return alternatives.Items.All(alternative => ReadAtomGuardKeys(alternative, input, keys));
            }

            if (guard is Expr.Binary { Operator: ErlangOperators.OrElse or ErlangOperators.Or } disjunction)
            {
                return ReadAtomGuardKeys(disjunction.Left, input, keys) && ReadAtomGuardKeys(disjunction.Right, input, keys);
            }

            if (guard is not Expr.Binary { Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual } comparison)
            {
                return false;
            }

            Atom? key = ComparedAtom(comparison.Left, comparison.Right) ?? ComparedAtom(comparison.Right, comparison.Left);
            if (key is null)
            {
                return false;
            }

            keys.Add(key);

            return true;

            Atom? ComparedAtom(Expr variable, Expr constant) =>
                variable is Expr.Variable tested && tested.Name == input && constant is Expr.Literal { Value: Atom atom }
                    ? atom
                    : null;
        }
    }
}
