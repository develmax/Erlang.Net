using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedCarrierPipeline(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable request, Erlang.Pattern.Variable options],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable payload] },
                                Value: Expr.Match { Pattern: Erlang.Pattern.Variable carrier, Value: Expr.Call read }
                            } match,
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable selected,
                                Value: Expr.Call { Arguments: [Expr.Call first, Expr.Call second] } merge
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable resolved,
                                Value: Expr.Call { Arguments: [Expr.Call find, Expr.Variable key, Expr.Variable parameters, Expr.Variable original] } choose
                            },
                        Expr.Call { Arguments: [Expr.Variable result, Expr.Variable packet, Expr.Call extra] } finish
                    ]
                        }
                    }]
                || !IsEffectWildcard(ignored) || !DistinctBindings(
                    request,
                    options,
                    payload,
                    carrier,
                    selected,
                    resolved
                )
                || !MatchesVariables(first.Arguments, payload) || !MatchesVariables(second.Arguments, options)
                || !MatchesVariables(find.Arguments, selected, options) || !MatchesVariables(extra.Arguments, options)
                || key.Name != selected.Name || parameters.Name != options.Name || original.Name != carrier.Name
                || result.Name != resolved.Name || packet.Name != request.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(first, out _)
                || !TryResolveOrdinaryCallTarget(second, out _) || !TryResolveOrdinaryCallTarget(merge, out _)
                || !TryResolveOrdinaryCallTarget(find, out _) || !TryResolveOrdinaryCallTarget(choose, out _)
                || !TryResolveOrdinaryCallTarget(extra, out _) || !HasOrdinaryClosedTryTarget(finish))
            {
                return false;
            }

            Term? prefix = null;
            if (read.Arguments is [Expr.Literal literal, Expr.Variable input] && input.Name == request.Name)
            {
                prefix = literal.Value;
            }
            else if (!MatchesVariables(read.Arguments, request))
            {
                return false;
            }

            int fail = Label();
            EmitBranchFrame(2, 2);
            if (prefix is not null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(prefix, 0);
            }

            // The alias owns the whole tuple while X0 is destructively projected.
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                fail
            );
            owner.EmitTuplePart(0, 1, 0);
            at = EmitBranchCall(first, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(second, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(merge, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 1);
            at = EmitBranchCall(find, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 2);
            EmitRangeTrim(2, 2);
            at = EmitBranchCall(choose, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(extra, at);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(finish, 2, at);
            Mark(fail);
            EmitAccumulatorMatchFailure(
                match,
                read,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitCheckedCarrierChoices(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [.., var custom, var standard, var ready]
                || function.Clauses.Count < 5 || function.Arity != 4 || function.Clauses.Any(row => row.Guard is not null)
                || custom.Patterns is not [Erlang.Pattern.Literal { Value: Atom sentinel }, Erlang.Pattern.Variable key, MapPattern
                {
                    Fields: [
                        {
                            Key: Expr.Literal { Value: Atom field }, Value: Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Variable module, Erlang.Pattern.Variable name, Erlang.Pattern.Variable tail]
                            }
                        }]
                }, Erlang.Pattern.Variable info]
                || custom.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                        Value: Expr.Variable checkedInfo
                    },
                    Expr.Call
                    {
                        Arguments: [Expr.Variable m, Expr.Variable f, Expr.List
                        {
                            Items: [Expr.Variable argument, Expr.Variable first, Expr.Variable second], Tail: Expr.Variable extra
                        }]
                    } apply]
                }
                || !DistinctBindings(
                    key,
                    module,
                    name,
                    tail,
                    info,
                    a,
                    b
                ) || !IsApplyBif(apply)
                || checkedInfo.Name != info.Name || m.Name != module.Name || f.Name != name.Name || extra.Name != tail.Name
                || key.Name != argument.Name || a.Name != first.Name || b.Name != second.Name
                || standard.Patterns is not [Erlang.Pattern.Literal initial, Erlang.Pattern.Variable value, var any, Erlang.Pattern.Variable carrier]
                || !sentinel.Equals(initial.Value) || !IsEffectWildcard(any)
                || standard.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                        Value: Expr.Variable original
                    },
                    Expr.Call finish]
                }
                || !DistinctBindings(
                    value,
                    carrier,
                    left,
                    right
                ) || carrier.Name != original.Name
                || !MatchesVariables(
                    finish.Arguments,
                    value,
                    left,
                    right
                ) || !HasOrdinaryClosedTryTarget(finish)
                || ready.Patterns[0] is not Erlang.Pattern.Variable result || !ready.Patterns.Skip(1).All(IsEffectWildcard)
                || ready.Body is not Expr.Variable returned || result.Name != returned.Name
                || !HasOnlyLocalCalls(function, function.Arity, HasPair))
            {
                return false;
            }

            var terminals = new SortedDictionary<Atom, Expr>(MapKeyOrder);
            foreach (var row in function.Clauses.Take(function.Clauses.Count - 3))
            {
                if (row.Patterns is not [Erlang.Pattern.Literal test, var unused, MapPattern
                    {
                        Fields: [{ Key: Expr.Literal option, Value: Erlang.Pattern.Literal { Value: Atom tag } }]
                    }, var discard]
                    || !IsEffectWildcard(unused) || !IsEffectWildcard(discard)
                    || !sentinel.Equals(test.Value) || !field.Equals(option.Value)
                    || row.Body is not Expr.Literal && !IsImmediateBif(row.Body)
                    || !terminals.TryAdd(tag, row.Body))
                {
                    return false;
                }
            }

            // The selector is dead on its literal edge. Reuse X0 for the
            // field and postpone the callback projections until the last cons.
            int atoms = Label();
            var alternatives = terminals.Keys.Reverse()
                .Select(atom => (Key: atom, Target: Label())).ToArray();
            int fallback = Label();
            int passthrough = Label();
            owner.Op(ExactEqualTest, LabelTag, passthrough);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel);
            owner.Op(IsMap, LabelTag, fallback);
            owner.Operand(XRegisterTag, 2);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                fallback,
                (field, XRegisterTag, 0)
            );
            owner.Op(IsTuple, LabelTag, atoms);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 4);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTuplePart(3, 0, 4);
            owner.EmitTuplePart(3, 1, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 4), 2, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(apply, location);
            Mark(atoms);
            owner.EmitMembershipSelect(0, fallback, alternatives.Reverse().Select(pair => ((Term)pair.Key, pair.Target)));
            foreach (var alternative in alternatives)
            {
                Mark(alternative.Target);
                if (terminals[alternative.Key] is Expr.Literal stopped)
                {
                    owner.EmitConstant(stopped.Value, 0);
                }
                else
                {
                    EmitNullaryValue((Expr.Call)terminals[alternative.Key], 0);
                }
                owner.instructions.WriteByte(Return);
            }

            Mark(fallback);
            owner.EmitTuplePart(3, 0, 0);
            owner.EmitTuplePart(3, 1, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(finish, location);
            Mark(passthrough);
            owner.instructions.WriteByte(Return);

            return true;

            static bool HasPair(FunctionDefinition caller, Expr.Call call)
            {
                // Only a dominating check on the same single-assignment
                // variable justifies eliminating badmatch in both arms.
                if (call.Arguments[3] is not Expr.Variable alias)
                {
                    return false;
                }

                foreach (var row in caller.Clauses)
                {
                    if (row.Body is not Expr.Sequence sequence)
                    {
                        continue;
                    }

                    bool proven = false;
                    foreach (var item in sequence.Items)
                    {
                        if (ReferenceEquals(item, call) || item is Expr.Match bound && ReferenceEquals(bound.Value, call))
                        {
                            return proven;
                        }
                        if (item is Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items.Count: 2 },
                                Value: Expr.Match { Pattern: Erlang.Pattern.Variable saved }
                            } && saved.Name == alias.Name)
                        {
                            proven = true;
                        }
                    }
                }

                return false;
            }
        }

        private ProductResultPlan? ReadSelectedProductResult(
            ActionShape request,
            ActionShape root,
            Expr body,
            Expr handler,
            Erlang.Pattern.Variable reason
        )
        {
            if (request is not { Alias: { } input, Members: [{ Shape: Erlang.Pattern.Variable source } attribute] }
                || root is not { Alias: { } original, Members: [{ Shape: Erlang.Pattern.Variable child } member] }
                || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: var shape, Value: Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call prepare } } match,
                    Expr.Case
                    {
                        Value: Expr.Call selector,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom test }],
                            Body: Expr.Tuple
                            {
                                Items: [var first, var path, Expr.Variable key,
                                    Expr.List { Tail: null, Items: [var prefix, Expr.Tuple { Items: [var a, var b, Expr.Variable forwarded] }] }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Variable lhs, Erlang.Pattern.Variable rhs,
                                        Erlang.Pattern.Variable rest]
                                    }, Value: Expr.Call consume
                                },
                                    Expr.Tuple
                                {
                                    Items: [var next, var target, Expr.Variable last,
                                        Expr.List
                                    {
                                        Tail: null, Items: [Expr.Tuple
                                        {
                                            Items: [var c, var d, Expr.Tuple
                                            { Items: [var e, Expr.Variable right, Expr.Variable left] }]
                                        }]
                                    }]
                                }
                                ]
                            }
                        }
                        ]
                    }
                ]
                }
                || ReadActionShape(shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable field } column] } product
                || !MatchesVariables(prepare.Arguments, [original, input]) || !TryResolveOrdinaryCallTarget(prepare, out var module)
                || !MatchesVariables(selector.Arguments, [field, input]) || DirectiveTarget(selector) is not { } choice
                || !MatchesVariables(consume.Arguments, [input, saved]) || DirectiveTarget(consume) is not { } build
                || !HasFixedTupleResult(build, 3)
                || choice.Clauses is not [{ Body: Expr.Case { Clauses: [var yes, var no] } }, var fail]
                || !Returns(yes, test) || !Returns(no, other) || !Returns(fail, other) || other.Equals(test)
                || !SameActionTag(root, product) || key.Name != saved.Name || forwarded.Name != input.Name
                || left.Name != lhs.Name || right.Name != rhs.Name || last.Name != rest.Name
                || !TryFoldSourceConstant(first, out var tag) || !TryFoldSourceConstant(path, out var initial)
                || !TryFoldSourceConstant(prefix, out var head) || !TryFoldSourceConstant(a, out var action)
                || !TryFoldSourceConstant(b, out var mode) || !TryFoldSourceConstant(next, out var result)
                || ReadCheckedEventConstant(target) is not { } resume
                || !TryFoldSourceConstant(c, out var kind) || !TryFoldSourceConstant(d, out var keyValue)
                || !TryFoldSourceConstant(e, out var marker)
                || handler is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable changed, Value: Expr.RecordUpdate
                        { Fields: [{ Value: Expr.Variable replacement } update] } edit
                    },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable updated, Value: Expr.RecordUpdate
                        { Fields: [{ Value: Expr.Variable updatedChild } undo] } modify
                    },
                    Expr.Call { Arguments: [Expr.Variable why, var returnTo, Expr.Variable returned] } recovery
                ]
                }
                || !IsEventUpdate(edit, child) || !root.Matches(modify) || undo.Index != member.Index
                || updatedChild.Name != changed.Name || replacement.Name != source.Name
                || returned.Name != updated.Name || why.Name != reason.Name || ReadCheckedEventConstant(returnTo) is not { } restored
                || !TryResolveOrdinaryCallTarget(recovery, out var recoveryModule)
                || !DistinctBindings(
                    input,
                    original,
                    source,
                    child,
                    reason,
                    saved,
                    field,
                    lhs,
                    rhs,
                    rest,
                    changed,
                    updated
                ))
            {
                return null;
            }

            owner.exhaustedAtomSelections.Add((owner.nextLabel - 1, selector.Function, selector.Arguments.Count));

            return new(Emit, BadInput, BadOutput);

            static bool Returns(Clause clause, Atom value) => clause.Body is Expr.Literal literal && literal.Value.Equals(value);

            void Emit(MergedEventLabels labels)
            {
                EmitFrameAllocation(3, 4);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
                owner.Op(TryEnter, YRegisterTag, 3);
                owner.Operand(LabelTag, labels.Caught);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                var at = EmitBranchCall(prepare with
                {
                    Module = module
                }, location);
                SaveOutgoingX(0, 0);
                product.Check(this, 0, labels.BadInput);
                owner.EmitTuplePart(0, column.Index, 0);
                ReloadOutgoingY(2, 1);
                at = EmitBranchCall(selector, at);
                owner.EmitAtomTest(0, test.Name, labels.Alternate);
                EmitOwnedRecordHeap(13, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(action);
                owner.LiteralOperand(mode);
                owner.Operand(YRegisterTag, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.LiteralOperand(head), 0, 0);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(tag);
                owner.LiteralOperand(initial);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(Jump, LabelTag, labels.Join);
                Mark(labels.Alternate);
                ReloadOutgoingY(0, 1);
                owner.EmitSlotKills([0]);
                ReloadOutgoingY(2, 0);
                at = EmitBranchCall(consume, at);
                EmitOwnedRecordHeap(15, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitTuplePart(0, 2, 0);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(kind);
                owner.LiteralOperand(keyValue);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(result);
                owner.LiteralOperand(resume);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                Mark(labels.Join);
                owner.Op(TryEnd, YRegisterTag, 3);
                owner.EmitFrameReturn(4);

                Mark(labels.Caught);
                EmitCaughtClass(3, labels.Category, labels.Propagate);
                labels.Failure.Check(this, 1, labels.Propagate);
                owner.EmitTuplePart(
                    1,
                    member.Index,
                    0,
                    YRegisterTag
                );
                EmitDetailRecordTest(
                    0,
                    edit.Arity,
                    Term.A(edit.Name),
                    labels.BadOutput
                );
                EmitOwnedRecordHeap(edit.Arity + root.Width + 2, 2);
                owner.EmitTuplePart(
                    2,
                    attribute.Index,
                    2,
                    YRegisterTag
                );
                EmitOwnedRecordUpdate(
                    edit.Arity,
                    XRegisterTag,
                    0,
                    0,
                    [(update.Index, XRegisterTag, 2, null)]
                );
                EmitOwnedRecordUpdate(
                    root.Width,
                    YRegisterTag,
                    1,
                    2,
                    [(member.Index, XRegisterTag, 0, null)],
                    operandType: TupleTypeBits
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitConstant(restored, 1);
                EmitPreparedFrameTail(new EntryCall(
                    recovery,
                    recoveryModule,
                    [],
                    []
                ), at, 4);
                EmitPropagatedCatch(labels.Propagate);
            }

            void BadInput()
            {
                owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            void BadOutput()
            {
                owner.EmitLine(new(edit.FailureSourceFile ?? location.File, edit.FailureSourceLine));
                owner.Op(BadRecord, XRegisterTag, 0);
            }
        }
    }
}
