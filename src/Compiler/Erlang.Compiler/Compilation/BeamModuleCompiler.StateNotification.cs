using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NotificationEffect(
            Expr.Call Call,
            string? Module,
            Term Level,
            Term Format,
            Term Context,
            Term Result
        );

        private NotificationEffect? ReadNotificationEffect(Expr body, string message, string state)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Call
                    {
                        Arguments: [
                    var level, var format, Expr.List { Items: [Expr.Variable argument], Tail: null }, var context
                ]
                    } call,
                Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable source] }
            ]
                } || argument.Name != message || source.Name != state
                || !TryResolveOrdinaryCallTarget(call, out var module)
                || !AttributeLiteral.TryNormalizeConstant(level, out var kind)
                || !AttributeLiteral.TryNormalizeConstant(format, out var text)
                || !AttributeLiteral.TryNormalizeConstant(context, out var metadata))
            {
                return null;
            }

            return new NotificationEffect(
                call,
                module,
                kind,
                text,
                metadata,
                tag.Value
            );
        }

        private void EmitNotificationEffect(NotificationEffect effect, int message, int live)
        {
            EmitFrameAllocation(live, 1, ConsHeapWords);
            SaveOutgoingX(1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, message), null, 2);
            owner.EmitConstant(effect.Format, 1);
            owner.EmitConstant(effect.Context, 3);
            owner.EmitConstant(effect.Level, 0);
            EmitEntryCall(new EntryCall(
                effect.Call,
                effect.Module,
                [],
                []
            ), owner.lastEmittedLine);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(effect.Result);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        private bool TryEmitStateNotification(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count < 5
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original, Erlang.Pattern.Variable remaining]
                } fallback || !DistinctBindings(original, remaining)
                || ReadNotificationEffect(fallback.Body, original.Name, remaining.Name) is not { } other
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Literal { Value: Atom drop }, var reference,
                            Erlang.Pattern.Literal { Value: Atom category }, Erlang.Pattern.Variable removed, var ignored
                        ]
                    }, Erlang.Pattern.Variable previous
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable subtracted,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.SubtractList,
                                Left: Expr.RecordAccess { Value: Expr.Variable input } read,
                                Right: Expr.List { Tail: null, Items: [Expr.Variable value] }
                            } operation
                        },
                        Expr.Tuple
                        {
                            Items: [Expr.Literal result, Expr.RecordUpdate
                            {
                                Value: Expr.Variable baseRecord, Fields: [{ Value: Expr.Variable replacement } changed]
                            } update]
                        }
                    ]
                    }
                } || !FreshCommandBindings(
                    reference,
                    removed,
                    ignored,
                    previous,
                    subtracted
                )
                || !DistinctBindings(removed, previous, subtracted)
                || input.Name != previous.Name || value.Name != removed.Name || baseRecord.Name != previous.Name
                || changed.Index != read.Index || update.Name != read.Name || update.Arity != read.Arity || replacement.Name != subtracted.Name
                || function.Clauses[^3] is not
                {
                    Patterns: [
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Literal { Value: Atom envelope }, Erlang.Pattern.Variable kind, Erlang.Pattern.Variable payload
                        ]
                    }, AliasPattern alias
                    ],
                    Guard: Expr.GuardAlternatives { Items.Count: > 1 } choices,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.ForEach, Arguments: [
                                Expr.Fun
                            {
                                SelfName: null, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable recipient],
                                        Body: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Send, Left: Expr.Variable destination,
                                            Right: Expr.Tuple { Items: [Expr.Variable cmd, Expr.Variable body] }
                                        }
                                    }
                                    ]
                            } callback, Expr.Variable members
                            ]
                        } send,
                        Expr.Case
                        {
                            Value: Expr.Variable tested, Clauses: [
                            {
                                Guard: null, Patterns: [var empty],
                                Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal saved, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable source,
                                        Fields: [
                                        {
                                            Value: Expr.List
                                            {
                                                Items: [Expr.Tuple { Items: [Expr.Variable command, Expr.Variable content] }], Tail: Expr.Variable tail
                                            }
                                        } field]
                                    } append]
                                }
                            },
                            {
                                Guard: null, Patterns: [var any],
                                Body: Expr.Tuple { Items: [Expr.Literal unchanged, Expr.Variable retained] }
                            }
                            ]
                        }
                    ]
                    }
                } || !TryReadPatternAlias(alias, out var state, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || !HasTupleTag(tuple, out var tag) || !IsEmptyListPattern(empty) || !IsEffectWildcard(any)
                || append.Arity != tuple.Items.Count || append.Name != tag.Name
                || !DistinctBindings(kind, payload, state) || !DistinctBindings(kind, payload, recipient)
                || recipient.Name != destination.Name || cmd.Name != kind.Name || body.Name != payload.Name
                || tested.Name != members.Name || source.Name != state.Name || retained.Name != state.Name
                || command.Name != kind.Name || content.Name != payload.Name
                || PredicateFields(tuple, state, true) is not { } fields
                || fields.ContainsKey(kind.Name) || fields.ContainsKey(payload.Name)
                || !fields.TryGetValue(members.Name, out int targets) || !fields.TryGetValue(tail.Name, out int messages)
                || messages != field.Index || targets == messages)
            {
                return false;
            }

            var enabled = new SortedSet<Atom>(AtomDispatchOrder);
            foreach (var guard in choices.Items)
            {
                if (guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable selector, Right: Expr.Literal { Value: Atom alternative }
                    } || selector.Name != kind.Name || !enabled.Add(alternative))
                {
                    return false;
                }
            }

            var effects = new SortedDictionary<Atom, NotificationEffect>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(3))
            {
                if (row.Guard is not null || row.Patterns is not [
                    Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom incoming }, Erlang.Pattern.Literal { Value: Atom code },
                        Erlang.Pattern.Variable message
                    ]
                    }, Erlang.Pattern.Variable carry
                ] || !incoming.Equals(envelope) || !DistinctBindings(message, carry)
                    || ReadNotificationEffect(row.Body, message.Name, carry.Name) is not { } effect
                    || !effects.TryAdd(code, effect))
                {
                    return false;
                }
            }

            int remove = Label();
            int choose = Label();
            var dispatch = effects.Reverse().Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
            int test = Label();
            int notify = Label();
            int keep = Label();
            int fail = Label();
            int invalid = Label();
            owner.EmitTupleArityDispatch(fail, [(3, choose), (5, remove)]);
            Mark(remove);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, drop.Name, fail);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitAtomTest(2, category.Name, fail);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                1,
                Term.A(read.Name),
                read.Arity
            );
            EmitFrameAllocation(2, 1, ConsHeapWords);
            SaveOutgoingX(1, 0);
            owner.EmitTuplePart(0, 3, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            EmitSavedRecordField(0, read.Index, 0);
            var at = location;
            owner.EmitArithmeticLine(operation.SourceLine, ref at);
            Call(ErlangModuleNames.Module, operation.Operator, 2);
            EmitOwnedRecordHeap(update.Arity + 1 + 3, 1);
            EmitStackRecordUpdate(
                update.Arity,
                0,
                false,
                (changed.Index, XRegisterTag, 0, ProperListTypeBits)
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(choose);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, envelope.Name, fail);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 3);
            EmitAtomMatrixSelection(2, test, dispatch.Reverse().Select(pair => (pair.Key, pair.Label)));
            foreach (var entry in dispatch)
            {
                Mark(entry.Label);
                EmitNotificationEffect(entry.Value, 3, 4);
            }

            Mark(test);
            owner.EmitRecordTest(
                fail,
                XRegisterTag,
                1,
                tag,
                append.Arity
            );
            EmitAtomMatrixSelection(2, fail, enabled.Select(key => (key, notify)));
            Mark(notify);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 4);
            owner.EmitClosureHeap(2, 4, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);

            // Tuple arguments are visited right-to-left when naming free variables.
            var order = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [payload.Name] = 0, [kind.Name] = 1 };
            EmitGeneralClosure(callback, heapChecked: true, captureRegisters: new Dictionary<string, int>
            {
                [payload.Name] = 3,
                [kind.Name] = 2
            });
            entryCaptureOrder = order;
            EmitRangeProjection(1, targets, 0);
            ReloadOutgoingY(0, 1);
            EmitBranchCall(send, owner.lastEmittedLine);
            owner.EmitNilTest(YRegisterTag, 0, keep);
            EmitOwnedRecordHeap(3 + ConsHeapWords + append.Arity + 1 + 3, 0);
            EmitSavedRecordField(3, messages, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            EmitStackRecordUpdate(
                append.Arity,
                3,
                false,
                (messages, XRegisterTag, 0, ConsTypeBits)
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(saved.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(4);
            Mark(keep);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(unchanged.Value);
            owner.Operand(YRegisterTag, 3);
            owner.EmitFrameReturn(4);
            Mark(fail);
            EmitNotificationEffect(other, 0, 2);
            Mark(invalid);
            owner.EmitLine(new BeamSourceLocation(read.PreprocessorFile, read.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }
    }
}
