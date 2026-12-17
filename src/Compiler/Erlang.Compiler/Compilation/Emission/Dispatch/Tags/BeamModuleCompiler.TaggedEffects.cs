using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedEffects(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                0 => TryEmitBoundMapResult(function) || TryEmitPreparedPairResult(function),
                1 => TryEmitListEffects(function, failure) || TryEmitBoundClauseResults(function, failure) || TryEmitSelfFallback(function),
                2 => TryEmitTagEffectRows(function) || TryEmitTupleTagGuard(function) || TryEmitRetainedTupleCalls(function, failure) || TryEmitFlagEffects(function),
                _ => false
            };
        }

        // A discarded call is a tail call only if all normal exits already
        // supply the value of the continuation. A raising branch has no value.
        private SavedCallSequence? PlanConstantEffects(Expr body, string[] inputs, Atom expected)
        {
            if (body is not Expr.Sequence effects
                || ReadStraightCalls(FlattenCallArguments(effects.Items), inputs) is not { Length: >= 2 } calls
                || calls[^1].Call is not { Module: null, DynamicRemote: false } tail
                || !HasOrdinaryClosedTryTarget(tail)
                || !localFunctions[(tail.Function, tail.Arguments.Count)].Clauses.All(row =>
                    owner.IsKnownNonreturningLocalResult(row.Body) || expected.Equals(ReadResult(row.Body))))
            {
                return null;
            }

            return ReadSavedCallSequence(
                calls,
                inputs,
                null,
                allowLinear: true
            );
        }

        private bool TryEmitListEffects(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }], Guard: var guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable product,
                            Value: Expr.Tuple { Items: [Expr.Variable first, ..] } tuple
                        },
                        Expr.Case
                        {
                            Value: Expr.Variable tested, Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom disabled }], Body: Expr.Literal },
                            { Guard: null, Patterns: [var empty], Body: var clear },
                            { Patterns: [Pattern.Variable list], Guard: var check, Body: var enable },
                            {
                                Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [Expr.Call
                                    {
                                        Arguments: [Expr.Tuple { Items: [Expr.Variable tag, Expr.Variable input] }]
                                    } convert]
                                } recur
                            }
                        ]
                        },
                        Expr.Literal { Value: Atom result }
                    ]
                    }
                }]
                || !DistinctBindings(
                    key,
                    value,
                    product,
                    list
                )
                || !DistinctBindings(
                    key,
                    value,
                    product,
                    other
                )
                || !IsUnaryEntryTest(guard, AutoImportNames.IsAtom, key)
                || !IsUnaryEntryTest(check, AutoImportNames.IsList, list)
                || !IsEmptyListPattern(empty)
                || first.Name != key.Name || tested.Name != value.Name || tag.Name != key.Name || input.Name != other.Name
                || recur.Function != function.Name || !TryResolveOrdinaryCallTarget(convert, out var module)
                || ReadProductConstants(tuple.Items.Skip(1)) is not { } suffix)
            {
                return false;
            }

            string[] inputs = [value.Name, key.Name, product.Name];
            if (PlanConstantEffects(clear, inputs, result) is not { } onEmpty
                || PlanConstantEffects(enable, inputs, result) is not { } onList)
            {
                return false;
            }

            int nonAtom = Label();
            int rest = Label();
            int fallback = Label();
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            EmitProjectionTest(IsAtom, 1, failure);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 2);
            owner.Operand(XRegisterTag, 1);
            foreach (var item in suffix)
            {
                owner.LiteralOperand(item);
            }

            EmitProjectionTest(IsAtom, 0, nonAtom);
            owner.Op(ExactEqualTest, LabelTag, rest);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(disabled);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);

            Mark(nonAtom);
            owner.EmitNilTest(XRegisterTag, 0, rest);
            EmitSavedCallSequence(onEmpty);
            Mark(rest);
            EmitProjectionTest(IsNonemptyList, 0, fallback);
            EmitSavedCallSequence(onList);

            Mark(fallback);
            EmitFrameAllocation(2, 0, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            var at = EmitBranchCall(convert with { Module = module }, location);
            EmitBranchTail(recur, 0, at);

            return true;
        }

        private sealed record TagEffectCall(Expr.Call Call, CallArgumentConstructions Arguments, Expr.Call? Immediate);

        private sealed record TagUpdate(Expr.Call Selector, Expr.Call Prepare, Expr.Call Merge);

        private sealed record TagEffects(Atom Tag, List<TagEffectCall> Calls, TagUpdate? Update);

        private bool PlanEffectChain(
            Expr.Call call,
            Dictionary<string, int> saved,
            Dictionary<string, int> incoming,
            List<TagEffectCall> chain
        )
        {
            // Ordinary nested calls write X0. A second such input needs an
            // independent spill plan. Keep it on the general path.
            Expr.Call? prior = null;
            Expr.Call? immediate = null;
            if (!TryResolveOrdinaryCallTarget(call, out _)
                && !(call is { Function: AutoImportNames.AtomToBinary, DynamicRemote: false, Arguments.Count: 2 }
                    && owner.ResolvesErlangBif(call))
                || !call.Arguments.All(Collect) || prior is not null && immediate is not null)
            {
                return false;
            }

            if (prior is not null && !PlanEffectChain(
                prior,
                saved,
                incoming,
                chain
            ))
            {
                return false;
            }

            var inputs = chain.Count == 0 ? incoming : new Dictionary<string, int>();
            var slots = saved.Where(pair => !inputs.ContainsKey(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
            if (ReadCallArgumentConstructions(
                call.Arguments,
                -1,
                slots,
                inputs: inputs,
                isSelf: immediate is null ? null : value => ReferenceEquals(value, immediate),
                priorResult: prior,
                allowMovesOnly: true
            ) is not { } arguments)
            {
                return false;
            }

            chain.Add(new TagEffectCall(call, arguments, immediate));

            return true;

            bool Collect(Expr expr)
            {
                if (expr is Expr.Variable || AttributeLiteral.TryNormalizeConstant(expr, out _))
                {
                    return true;
                }
                if (expr is Expr.Tuple tuple)
                {
                    return tuple.Items.All(Collect);
                }
                if (expr is Expr.List list)
                {
                    return list.Items.All(Collect) && (list.Tail is null || Collect(list.Tail));
                }
                if (expr is not Expr.Call nested)
                {
                    return false;
                }
                if (IsImmediateBif(nested))
                {
                    if (immediate is not null)
                    {
                        return false;
                    }

                    immediate = nested;

                    return true;
                }
                if (prior is not null)
                {
                    return false;
                }

                prior = nested;

                return true;
            }
        }

        private TagEffects? ReadTagEffects(Clause row, Atom reply)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable key, var third]
                    }, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [.., Expr.Tuple { Items: [Expr.Literal status, var value] }] } body
                } || !reply.Equals(status.Value) || body.Items.Count < 2 || !DistinctBindings(key, state))
            {
                return null;
            }

            var saved = new Dictionary<string, int> { [key.Name] = 0 };
            var incoming = new Dictionary<string, int> { [state.Name] = 1 };
            TagUpdate? update = null;
            if (IsEffectWildcard(third) && value is Expr.Variable final && final.Name == state.Name)
            {
                saved.Add(state.Name, 1);
                incoming.Add(key.Name, 0);
            }
            else if (third is Erlang.Pattern.Variable items && DistinctBindings(items, key, state)
                && value is Expr.Case
                {
                    Value: Expr.Call selector, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable test], Body: Expr.Call
                        {
                            Arguments: [
                        Expr.Variable previous, Expr.Call prepare]
                        } merge
                    },
                    { Guard: null, Patterns: [var any], Body: Expr.Variable returned }]
                }
                && selector.Function == AutoImportNames.Node && IsImmediateBif(selector) && test.Name == key.Name && previous.Name == state.Name
                && MatchesVariables(prepare.Arguments, items) && IsEffectWildcard(any) && returned.Name == state.Name
                && TryResolveOrdinaryCallTarget(prepare, out _) && TryResolveOrdinaryCallTarget(merge, out _))
            {
                incoming.Add(key.Name, 3);
                incoming.Add(items.Name, 0);
                saved.Add(items.Name, 1);
                saved.Add(state.Name, 2);
                update = new TagUpdate(selector, prepare, merge);
            }
            else
            {
                return null;
            }

            var chain = new List<TagEffectCall>();
            foreach (var effect in body.Items.SkipLast(1))
            {
                if (effect is not Expr.Call call || !PlanEffectChain(
                    call,
                    saved,
                    incoming,
                    chain
                ))
                {
                    return null;
                }
            }

            return new TagEffects(tag, chain, update);
        }

        private bool TryEmitTagEffectRows(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var any, Erlang.Pattern.Variable state],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, Expr.Variable returned] }
                } || !IsEffectWildcard(any) || returned.Name != state.Name)
            {
                return false;
            }

            var choices = new SortedDictionary<Atom, TagEffects>(MapKeyOrder);
            (Atom Tag, Expr.Call Bif, Expr.Call Body)? pair = null;
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is
                    {
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom key },
                        Erlang.Pattern.Variable field]
                        }, Erlang.Pattern.Variable saved],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                            Left: Expr.Variable test, Right: Expr.Call { Function: AutoImportNames.Node } bif
                        },
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Call effect, Expr.Tuple
                            {
                                Items: [
                        Expr.Literal status, Expr.Variable result]
                            }]
                        }
                    } && pair is null && IsImmediateBif(bif) && test.Name == field.Name && DistinctBindings(field, saved)
                    && MatchesVariables(effect.Arguments, field, saved) && TryResolveOrdinaryCallTarget(effect, out _)
                    && reply.Equals(status.Value) && result.Name == saved.Name)
                {
                    pair = (key, bif, effect);
                    continue;
                }

                if (ReadTagEffects(clause, reply) is not { } row || !choices.TryAdd(row.Tag, row))
                {
                    return false;
                }
            }

            if (choices.Count < 2 || choices.Values.Any(row => row.Update is null) && choices.Values.Any(row => row.Update is not null))
            {
                return false;
            }

            bool updating = choices.Values.First().Update is not null;
            int wide = pair.HasValue ? Label() : 0;
            var branches = choices.Values.Reverse().Select(row => (Row: row, Entry: Label())).ToArray();
            int unchanged = updating ? Label() : 0;
            int narrow = pair.HasValue ? Label() : 0;
            int fallback = Label();
            if (pair.HasValue)
            {
                owner.EmitTupleArityDispatch(fallback, [(2, narrow), (3, wide)]);
                Mark(wide);
            }
            else
            {
                EmitTupleShapeTest(
                    XRegisterTag,
                    0,
                    3,
                    fallback
                );
            }

            // The fallback needs only the state. Project the last used
            // field into the dying tuple register before the tag switch.
            owner.EmitTuplePart(0, 0, 2);
            if (updating)
            {
                owner.EmitTuplePart(0, 1, 3);
                owner.EmitTuplePart(0, 2, 0);
            }
            else
            {
                owner.EmitTuplePart(0, 1, 0);
            }
            owner.EmitMembershipSelect(2, fallback, branches.Reverse().Select(branch => ((Term)branch.Row.Tag, branch.Entry)));
            foreach (var branch in branches)
            {
                Mark(branch.Entry);
                EmitTagEffects(branch.Row, reply, unchanged);
            }

            if (updating)
            {
                Mark(unchanged);
                EmitSavedReply(reply, 3);
            }

            if (pair is { } small)
            {
                Mark(narrow);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, small.Tag.Name, fallback);
                owner.EmitTuplePart(0, 1, 0);
                EmitNullaryValue(small.Bif, 2);
                owner.Op(ExactNotEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTypedRegister(2, AtomTypeBits);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                EmitBranchCall(small.Body, location);
                EmitSavedReply(reply, 1);
            }

            Mark(fallback);
            EmitOwnedRecordHeap(3, 2);
            EmitMessagePair(
                reply,
                XRegisterTag,
                1,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitSavedReply(Atom reply, int slots)
        {
            EmitOwnedRecordHeap(3, 0);
            EmitMessagePair(
                reply,
                YRegisterTag,
                slots - 1,
                0
            );
            owner.EmitFrameReturn(slots);
        }

        private void EmitTagEffects(TagEffects row, Atom reply, int unchanged)
        {
            int frame = row.Update is null ? 2 : 3;
            EmitFrameAllocation(row.Update is null ? 2 : 4, frame);
            if (row.Update is not null)
            {
                SaveOutgoingX(3, 0);
            }

            SaveOutgoingX(0, frame - 2);
            SaveOutgoingX(1, frame - 1);
            var at = location;
            foreach (var step in row.Calls)
            {
                bool trim = row.Update is null && ReferenceEquals(step, row.Calls[^1]);
                bool afterBuild = trim && step.Arguments.Loads.Count == 0;
                EmitCallArgumentConstructions(
                    step.Arguments,
                    -1,
                    afterConstruction: afterBuild ? () => EmitRangeTrim(1, 1) : null,
                    immediate: step.Immediate
                );
                if (trim && !afterBuild)
                {
                    EmitRangeTrim(1, 1);
                }

                at = EmitBranchCall(step.Call, at);
            }

            if (row.Update is not { } update)
            {
                EmitSavedReply(reply, 1);

                return;
            }

            EmitNullaryValue(update.Selector, 0);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(update.Prepare, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(update.Merge, at);
            EmitTaggedRegisterResult(reply);
            owner.EmitFrameReturn();
        }

        private static Term? ReadBoundResult(Expr expression)
        {
            if (expression is not Expr.Sequence block || block.Items.Count < 2)
            {
                return null;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var item in block.Items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var source }
                    || IsWildcard(variable) || !AttributeLiteral.TryNormalizeConstant(source, out var value, bindings)
                    || !bindings.TryAdd(variable.Name, value))
                {
                    return null;
                }
            }

            return AttributeLiteral.TryNormalizeConstant(block.Items[^1], out var constant, bindings) ? constant : null;
        }

        private bool TryEmitBoundClauseResults(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var first },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var second }]
                || ReadClosedListPattern(empty) is not Nil || ReadBoundResult(first) is not { } initial
                || ReadBoundResult(second) is not { } alternative)
            {
                return false;
            }

            int nil = Label();
            EmitProjectionTest(IsAtom, 0, nil);
            owner.EmitAtomTest(
                0,
                key.Name,
                failure,
                AtomTypeBits
            );
            owner.EmitLiteralReturn(alternative);
            Mark(nil);
            EmitProjectionTest(IsNil, 0, failure);
            owner.EmitLiteralReturn(initial);

            return true;
        }

        private bool TryEmitBoundMapResult(FunctionDefinition function)
        {
            if (function.Clauses is [{ Guard: null, Body: Expr.Sequence { Items: [.., Expr.Map { Base: null }] } block }]
                && ReadBoundResult(block) is { } closed)
            {
                owner.EmitLiteralReturn(closed);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call { Arguments: [] } produce },
                        Expr.Map { Base: Expr.Variable input, Fields.Count: > 0 } update]
                    }
                }]
                || IsWildcard(value) || value.Name != input.Name || !TryResolveOrdinaryCallTarget(produce, out _)
                || update.FailureSourceLine <= 0)
            {
                return false;
            }

            var fields = new SortedDictionary<Atom, Term>(MapKeyOrder);
            foreach (var field in update.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } }
                    || !TryFoldSourceConstant(field.Value, out var literal) || !fields.TryAdd(key, literal))
                {
                    return false;
                }
            }

            int bad = Label();
            EmitFrameAllocation(0, 0);
            EmitBranchCall(produce, location);
            EmitMapTypeTest(0, bad);
            EmitMapInstruction(
                false,
                0,
                0,
                1,
                fields.Count
            );
            foreach (var (key, literal) in fields)
            {
                owner.LiteralOperand(key);
                owner.LiteralOperand(literal);
            }

            owner.EmitFrameReturn(0);
            Mark(bad);
            EmitBadMapTuple(0);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 0);

            return true;
        }

        private (Integer Index, Atom Key)? ReadConjunctiveTag(Expr? guard, Erlang.Pattern.Variable parameter)
        {
            if (guard is Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: var type, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                        Left: Expr.Call
                        {
                            Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable input]
                        } part,
                        Right: Expr.Literal { Value: Atom key }
                    }
                } && !IsWildcard(parameter) && input.Name == parameter.Name && owner.ResolvesErlangBif(part)
                && IsUnaryEntryTest(type, AutoImportNames.IsTuple, parameter))
            {
                return (index, key);
            }

            return null;
        }

        private void EmitConjunctiveTag((Integer Index, Atom Key) tag, int source, int failure)
        {
            EmitProjectionTest(IsTuple, source, failure);
            EmitElementInstruction(failure);
            owner.LiteralOperand(tag.Index);
            owner.EmitTypedRegister(source, TupleTypeBits);
            owner.Operand(XRegisterTag, source);
            owner.EmitAtomTest(source, tag.Key.Name, failure);
        }

        private bool TryEmitTupleTagGuard(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state], Guard: var guard,
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable other],
                    Body: Expr.Variable fallback
                } last]
                || !HasUnconditionalParameters(last) || IsWildcard(other) || fallback.Name != other.Name
                || !DistinctBindings(input, state) || state.Name != result.Name
                || ReadConjunctiveTag(guard, input) is not { } selector)
            {
                return false;
            }

            int bad = Label();
            EmitConjunctiveTag(selector, 0, bad);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(tag, 1);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitPreparedPairResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal first, Expr.Call { Arguments: [] } prepare] } action,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable data]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom a }, Expr.Variable result] }
                        },
                        {
                            Guard: var guard, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable reason, Erlang.Pattern.Variable extra]
                                }]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom b }, Expr.Variable failure] }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable unchanged }]
                    }
                }]
                || IsWildcard(data) || data.Name == unused.Name || result.Name != data.Name || !DistinctBindings(reason, extra)
                || reason.Name != failure.Name || IsWildcard(other) || other.Name != unchanged.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(action, out _)
                || ReadConjunctiveTag(guard, extra) is not { } selector)
            {
                return false;
            }

            int triple = Label();
            int pair = Label();
            int bad = Label();
            EmitFrameAllocation(0, 0);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(first.Value, 0);
            EmitBranchCall(action, at);
            owner.EmitTupleArityDispatch(bad, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, ok.Name, bad);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 2, 0);
            EmitWrappingPair(a, 0);
            owner.EmitFrameReturn(0);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, error.Name, bad);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, bad);
            owner.EmitTuplePart(1, 1, 2);
            EmitConjunctiveTag(selector, 2, bad);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(1, 0, 0);
            EmitWrappingPair(b, 0);
            owner.EmitFrameReturn(0);
            Mark(bad);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitSelfFallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved,
                            Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Literal option] } lookup
                        },
                            Expr.Case
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.OrElse, Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: Expr.Literal marker
                                },
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Call project,
                                    Right: Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self
                                }
                            }
                        } decision]
                    }
                }]
                || !DistinctBindings(input, saved) || saved.Name != tested.Name || !MatchesVariables(project.Arguments, saved)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(project, out _)
                || !owner.ResolvesErlangBif(self) || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Sequence { Items: [var effect, Expr.Literal result] }
                || DiscardedCall(effect) is not { Arguments: [Expr.Variable argument, Expr.Literal mode] } perform
                || argument.Name != input.Name || !TryResolveOrdinaryCallTarget(perform, out _)
                || no is not Expr.Call fallback || !MatchesVariables(fallback.Arguments, saved, input)
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            int same = Label();
            int different = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(option.Value, 1);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            owner.Op(ExactNotEqualTest, LabelTag, same);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            at = EmitBranchCall(project, at);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, self.Function, 0));
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, different);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(1, PidTypeBits);
            Mark(same);
            owner.EmitConstant(mode.Value, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(perform, at);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(different);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(fallback, 2, at);

            return true;
        }

        private bool TryEmitFlagEffects(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable],
                    Body: Expr.Sequence { Items: [var first, Expr.Tuple { Items: [Expr.Literal tag, var reference] }] }
                },
                {
                    Guard: null, Body: Expr.Sequence { Items: [var second, Expr.Literal fallback] }
                } other]
                || !HasUnconditionalParameters(other) || ReadExternalFunctionLiteral(reference) is not { } target
                || DiscardedCall(first) is not { Arguments: [Expr.Literal key, Expr.Literal value] } direct
                || DiscardedCall(second) is not
                { Arguments: [Expr.Literal next, Expr.Call { Arguments: [Expr.Literal argument] } prepare] } indirect
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !SupportsFixedEffect(direct) || !SupportsFixedEffect(indirect))
            {
                return false;
            }

            int ordinary = Label();
            owner.EmitAtomTest(0, marker.Name, ordinary);
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(value.Value, 1);
            owner.EmitConstant(key.Value, 0);
            EmitBranchCall(direct, location);
            owner.EmitConstant(Term.Tuple(tag.Value, target), 0);
            owner.EmitFrameReturn(0);
            Mark(ordinary);
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(argument.Value, 0);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(next.Value, 0);
            EmitBranchCall(indirect, at);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool SupportsFixedEffect(Expr.Call call) =>
            TryResolveOrdinaryCallTarget(call, out _) || call is { DynamicRemote: false, Module: ErlangModuleNames.Module }
                && !IsControlTransfer(call.Function, call.Arguments.Count);

        private sealed record TupleEffectRow(
            Atom Key,
            Expr.Call Action,
            Term? Prefix,
            Term? Options
        );

        private bool TryEmitRetainedTupleCalls(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 2)
            {
                return false;
            }

            var rows = new SortedDictionary<int, TupleEffectRow>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom key }, ..]
                        } tuple, Erlang.Pattern.Variable state],
                        Body: Expr.Sequence { Items: [var operation, Expr.Variable result] }
                    }
                    || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister
                    || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable) || result.Name != state.Name)
                {
                    return false;
                }

                var parameters = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                if (!DistinctBindings([state, .. parameters]))
                {
                    return false;
                }

                TupleEffectRow plan;
                if (DiscardedCall(operation) is { Arguments: [Expr.List { Tail: null } arguments] } consume
                    && MatchesVariables(arguments.Items, parameters) && TryResolveOrdinaryCallTarget(consume, out _))
                {
                    plan = new(
                        key,
                        consume,
                        null,
                        null
                    );
                }
                else if (operation is Expr.Case
                {
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable first] }, Expr.Variable second, var extra]
                    } action,
                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Literal }]
                } && parameters.Length == 2 && parameters[0].Name == first.Name && parameters[1].Name == second.Name
                    && (IsWildcard(ignored) || DistinctBindings([state, ignored, .. parameters]))
                    && TryFoldSourceConstant(extra, out var options) && SupportsFixedEffect(action))
                {
                    plan = new(
                        key,
                        action,
                        tag.Value,
                        options
                    );
                }
                else
                {
                    return false;
                }

                if (!rows.TryAdd(tuple.Items.Count, plan))
                {
                    return false;
                }
            }

            var branches = rows.Reverse().Select(row => (Arity: row.Key, Row: row.Value, Entry: Label())).ToArray();
            owner.EmitTupleArityDispatch(failure, branches.Reverse().Select(branch => (branch.Arity, branch.Entry)).ToArray());
            foreach (var (arity, row, label) in branches)
            {
                Mark(label);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, row.Key.Name, failure);
                EmitFrameAllocation(2, 1, row.Prefix is null ? (arity - 1) * 2 : 3);
                SaveOutgoingX(1, 0);
                if (row.Prefix is null)
                {
                    for (int index = 1; index < arity; index++)
                    {
                        owner.EmitTuplePart(0, index, index + 1 == arity ? 0 : index);
                    }

                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        0
                    );
                    for (int index = arity - 2; index > 0; index--)
                    {
                        EmitFormatCons(
                            XRegisterTag,
                            index,
                            XRegisterTag,
                            0,
                            0
                        );
                    }
                }
                else
                {
                    owner.EmitTuplePart(0, 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(row.Prefix);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitTuplePart(0, 2, 0);
                    owner.EmitConstant(row.Options!, 2);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }

                EmitBranchCall(row.Action, location);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }

            return true;
        }
    }
}
