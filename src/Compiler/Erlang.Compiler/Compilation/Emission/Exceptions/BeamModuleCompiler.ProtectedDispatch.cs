using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The exception token is dead after try_case. Reuse it for the
        // exception reason while the raw trace is converted, before any calls.
        private bool TryEmitProtectedDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var parameters,
                        Body: Expr.Try
                        {
                            Clauses.Count: 0, After: null,
                            Body: Expr.Call
                            {
                                DynamicRemote: true,
                                Arguments: [Expr.Literal { Value: Atom target }, Expr.Variable member, Expr.List { Tail: null } forwarded]
                            } apply,
                            Catches: [
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, var shape, var unused] }],
                                Body: Expr.Call direct
                            },
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Tuple { Items: [var category, Erlang.Pattern.Variable reason, Erlang.Pattern.Variable stack] }],
                                Body: Expr.Sequence handler
                            }
                        ]
                        }
                    }]
                || !IsEffectWildcard(unused)
                || ReadEventRecord(shape) is not { Alias: { } alias, Fields.Count: 0 } record
                || parameters.Any(input => input is not Erlang.Pattern.Variable)
                || !TryResolveOrdinaryCallTarget(direct, out var directModule))
            {
                return false;
            }

            var args = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, args) || names.Contains(alias.Name) || !BindOnce(names, reason, stack)
                || !MatchesVariables(forwarded.Items, args[1..]) || member.Name != args[0].Name
                || !MatchesVariables(
                    direct.Arguments,
                    alias,
                    args[0],
                    args[^1]
                ))
            {
                return false;
            }

            Atom? other = (category as Erlang.Pattern.Literal)?.Value as Atom;
            if (other is null ? !IsEffectWildcard(category) : other.Name == kind.Name)
            {
                return false;
            }

            var body = handler.Items.ToArray();
            if (body.Length == 0)
            {
                return false;
            }

            var expanded = body[0] switch
            {
                Expr.Apply
                {
                    Function: Expr.Fun
                    {
                        SelfName: null, Clauses: [{ Guard: null, Patterns.Count: 0, Body: Expr.Sequence nested }]
                    },
                    Arguments.Count: 0
                } => nested,
                Expr.Block { Body: Expr.Sequence block } => block,
                Expr.Sequence sequence => sequence,
                _ => null
            };
            if (expanded is not null)
            {
                if (expanded.Items.Count != 2)
                {
                    return false;
                }
                body = [.. expanded.Items, .. body.Skip(1)];
            }

            if (body is not [var lookup, var effect, .., Expr.Call
                {
                    Arguments: [var value, Expr.Variable keptName, Expr.Variable keptState]
                } resume]
                || keptName.Name != args[0].Name || keptState.Name != args[^1].Name
                || !TryResolveOrdinaryCallTarget(resume, out var resumeModule)
                || ReadConditionalTraceEffect(
                    lookup,
                    effect,
                    reason,
                    stack,
                    names
                ) is not { } emitEffect)
            {
                return false;
            }

            Action prepare;
            if (body.Length == 3 && TryFoldSourceConstant(value, out var constant))
            {
                prepare = () => owner.EmitConstant(constant, 0);
            }
            else if (body is [_, _,
                Expr.Match
            {
                Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                {
                    Value: Expr.Variable selector,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal test], Body: var success },
                    { Guard: null, Patterns: [var fallback], Body: var miss }
                        ]
                }
            },
                Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var construction }, _]
                && IsEffectWildcard(fallback) && selector.Name == args[0].Name && BindOnce(names, selected, result)
                && value is Expr.Variable input && input.Name == result.Name
                && TryFoldSourceConstant(success, out var yes) && TryFoldSourceConstant(miss, out var no)
                && ReadProjectionFields(construction) is { Count: > 0 } fields)
            {
                var items = new List<Term?>();
                foreach (var field in fields)
                {
                    if (field is Expr.Variable from && from.Name == selected.Name)
                    {
                        items.Add(null);
                    }
                    else if (TryFoldSourceConstant(field, out var literal))
                    {
                        items.Add(literal);
                    }
                    else
                    {
                        return false;
                    }
                }
                bool atom = HasOnlyLocalCalls(function, args.Length, (_, call) => FoldLiteralMatch(call.Arguments[0]) is Expr.Literal { Value: Atom });
                prepare = () =>
                {
                    int otherwise = Label();
                    int join = Label();
                    owner.Op(ExactEqualTest, LabelTag, otherwise);
                    if (atom)
                    {
                        owner.EmitTypedRegister(3, AtomTypeBits, registerTag: YRegisterTag);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, 3);
                    }
                    owner.LiteralOperand(test.Value);
                    owner.EmitConstant(yes, 0);
                    owner.Op(Jump, LabelTag, join);
                    Mark(otherwise);
                    owner.EmitConstant(no, 0);
                    Mark(join);
                    EmitOwnedRecordHeap(items.Count + 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, items.Count);
                    foreach (var item in items)
                    {
                        if (item is null)
                        {
                            owner.Operand(XRegisterTag, 0);
                        }
                        else
                        {
                            owner.LiteralOperand(item);
                        }
                    }
                };
            }
            else
            {
                return false;
            }

            int caught = Label();
            int matched = other is null ? -1 : Label();
            int alternative = Label();
            int propagate = -1;
            EmitFrameAllocation(args.Length, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(args.Length - 1, 2);
            SaveOutgoingX(0, 3);
            owner.Op(TryEnter, YRegisterTag, 4);
            owner.Operand(LabelTag, caught);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                args.Length
            );
            for (int i = 1; i < args.Length; i++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    i,
                    XRegisterTag,
                    i - 1
                );
            }
            owner.EmitConstant(target, args.Length - 1);
            owner.EmitCallLine(apply, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, args.Length - 1);
            owner.Op(TryEnd, YRegisterTag, 4);
            owner.EmitFrameReturn(5);

            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 4);
            SaveOutgoingX(1, 4);
            if (other is null)
            {
                owner.EmitAtomTest(
                    0,
                    kind.Name,
                    alternative,
                    AtomTypeBits
                );
            }
            else
            {
                propagate = Label();
                (Atom Key, int Target)[] branches = [(kind, matched), (other, alternative)];
                EmitAtomMatrixSelection(
                    0,
                    propagate,
                    branches.OrderBy(pair => pair.Key, Comparer<Atom>.Create(
                        (left, right) => TermOrder.Compare(left, right, exact: true))),
                    AtomTypeBits
                );
                Mark(matched);
            }
            owner.EmitRecordTest(
                other is null ? alternative : propagate,
                XRegisterTag,
                1,
                record.Tag,
                record.Count
            );
            ReloadOutgoingY(2, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(3, 1);
            EmitPreparedFrameTail(new EntryCall(
                direct,
                directModule,
                [],
                []
            ), location, 5);
            Mark(alternative);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            SaveOutgoingX(0, 1);
            emitEffect();
            if (body.Length > 3)
            {
                prepare();
            }
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            if (body.Length == 3)
            {
                prepare();
            }
            EmitPreparedFrameTail(new EntryCall(
                resume,
                resumeModule,
                [],
                []
            ), location, 5);
            if (other is not null)
            {
                EmitUncaughtException(propagate);
            }

            return true;
        }

        private sealed record TraceFrameLayout(
            int Setting,
            int Stack,
            int Reason,
            int[] Expired,
            CursorBlock Keep,
            CursorBlock Ready,
            CursorBlock Done
        );

        private Action? ReadConditionalTraceEffect(
            Expr lookup,
            Expr effect,
            Erlang.Pattern.Variable reason,
            Erlang.Pattern.Variable stack,
            HashSet<string> names,
            TraceFrameLayout? layout = null
        )
        {
            if (lookup is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable setting, Value: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [var key] } get,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal sentinel], Body: var fallback },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable found], Body: Expr.Variable identity }
                        ]
                    }
                }
                || !owner.ResolvesErlangBif(get) || !TryFoldSourceConstant(key, out var lookupKey)
                || !TryFoldSourceConstant(fallback, out var substitute) || !BindOnce(names, found, setting)
                || identity.Name != found.Name
                || effect is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable current, var limit] } compare,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal skip], Body: var ignored },
                    {
                        Guard: null, Patterns: [var otherwise],
                        Body: Expr.Call
                        {
                            Arguments: [var level, Expr.Variable actual,
                                    Expr.Map
                            {
                                Base: null, Fields: [
                                { Exact: false, Key: Expr.Literal { Value: Atom fixedKey }, Value: var fixedExpr },
                                {
                                    Exact: false, Key: Expr.Literal { Value: Atom dynamicKey },
                                    Value: Expr.List { Tail: null, Items: var payload }
                                }
                                        ]
                            },
                                    var extra]
                        } write
                    }
                    ]
                } || !TryFoldSourceConstant(ignored, out _) || !IsEffectWildcard(otherwise)
                || current.Name != setting.Name || actual.Name != setting.Name || fixedKey.Name == dynamicKey.Name
                || !TryFoldSourceConstant(limit, out var threshold) || !TryFoldSourceConstant(level, out var label)
                || !TryFoldSourceConstant(fixedExpr, out var detail) || !TryFoldSourceConstant(extra, out var context)
                || !TryResolveOrdinaryCallTarget(compare, out var compareModule)
                || !TryResolveOrdinaryCallTarget(write, out var writeModule)
                || payload.Count == 0)
            {
                return null;
            }

            var pairs = new List<(Term Tag, int Slot)>();
            foreach (var item in payload)
            {
                if (item is not Expr.Tuple { Items: [var tag, Expr.Variable value] }
                    || !TryFoldSourceConstant(tag, out var literal) || value.Name != reason.Name && value.Name != stack.Name)
                {
                    return null;
                }
                pairs.Add((literal, value.Name == reason.Name ? layout?.Reason ?? 4 : layout?.Stack ?? 1));
            }

            var keep = layout?.Keep ?? new CursorBlock();
            var ready = layout?.Ready ?? new CursorBlock();
            var done = layout?.Done ?? new CursorBlock();
            int slot = layout?.Setting ?? 0;
            if (layout is not null)
            {
                keep.Emit = Keep;
                ready.Emit = Ready;

                return Begin;
            }

            return () =>
            {
                keep.Label = Label();
                ready.Label = Label();
                done.Label = Label();
                Begin();
                Mark(keep.Label);
                Keep();
                Mark(ready.Label);
                Ready();
                Mark(done.Label);
            };

            void Begin()
            {
                owner.Op(BifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
                owner.LiteralOperand(lookupKey);
                owner.Operand(XRegisterTag, 0);
                owner.Op(ExactEqualTest, LabelTag, keep.Label);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(sentinel.Value);
                owner.EmitConstant(substitute, slot, YRegisterTag);
                JumpTo(ready.Label);
            }

            void Keep() => SaveOutgoingX(0, slot);

            void Ready()
            {
                owner.EmitConstant(threshold, 1);
                if (layout is not null)
                {
                    owner.EmitSlotKills(layout.Expired);
                }

                ReloadOutgoingY(slot, 0);
                var at = EmitBranchCall(compare with
                {
                    Module = compareModule
                }, location);
                owner.Op(ExactNotEqualTest, LabelTag, done.Label);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(skip.Value);
                EmitOwnedRecordHeap(pairs.Count * (3 + ConsHeapWords), 0);
                for (int i = pairs.Count - 1; i >= 0; i--)
                {
                    int cursor = i == pairs.Count - 1 ? 0 : 1;
                    owner.EmitTupleHeader(XRegisterTag, 2, cursor);
                    owner.LiteralOperand(pairs[i].Tag);
                    owner.Operand(YRegisterTag, pairs[i].Slot);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, cursor), cursor == 0 ? null : 0, 0);
                }
                owner.Op(PutMapAssoc, LabelTag, 0);
                owner.LiteralOperand(new MapTerm([]));
                owner.Operand(XRegisterTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                foreach (var field in new[] { fixedKey, dynamicKey }.OrderBy(tag => tag, Comparer<Atom>.Create(
                    (a, b) => TermOrder.Compare(a, b, exact: true))))
                {
                    owner.LiteralOperand(field);
                    if (field.Name == fixedKey.Name)
                    {
                        owner.LiteralOperand(detail);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                }
                ReloadOutgoingY(slot, 1);
                owner.EmitConstant(context, 3);
                owner.EmitSlotKills([slot, layout?.Stack ?? 1, layout?.Reason ?? 4]);
                owner.EmitConstant(label, 0);
                EmitBranchCall(write with
                {
                    Module = writeModule
                }, at);
            }
        }
    }
}
